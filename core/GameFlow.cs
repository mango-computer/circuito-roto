using Godot;

/// <summary>
/// Flujo de la partida como máquina de estados (autoload "GameFlow"):
/// Título → Jugando ⇄ Pausa, Jugando ⇄ Diálogo, Jugando → Derrota / Victoria.
/// Escucha el bus de eventos (muerte, diálogos, final) y anuncia cada cambio con <see cref="FlowChanged"/>,
/// que es lo que usan los menús para mostrarse u ocultarse.
/// </summary>
public partial class GameFlow : Node
{
	public static GameFlow Instance { get; private set; }

	public const string TitleScene = "res://ui/title_screen.tscn";
	public const string LevelScene = "res://level/city.tscn";
	private const double GameOverDelay = 1.6;

	[Signal] public delegate void FlowChangedEventHandler(string state);

	public StateMachine<GameFlow> Machine { get; private set; }

	/// <summary>El jugador solo se mueve y dispara en Jugando.</summary>
	public bool CanPlayerAct => Machine.Is<PlayingState>();
	public string CurrentState => Machine.CurrentName;

	public override void _EnterTree() => Instance = this;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always; // Tiene que oír "pausa" con el árbol pausado.
		// Sin búsqueda de letras en las fuentes del sistema: en Android (probado en un Xiaomi) un carácter
		// que no está en la fuente bloqueaba el juego ~20 s y disparaba la memoria. Lo que falte sale como caja.
		if (ThemeDB.FallbackFont is FontFile font)
			font.AllowSystemFallback = false;
		Settings.Load();
		Machine = new StateMachine<GameFlow>(this, "flujo")
			.Add(new TitleState())
			.Add(new PlayingState())
			.Add(new PausedState())
			.Add(new DialogueState())
			.Add(new DyingState())
			.Add(new GameOverState())
			.Add(new VictoryState());
		Machine.Changed += (_, next) => EmitSignal(SignalName.FlowChanged, next.Name);
		Events.Bus.PlayerDied += () => Machine.Send("player_died");
		Events.Bus.DialogueStarted += id => Machine.Send("dialogue_started", id);
		Events.Bus.DialogueFinished += id => Machine.Send("dialogue_finished", id);
		Events.Bus.GameWon += id => Machine.Send("game_won", id);
		// Autoguardado en puntos seguros. Al ganar se borra: la siguiente partida empieza de cero.
		Events.Bus.CheckpointReached += _ => Autosave();
		Events.Bus.RelaysChanged += (_, _) => Autosave();
		Events.Bus.GameWon += _ => SaveGame.Delete();
		if (PerfProbe.Enabled)
			AddChild(new PerfProbe());
		// La escena principal aún no está en el árbol: se decide el estado inicial al final del fotograma.
		Callable.From(ChooseFirstState).CallDeferred();
	}

	/// <summary>Si se arranca directamente una escena de juego (F6 en el editor), se empieza jugando.</summary>
	private void ChooseFirstState()
	{
		if (GetTree().CurrentScene?.SceneFilePath == TitleScene)
		{
			Machine.Start<TitleState>();
			// Solo para probar en un móvil sin tocarlo: con user://autostart (adb shell run-as <paquete>
			// touch files/autostart) una versión de depuración empieza partida sola.
			if (OS.IsDebugBuild() && FileAccess.FileExists("user://autostart"))
				GetTree().CreateTimer(2.0).Timeout += StartNewGame;
		}
		else
			Machine.Start<PlayingState>();
	}

	public override void _Process(double delta) => Machine.Update(delta);

	public override void _Input(InputEvent e) => InputDevice.Observe(e);

	public override void _UnhandledInput(InputEvent e)
	{
		if (e.IsActionPressed("pause") && Machine.Send("pause_pressed"))
			GetViewport().SetInputAsHandled();
	}

	// --- Órdenes desde los menús ---

	public void StartNewGame()
	{
		if (_loading != null)
			return; // Ya se está cargando (toques repetidos mientras tanto).
		PerfProbe.Measure("nueva partida (estado)", GameState.Instance.NewGame);
		LoadLevel();
	}

	/// <summary>Carga el autoguardado y vuelve a la ciudad en la última estación de carga.</summary>
	public bool ContinueGame()
	{
		if (_loading != null)
			return true;
		SaveData data = SaveGame.Load();
		if (data == null)
			return false;
		GameState.Instance.Restore(data);
		LoadLevel();
		return true;
	}

	private CanvasLayer _loading;

	/// <summary>
	/// Va a la ciudad detrás de una pantalla de "Cargando…". En un móvil el primer fotograma de la ciudad
	/// puede tardar varios segundos (el driver prepara los shaders) y, sin aviso, parece que el juego se
	/// ha colgado. La pantalla también se traga los toques que llegan mientras tanto.
	/// </summary>
	private async void LoadLevel()
	{
		GetTree().Paused = false;
		_loading = new CanvasLayer { Layer = 100 };
		_loading.AddChild(UiKit.LoadingScreen());
		AddChild(_loading);
		// Dos fotogramas para que "Cargando…" llegue a la pantalla antes del trabajo pesado.
		for (int i = 0; i < 2; i++)
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		PackedScene level = PerfProbe.Measure("cargar la ciudad", () => GD.Load<PackedScene>(LevelScene));
		PerfProbe.Measure("instanciar la ciudad", () => GetTree().ChangeSceneToPacked(level));
		Machine.Request<PlayingState>();
		Machine.Update(0.0);
		// Se quita cuando la ciudad ya se ha dibujado un par de veces.
		for (int i = 0; i < 3; i++)
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		_loading.QueueFree();
		_loading = null;
	}

	private void Autosave()
	{
		if (!Machine.Is<PlayingState>() && !Machine.Is<DialogueState>())
			return;
		// Solo en la partida de verdad: las pruebas montan la ciudad sin escena actual y no deben guardar.
		if (GetTree().CurrentScene?.SceneFilePath != LevelScene)
			return;
		Error err = SaveGame.Save(GameState.Instance);
		if (err != Error.Ok)
			Events.Message($"No se pudo guardar la partida ({err})", 3.0f);
	}

	public void GoToTitle()
	{
		GetTree().Paused = false;
		GameState.Instance.Running = false;
		GetTree().ChangeSceneToFile(TitleScene);
		Machine.Request<TitleState>();
		Machine.Update(0.0);
	}

	/// <summary>Vuelve al último punto de control con la vida llena (desde el menú de derrota).</summary>
	public void Retry()
	{
		GetTree().Paused = false;
		GameState.Instance.RestoreFullHealth();
		Events.Bus.EmitSignal(Events.SignalName.PlayerRespawned);
		Machine.Request<PlayingState>();
		Machine.Update(0.0);
	}

	public void Resume() => Machine.Send("pause_pressed");

	// --- Estados ---

	private sealed class TitleState : State<GameFlow>
	{
		public override void Enter() => Owner.GetTree().Paused = false;
	}

	private sealed class PlayingState : State<GameFlow>
	{
		public override void Enter()
		{
			Owner.GetTree().Paused = false;
			GameState.Instance.Running = true;
		}

		public override bool OnEvent(string name, object data)
		{
			switch (name)
			{
				case "pause_pressed":
					Go<PausedState>();
					return true;
				case "dialogue_started":
					Go<DialogueState>();
					return true;
				case "player_died":
					Go<DyingState>();
					return true;
				case "game_won":
					Go<VictoryState>();
					return true;
			}
			return false;
		}
	}

	private sealed class PausedState : State<GameFlow>
	{
		public override void Enter() => Owner.GetTree().Paused = true;

		public override void Exit() => Owner.GetTree().Paused = false;

		public override bool OnEvent(string name, object data)
		{
			if (name != "pause_pressed")
				return false;
			Go<PlayingState>();
			return true;
		}
	}

	private sealed class DialogueState : State<GameFlow>
	{
		public override bool OnEvent(string name, object data)
		{
			switch (name)
			{
				case "dialogue_finished":
					Go<PlayingState>();
					return true;
				case "game_won":
					Go<VictoryState>();
					return true;
				case "player_died":
					Go<DyingState>();
					return true;
			}
			return false;
		}
	}

	/// <summary>Deja ver la explosión del jugador un momento antes de mostrar el menú de derrota.</summary>
	private sealed class DyingState : State<GameFlow>
	{
		public override void Enter() => GameState.Instance.Running = false;

		public override void Update(double delta)
		{
			if (TimeInState >= GameOverDelay)
				Go<GameOverState>();
		}
	}

	private sealed class GameOverState : State<GameFlow>
	{
	}

	private sealed class VictoryState : State<GameFlow>
	{
		public override void Enter() => GameState.Instance.Running = false;
	}
}
