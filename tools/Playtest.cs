using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Bot de pruebas con ventana: carga una escena, pulsa acciones de entrada como un jugador y guarda
/// capturas en res://shots. Uso:
/// ~/godot/godot.sh --path . --script res://tools/Playtest.cs -- arena
/// </summary>
public partial class Playtest : SceneTree
{
	private readonly Dictionary<string, Func<Task>> _scenarios = new();
	private Node _scene;

	public override void _Initialize()
	{
		SaveGame.Path = "user://playtest_autosave.json"; // El bot no toca el guardado del jugador.
		_scenarios["arena"] = Arena;
		_scenarios["fx"] = Fx;
		_scenarios["combat"] = CombatBot;
		_scenarios["tour"] = Tour;
		_scenarios["story"] = Story;
		_scenarios["route"] = Route;
		_scenarios["tutorial"] = Tutorial;
		_scenarios["continue"] = ContinueFlow;
		_scenarios["endings"] = Endings;
		_scenarios["perf"] = Perf;
		_scenarios["boss"] = BossShots;
		_scenarios["dialogue"] = DialogueShot;
		_scenarios["about"] = AboutShot;
		_scenarios["touch"] = TouchFlow;
		string[] args = OS.GetCmdlineUserArgs();
		string name = args.Length > 0 ? args[0] : "arena";
		_ = Run(name);
	}

	private async Task Run(string name)
	{
		await Frame();
		try
		{
			await _scenarios[name]();
		}
		catch (Exception e)
		{
			GD.PrintErr($"Playtest {name} falló: {e}");
		}
		Quit();
	}

	// --- Escenarios ---

	private async Task Arena()
	{
		await Load("res://level/arena.tscn");
		await Seconds(1.5);
		Shot("arena_inicio");
		var player = (Player)GetFirstNodeInGroup("player");
		Log($"jugador en {player.GlobalPosition}, estado {player.Machine.CurrentName}, flujo {GameFlow.Instance.CurrentState}");
		Press("move_right");
		Press("move_up");
		await Seconds(0.8);
		Log($"tras moverse: {player.GlobalPosition}, estado {player.Machine.CurrentName}");
		Shot("arena_caminando");
		Release("move_up");
		AimAt(player.GlobalPosition + new Vector3(10, 0, -10));
		Press("fire");
		await Seconds(0.5);
		Shot("arena_disparando");
		await Seconds(1.6);
		Log($"calor {player.Weapon.Heat:0}/{player.Weapon.MaxHeat:0}, arma {player.Weapon.Machine.CurrentName}");
		Shot("arena_sobrecalentado");
		Release("fire");
		Tap("dash");
		await Seconds(0.08);
		Log($"esquiva: estado {player.Machine.CurrentName}");
		Shot("arena_esquiva");
		Release("move_right");
		await Seconds(0.3);
		Tap("pulse");
		await Seconds(0.15);
		Shot("arena_pulso");
		Log($"pulso: {player.Pulse.Machine.CurrentName}, carga {player.Pulse.Charge:0.00}");
		Events.Explosion(player.GlobalPosition + new Vector3(-6, 0, -6), 1.0f, "ground");
		await Seconds(0.5);
		Shot("arena_explosion");
		player.TakeHit(new HitInfo { Damage = 200, Direction = Vector3.Right, Knockback = 5, Point = player.GlobalPosition });
		await Seconds(0.6);
		Log($"tras golpe mortal: jugador {player.Machine.CurrentName}, flujo {GameFlow.Instance.CurrentState}");
		Shot("arena_muerte");
		await Seconds(1.5);
		Log($"flujo {GameFlow.Instance.CurrentState}");
		GameFlow.Instance.Retry();
		await Seconds(0.5);
		Log($"reaparece: {player.Machine.CurrentName} en {player.GlobalPosition}, vida {GameState.Instance.Health}");
	}

	private async Task Fx()
	{
		await Load("res://level/arena.tscn");
		await Seconds(3.0);
		var player = (Player)GetFirstNodeInGroup("player");
		Vector3 p = player.GlobalPosition;
		Events.Explosion(p + new Vector3(-6, 0, -6), 1.0f, "ground");
		Events.Explosion(p + new Vector3(6, 4, -6), 1.0f, "air");
		for (int i = 0; i < 4; i++)
		{
			await Seconds(0.25);
			Shot($"fx_{i}");
		}
		await Seconds(5.0);
		Shot("fx_despues");
		var fx = CurrentScene.GetNode<Node3D>("FxDirector");
		int playing = 0;
		foreach (Node n in fx.FindChildren("*", "AnimationPlayer", true, false))
		{
			var ap = (AnimationPlayer)n;
			if (!ap.IsPlaying())
				continue;
			playing++;
			Animation anim = ap.GetAnimation(ap.CurrentAnimation);
			Log($"  sigue {ap.GetParent().Name} '{ap.CurrentAnimation}' {ap.CurrentAnimationPosition:0.0}/{anim?.Length:0.0} bucle {anim?.LoopMode} en {((Node3D)ap.GetParent()).GlobalPosition}");
		}
		Log($"explosiones sonando 5 s después: {playing}");
	}

	private async Task Tutorial()
	{
		await Load("res://level/city.tscn");
		await Seconds(1.6);
		DialogueManager.Instance.Finish();
		await Seconds(0.3);
		_player = (Player)GetFirstNodeInGroup("player");
		var barrel = CurrentScene.GetNode<ExplosiveBarrel>("Blocks/Taller/BarrilTutorial");
		Log($"jugador {_player.GlobalPosition}, barril {barrel.GlobalPosition}, flujo {GameFlow.Instance.CurrentState}, puede actuar {_player.CanAct}");
		await WalkTo(barrel.GlobalPosition + new Vector3(0, 0, 9), 6.0);
		Log($"tras andar: {_player.GlobalPosition}");
		await FireAt(barrel, 1.5);
		Log($"barril vivo {IsInstanceValid(barrel) && barrel.IsAlive}");
		Shot("tutorial_disparo");
		await Seconds(0.6);
		Log($"barricada: {(IsInstanceValid(CurrentScene.GetNodeOrNull("Blocks/Taller/BarricadaTutorial")) ? "sigue" : "rota")}");
	}

	/// <summary>Dispara a un objetivo reajustando la puntería: la cámara se adelanta hacia donde se
	/// apunta y mueve el mundo bajo el ratón, así que hay que corregir como haría una persona.</summary>
	private async Task FireAt(Node3D target, double seconds)
	{
		Press("fire");
		for (double t = 0; t < seconds && IsInstanceValid(target); t += 0.05)
		{
			AimAt(target.GlobalPosition);
			await Seconds(0.05);
		}
		Release("fire");
	}

	/// <summary>Guardar y continuar de punta a punta: juega un tramo, sale al título, pulsa Continuar.</summary>
	private async Task ContinueFlow()
	{
		const float p = 48.66f;
		HookEvents();
		SaveGame.Delete();
		await Load("res://ui/title_screen.tscn");
		await Seconds(0.8);
		Accept();
		await Seconds(2.0);
		_player = (Player)GetFirstNodeInGroup("player");
		await Seconds(1.0);
		await TalkThrough("intro");
		var barrel = CurrentScene.GetNode<Node3D>("Blocks/Taller/BarrilTutorial");
		await WalkTo(barrel.GlobalPosition + new Vector3(0, 0, 9), 6.0);
		await FireAt(barrel, 1.5);
		await Seconds(0.5);
		await TalkThrough("tutorial_done");
		await DefendRelay("RepetidorMercado", new Vector3(0.5f * p + 4, 0, 0.5f * p - 6));
		await TalkThrough("relay1_done");
		// Pisa la estación del Mercado: guarda ahí.
		var station = CurrentScene.GetNode<Node3D>("Gameplay/EstacionMercado");
		Teleport(station.GlobalPosition + new Vector3(0, 0, 5));
		await WalkTo(station.GlobalPosition, 3.0);
		await Seconds(0.5);
		int scrap = GameState.Instance.Scrap;
		Vector3 stationPos = station.GlobalPosition;
		Log($"guardado existe: {SaveGame.Exists()}, chatarra {scrap}");
		GameFlow.Instance.GoToTitle();
		await Seconds(1.0);
		Shot("continuar_titulo");
		GameState.Instance.NewGame(); // Como si se hubiera cerrado el juego: la memoria no cuenta.
		Accept(); // El primer botón ahora es "Continuar".
		await Seconds(2.5);
		_player = (Player)GetFirstNodeInGroup("player");
		var gate = CurrentScene.GetNode<Barrier>("Gates/BarreraAvenida");
		var relay = CurrentScene.GetNode<Relay>("Gameplay/RepetidorMercado");
		Log($"tras continuar: escena {CurrentScene.Name}, flujo {GameFlow.Instance.CurrentState}");
		Log($"  repetidor Mercado {relay.Machine.CurrentName}, barrera avenida abierta {gate.IsOpen}, barricada {(CurrentScene.GetNodeOrNull("Blocks/Taller/BarricadaTutorial") == null ? "no está" : "SIGUE")}");
		Log($"  jugador a {_player.GlobalPosition.DistanceTo(stationPos):0.0} m de la estación, chatarra {GameState.Instance.Scrap} (antes {scrap}), confianza {GameState.Instance.Story["chispa_trust"]}");
		Shot("continuar_nivel");
	}

	/// <summary>Cómo queda la ciudad con cada final.</summary>
	private async Task Endings()
	{
		const float p = 48.66f;
		foreach (string ending in new[] { "reinicio", "demolicion" })
		{
			GameState.Instance.NewGame();
			await Load("res://level/city.tscn");
			await Seconds(1.6);
			DialogueManager.Instance.Finish();
			_player = (Player)GetFirstNodeInGroup("player");
			Teleport(new Vector3(1.0f * p, 0, 1.0f * p - 4));
			CurrentScene.GetNode<CameraRig>("CameraRig").SetZoom(55.0f);
			await Seconds(1.5);
			GameState.Instance.Win(ending);
			await Seconds(2.9);
			Shot($"final_{ending}");
		}
	}

	/// <summary>Rendimiento en la escena más cargada (defensa del repetidor industrial), con calidad
	/// alta y en modo rendimiento. Mide el tiempo real de cada fotograma.</summary>
	private async Task Perf()
	{
		const float p = 48.66f;
		foreach (bool performance in new[] { false, true })
		{
			Settings.SetPerformance(performance);
			GameState.Instance.NewGame();
			await Load("res://level/city.tscn");
			await Seconds(1.6);
			DialogueManager.Instance.Finish();
			_player = (Player)GetFirstNodeInGroup("player");
			Events.Trigger("relay_mercado");
			var relay = CurrentScene.GetNode<Relay>("Gameplay/RepetidorIndustrial");
			Teleport(relay.GlobalPosition + new Vector3(4, 0, 4));
			await Seconds(0.5);
			relay.Machine.Send("activate");
			var times = new List<double>();
			ulong last = Time.GetTicksUsec();
			double elapsed = 0;
			while (elapsed < 20.0)
			{
				await FightTick(relay.GlobalPosition, 6.0f);
				// FightTick espera 0,1 s; además medimos los fotogramas sueltos de ese intervalo.
				ulong now = Time.GetTicksUsec();
				elapsed += (now - last) / 1e6;
				last = now;
				times.Add(1.0 / Mathf.Max(Engine.GetFramesPerSecond(), 1));
			}
			Release("fire");
			SetMove(Vector3.Zero);
			times.Sort();
			double avgFps = 1.0 / (times.Sum() / times.Count);
			double p5 = 1.0 / times[(int)(times.Count * 0.95)];
			Log($"modo rendimiento {performance}: FPS medio {avgFps:0}, percentil 5 {p5:0}, enemigos vivos {GetNodesInGroup("enemies").Count}");
		}
		Settings.SetPerformance(false);
	}

	/// <summary>Capturas de cada ataque del jefe mientras el bot pelea.</summary>
	private async Task BossShots()
	{
		const float p = 48.66f;
		HookEvents();
		GameState.Instance.NewGame();
		await Load("res://level/city.tscn");
		await Seconds(1.6);
		DialogueManager.Instance.Finish();
		_player = (Player)GetFirstNodeInGroup("player");
		foreach (string ch in new[] { "tutorial", "relay_mercado", "relay_industrial", "relays_all" })
			Events.Trigger(ch);
		// Los canales abren barreras y encolan sus diálogos: se cierran todos antes de entrar.
		for (int i = 0; i < 30; i++)
		{
			await Seconds(0.2);
			DialogueManager.Instance.Finish();
		}
		Teleport(new Vector3(1.5f * p, 0, 1.5f * p + 8));
		await TalkThrough("boss_intro");
		var golem = (Golem)GetFirstNodeInGroup("boss");
		var seen = new HashSet<string>();
		double t = 0;
		while (t < 90 && golem.Machine.CurrentName != "Defeated")
		{
			await FightTick(golem.GlobalPosition, 15.0f);
			t += 0.1;
			string attack = golem.Attacks.CurrentName;
			// Captura a mitad de cada ataque nuevo (cuando ya se ve el aviso o el efecto).
			if (attack is "LaserSweep" or "Barrage" or "Charge" or "Slam" && golem.Attacks.TimeInState > 0.9 && seen.Add(attack))
			{
				Shot($"jefe_{attack.ToLower()}");
				Log($"captura de {attack} en fase {golem.Phase}");
			}
		}
		Log($"jefe {golem.Machine.CurrentName} en {t:0} s, vida jugador {GameState.Instance.Health}, ataques vistos: {string.Join(", ", seen)}");
	}

	/// <summary>El cuadro de diálogo con varias opciones, a 1280x720.</summary>
	private async Task DialogueShot()
	{
		GameState.Instance.NewGame();
		await Load("res://level/city.tscn");
		DialogueManager dm = DialogueManager.Instance;
		for (int i = 0; i < 40 && !dm.Active; i++)
			await Seconds(0.1);
		for (int i = 0; i < 20 && !dm.Box.ChoicesVisible; i++)
		{
			Accept();
			await Seconds(0.3);
		}
		await Seconds(0.3);
		Shot("dialogo_opciones");
		Rect2 rect = dm.Box.ChoicesBox.GetGlobalRect();
		Log($"opciones: {dm.Box.ChoicesBox.GetChildCount()}, borde inferior {rect.End.Y:0} de {Root.GetVisibleRect().Size.Y:0}");
		// Clic con el ratón sobre la primera opción y luego sobre el texto para avanzar.
		Vector2 option = dm.Box.ChoicesBox.GetChild<Control>(0).GetGlobalRect().GetCenter();
		Click(option);
		await Seconds(0.2);
		string before = dm.Box.TextLabel.Text;
		for (int i = 0; i < 3; i++)
		{
			Click(dm.Box.TextLabel.GetGlobalRect().GetCenter());
			await Seconds(0.25);
		}
		Log($"clic en opción y en el texto: el diálogo {(dm.Box.TextLabel.Text != before ? "avanza" : "NO avanza")} (nodo {dm.Runner?.CurrentId})");
	}

	/// <summary>Pantalla About Us del menú de inicio, abierta con un clic en su botón.</summary>
	private async Task AboutShot()
	{
		// Con partida guardada el menú tiene seis botones: el caso más largo.
		SaveGame.Write(SaveGame.Path, new SaveData());
		await Load("res://ui/title_screen.tscn");
		await Seconds(0.8);
		Shot("titulo_seis_botones");
		foreach (Node n in CurrentScene.FindChildren("*", "Button", true, false))
			if (n is Button s && s.Text == "Salir")
				Log($"botón Salir: borde inferior {s.GetGlobalRect().End.Y:0} de 720");
		SaveGame.Delete();
		foreach (Node n in CurrentScene.FindChildren("*", "Button", true, false))
		{
			if (n is Button b && b.Text == "About Us")
			{
				Click(b.GetGlobalRect().GetCenter());
				break;
			}
		}
		await Seconds(0.6);
		Shot("about_us");
		foreach (Node n in CurrentScene.FindChildren("*", "Button", true, false))
			if (n is Button v && v.Text == "Volver")
				Log($"botón Volver: borde inferior {v.GetGlobalRect().End.Y:0} de 720");
		var texts = new List<string>();
		foreach (Node n in CurrentScene.FindChildren("*", "Label", true, false))
			if (n is Label l && l.IsVisibleInTree())
				texts.Add(l.Text.Split('\n')[0]);
		Log($"textos visibles: {string.Join(" | ", texts)}");
	}

	/// <summary>Controles táctiles con toques simulados: dos dedos a la vez (mover y apuntar) y botones.</summary>
	private async Task TouchFlow()
	{
		InputDevice.Force(InputKind.Touch);
		GameState.Instance.NewGame();
		await Load("res://level/city.tscn");
		await Seconds(1.6);
		DialogueManager.Instance.Finish();
		await Seconds(0.5);
		_player = (Player)GetFirstNodeInGroup("player");
		var touch = CurrentScene.GetNode<TouchControls>("TouchControls");
		Log($"controles táctiles visibles: {touch.Visible}");
		Shot("tactil_reposo");
		Vector2 size = Root.GetVisibleRect().Size;
		// Dedo 0: stick izquierdo, se apoya y arrastra hacia arriba a la derecha.
		Vector2 leftStart = new(size.X * 0.15f, size.Y * 0.75f);
		Touch(0, leftStart, true);
		await Frame();
		Drag(0, leftStart + new Vector2(70, -60));
		// Dedo 1: stick derecho, a la vez, hacia la izquierda.
		Vector2 rightStart = new(size.X * 0.80f, size.Y * 0.82f);
		Touch(1, rightStart, true);
		await Frame();
		Drag(1, rightStart + new Vector2(-80, -20));
		Vector3 before = _player.GlobalPosition;
		await Seconds(0.8);
		Log($"dos dedos: se mueve {(_player.GlobalPosition - before).Length():0.0} m, arma {_player.Weapon.Machine.CurrentName}, calor {_player.Weapon.Heat:0}, apunta {_player.AimDirection}");
		Shot("tactil_dos_dedos");
		// Dedo 2: botón de esquivar sin soltar los sticks.
		var dash = touch.FindChildren("*", "TouchScreenButton", true, false)[0] as TouchScreenButton;
		Vector2 dashCenter = dash.GetGlobalTransform() * (((CircleShape2D)dash.Shape).Radius / 1.15f * Vector2.One);
		Touch(2, dashCenter, true);
		await Seconds(0.05);
		Log($"botón esquivar ({dash.Action}) pulsado: estado {_player.Machine.CurrentName}");
		Touch(2, dashCenter, false);
		Touch(0, leftStart + new Vector2(70, -60), false);
		Touch(1, rightStart + new Vector2(-80, -20), false);
		await Seconds(0.3);
		Log($"al soltar: fuego {Input.IsActionPressed("fire")}, mover {Input.GetVector("move_left", "move_right", "move_up", "move_down")}");
		// Un toque en el cuadro de diálogo lo hace avanzar (ratón emulado desde el toque).
		Log($"prompt del HUD con táctil: {InputDevice.InteractLabel}");
	}

	private static void Touch(int index, Vector2 at, bool pressed) =>
		Input.ParseInputEvent(new InputEventScreenTouch { Index = index, Position = at, Pressed = pressed });

	private static void Drag(int index, Vector2 at) =>
		Input.ParseInputEvent(new InputEventScreenDrag { Index = index, Position = at, Relative = Vector2.Zero });

	// --- Recorrido a pie por la malla de navegación ---

	/// <summary>Sin enemigos y con las barreras abiertas, camina del taller a cada repetidor y a la
	/// plaza siguiendo la malla de navegación con las teclas de movimiento. Avisa de atascos.</summary>
	private async Task Route()
	{
		const float p = 48.66f;
		await Load("res://level/city.tscn");
		await Seconds(1.6);
		DialogueManager.Instance.Finish();
		foreach (Node n in GetNodesInGroup("enemies"))
			n.QueueFree();
		CurrentScene.GetNodeOrNull("Blocks/Taller/BarricadaTutorial")?.QueueFree();
		foreach (string ch in new[] { "tutorial", "relay_mercado", "relay_industrial", "relays_all" })
			Events.Trigger(ch);
		await Seconds(1.5);
		DialogueManager.Instance.Finish();
		_player = (Player)GetFirstNodeInGroup("player");
		var legs = new (string, Vector3)[]
		{
			("Mercado", CurrentScene.GetNode<Node3D>("Gameplay/RepetidorMercado").GlobalPosition + new Vector3(4, 0, 4)),
			("Industrial", CurrentScene.GetNode<Node3D>("Gameplay/RepetidorIndustrial").GlobalPosition + new Vector3(4, 0, 4)),
			("Puerto", CurrentScene.GetNode<Node3D>("Gameplay/RepetidorPuerto").GlobalPosition + new Vector3(4, 0, 4)),
			("Plaza", new Vector3(1.5f * p, 0, 1.5f * p)),
		};
		int stuck = 0;
		foreach ((string name, Vector3 goal) in legs)
		{
			Rid map = _player.GetWorld3D().NavigationMap;
			Vector3[] path = NavigationServer3D.MapGetPath(map, _player.GlobalPosition, goal, true);
			double t = 0;
			float walked = 0;
			foreach (Vector3 point in path)
			{
				Vector3 last = _player.GlobalPosition;
				double sinceProgress = 0;
				while (Enemy.Flat(point - _player.GlobalPosition).Length() > 1.6f && sinceProgress < 2.5)
				{
					if (DialogueManager.Instance.Active)
						DialogueManager.Instance.Finish();
					SetMove(Enemy.Flat(point - _player.GlobalPosition).Normalized());
					await Seconds(0.05);
					t += 0.05;
					float moved = Enemy.Flat(_player.GlobalPosition - last).Length();
					walked += moved;
					sinceProgress = moved > 0.05f ? 0 : sinceProgress + 0.05;
					last = _player.GlobalPosition;
				}
				if (sinceProgress >= 2.5)
				{
					stuck++;
					Log($"ATASCO camino de {name} en {_player.GlobalPosition} (siguiente punto {point})");
					Shot($"ruta_atasco_{stuck}");
					Teleport(point);
				}
			}
			SetMove(Vector3.Zero);
			float left = Enemy.Flat(goal - _player.GlobalPosition).Length();
			Log($"{name}: {path.Length} puntos, {walked:0} m andados en {t:0.0} s, a {left:0.0} m del destino");
			Shot($"ruta_{name.ToLower()}");
		}
		Log($"recorrido terminado: {stuck} atascos");
	}

	// --- Partida completa ---

	private static readonly string[] ChoicePriority =
	{
		"quién eres", "Vienes conmigo", "Chispa responde", "Qué sabes de NODO", "Mejorar bláster", "Mejorar refrigeración",
		"Mejorar blindaje", "Mejorar pulso", "Nada por ahora", "Intentaré", "Liberarlo", "Volveré", "Sé dónde está tu núcleo",
		"Fusionar", "Reiniciar a NODO", "Destruir",
	};

	private Player _player;
	private int _deaths;
	private double _minFps = 999;

	/// <summary>La partida entera con entradas reales: título, diálogos, tutorial, tres repetidores,
	/// tienda, jefe y final. Se teletransporta cerca de cada objetivo para no tardar media hora.</summary>
	private async Task Story()
	{
		const float p = 48.66f;
		HookEvents();
		SaveGame.Delete(); // Sin guardado previo, el primer botón del título es "Nueva partida".
		await Load("res://ui/title_screen.tscn");
		await Seconds(1.0);
		Shot("story_00_titulo");
		Accept();
		await Seconds(2.0);
		_player = (Player)GetFirstNodeInGroup("player");
		Log($"en el nivel: flujo {GameFlow.Instance.CurrentState}");
		await Seconds(1.0);
		await TalkThrough("intro");
		// Tutorial: disparar al barril junto a la barricada.
		Node3D barrel = CurrentScene.GetNode<Node3D>("Blocks/Taller/BarrilTutorial");
		await WalkTo(barrel.GlobalPosition + new Vector3(0, 0, 9), 6.0);
		await FireAt(barrel, 1.5);
		await Seconds(0.5);
		await TalkThrough("tutorial_done");
		Shot("story_01_barricada");
		Log($"barricada: {(IsInstanceValid(CurrentScene.GetNodeOrNull("Blocks/Taller/BarricadaTutorial")) ? "sigue" : "rota")}");
		// Repetidor 1.
		await DefendRelay("RepetidorMercado", new Vector3(0.5f * p + 4, 0, 0.5f * p - 6));
		await TalkThrough("relay1_done");
		// Cargo: información y mejoras.
		Node3D cargo = CurrentScene.GetNode<Node3D>("Gameplay/Cargo");
		Teleport(cargo.GlobalPosition + new Vector3(4, 0, 2));
		await Seconds(0.5);
		Tap("interact");
		await TalkThrough("cargo");
		Log($"tras Cargo: chatarra {GameState.Instance.Scrap}, bláster {GameState.Instance.UpgradeLevel("blaster")}, núcleo {GameState.Instance.StoryFlag("knows_core")}");
		Barrier gate = CurrentScene.GetNode<Barrier>("Gates/BarreraAvenida");
		Log($"barrera avenida abierta: {gate.IsOpen}");
		// Repetidor 2.
		await DefendRelay("RepetidorIndustrial", new Vector3(2.5f * p + 2, 0, 0.5f * p - 4));
		await TalkThrough("relay2_done");
		// Vigía.
		Node3D vigia = CurrentScene.GetNode<Node3D>("Gameplay/Vigia");
		Teleport(vigia.GlobalPosition + new Vector3(-4, 0, 2));
		await Seconds(0.5);
		Tap("interact");
		await TalkThrough("vigia");
		// Repetidor 3.
		await DefendRelay("RepetidorPuerto", new Vector3(2.5f * p, 0, 1.5f * p + 4));
		await TalkThrough("relays_all");
		Shot("story_05_tres_repetidores");
		// Jefe.
		Teleport(new Vector3(1.0f * p - 4, 0, 1.0f * p + 4));
		await Seconds(0.6);
		await WalkTo(new Vector3(1.5f * p, 0, 1.5f * p + 6), 6.0);
		await TalkThrough("boss_intro");
		await FightBoss();
		await TalkThrough("boss_end");
		await Seconds(2.0);
		Shot("story_09_victoria");
		Log($"FIN: flujo {GameFlow.Instance.CurrentState}, final {GameState.Instance.EndingId}, tiempo {GameState.FormatTime(GameState.Instance.PlayTime)}, bajas {GameState.Instance.Kills}, muertes {_deaths}, FPS mínimos en combate {_minFps:0}");
	}

	private void HookEvents()
	{
		Events bus = Events.Bus;
		bus.ObjectiveChanged += t => Log($"objetivo: {t}");
		bus.TriggerFired += c => Log($"canal: {c}");
		bus.DialogueStarted += id => Log($"diálogo: {id}");
		bus.RelaysChanged += (o, t) => Log($"repetidores {o}/{t}");
		bus.PlayerDied += () => { _deaths++; Log("JUGADOR DESTRUIDO"); };
		bus.BossStarted += (n, m) => Log($"jefe: {n} ({m})");
		bus.BossPhaseChanged += ph => Log($"jefe fase {ph}");
		bus.GameWon += e => Log($"victoria: {e}");
		GameFlow.Instance.FlowChanged += st => Log($"flujo -> {st}");
	}

	private static void Accept()
	{
		Input.ParseInputEvent(new InputEventAction { Action = "ui_accept", Pressed = true });
		Input.ParseInputEvent(new InputEventAction { Action = "ui_accept", Pressed = false });
	}

	/// <summary>Espera a que se abra el diálogo y lo recorre eligiendo según ChoicePriority.</summary>
	private async Task TalkThrough(string id)
	{
		DialogueManager dm = DialogueManager.Instance;
		for (int i = 0; i < 40 && !(dm.Active && dm.CurrentId == id); i++)
			await Seconds(0.1);
		if (!dm.Active)
		{
			Log($"AVISO: el diálogo {id} no se abrió");
			return;
		}
		bool shot = false;
		for (int guard = 0; guard < 200 && dm.Active; guard++)
		{
			await Seconds(0.15);
			DialogueBox box = dm.Box;
			if (box.ChoicesVisible)
			{
				if (!shot)
				{
					Shot($"story_dialogo_{id}");
					shot = true;
				}
				var texts = new List<string>();
				foreach (Node n in box.ChoicesBox.GetChildren())
					texts.Add(((Button)n).Text);
				int pick = 0;
				foreach (string key in ChoicePriority)
				{
					int idx = texts.FindIndex(t => t.Contains(key));
					if (idx >= 0)
					{
						pick = idx;
						break;
					}
				}
				Log($"  elige: {texts[pick]}");
				Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Key1 + pick, Pressed = true });
				Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Key1 + pick, Pressed = false });
			}
			else
			{
				Accept();
			}
		}
		await Seconds(0.4);
	}

	private void Teleport(Vector3 at)
	{
		_player.GlobalPosition = at;
		_player.ResetPhysicsInterpolation();
		CurrentScene.GetNode<CameraRig>("CameraRig").Snap();
	}

	private async Task WalkTo(Vector3 target, double timeout)
	{
		double t = 0;
		while (t < timeout && Enemy.Flat(target - _player.GlobalPosition).Length() > 1.5f)
		{
			SetMove(Enemy.Flat(target - _player.GlobalPosition).Normalized());
			await Seconds(0.05);
			t += 0.05;
		}
		SetMove(Vector3.Zero);
	}

	private async Task DefendRelay(string name, Vector3 approach)
	{
		var relay = CurrentScene.GetNode<Relay>("Gameplay/" + name);
		Teleport(approach);
		await Seconds(0.5);
		await WalkTo(relay.GlobalPosition + new Vector3(3.5f, 0, 3.5f), 4.0);
		Tap("interact");
		await Seconds(0.3);
		Log($"{name}: {relay.Machine.CurrentName}");
		double t = 0;
		bool shot = false;
		while (t < 120 && !relay.Machine.CurrentName.Contains("Online"))
		{
			await FightTick(relay.GlobalPosition, 6.0f);
			t += 0.1;
			if (!shot && relay.Progress > 0.5f)
			{
				Shot($"story_relay_{relay.RelayId}");
				shot = true;
			}
		}
		Release("fire");
		SetMove(Vector3.Zero);
		Log($"{name}: {relay.Machine.CurrentName} en {t:0} s, vida {GameState.Instance.Health}, chatarra {GameState.Instance.Scrap}");
		// Recoger la chatarra que queda cerca.
		foreach (Node n in GetNodesInGroup("pickups"))
			if (n is Node3D pk && pk.GlobalPosition.DistanceTo(_player.GlobalPosition) < 25)
				pk.GlobalPosition = _player.GlobalPosition + Vector3.Up;
		await Seconds(1.0);
	}

	/// <summary>Un paso de combate: apunta al más cercano, se mueve en círculo alrededor del ancla,
	/// esquiva embestidas y usa el pulso si le rodean. Si cae, reintenta.</summary>
	private async Task FightTick(Vector3 anchor, float radius)
	{
		await Seconds(0.1);
		_minFps = Mathf.Min(_minFps, Engine.GetFramesPerSecond());
		if (!_player.IsAlive)
		{
			Release("fire");
			await Seconds(2.2);
			GameFlow.Instance.Retry();
			await Seconds(0.5);
			Teleport(anchor + new Vector3(radius * 0.5f, 0, 0));
			return;
		}
		if (!GameFlow.Instance.CanPlayerAct)
			return;
		Enemy target = null;
		float best = float.MaxValue;
		int close = 0;
		bool danger = false;
		foreach (Node n in GetNodesInGroup("enemies"))
		{
			if (n is not Enemy e || !e.IsAlive)
				continue;
			float d = e.GlobalPosition.DistanceTo(_player.GlobalPosition);
			if (e is Golem g && g.Machine.CurrentName == "Dormant")
				continue;
			if (d < best)
			{
				best = d;
				target = e;
			}
			if (d < 10)
				close++;
			string st = e.Machine.CurrentName;
			if ((st == "LungeState" && d < 12) || (e is Golem gg && (gg.Attacks.CurrentName is "Charge" or "LaserSweep" or "Slam") && d < 18))
				danger = true;
		}
		if (target != null)
		{
			AimAt(target.GlobalPosition);
			if (_player.Weapon.IsVenting || best > 32)
				Release("fire");
			else
				Press("fire");
		}
		Vector3 fromAnchor = Enemy.Flat(_player.GlobalPosition - anchor);
		Vector3 tangent = fromAnchor.LengthSquared() > 0.1f ? fromAnchor.Normalized().Cross(Vector3.Up) : Vector3.Right;
		Vector3 radial = fromAnchor.Length() > radius ? -fromAnchor.Normalized() : fromAnchor.Length() < radius * 0.6f ? fromAnchor.Normalized() : Vector3.Zero;
		SetMove(tangent + radial);
		if (danger && _player.DashCooldownLeft <= 0.0)
			Tap("dash");
		if (close >= 2 && _player.Pulse.Charge >= 1.0f)
			Tap("pulse");
	}

	private async Task FightBoss()
	{
		var golem = (Golem)GetFirstNodeInGroup("boss");
		double t = 0;
		bool shot = false;
		while (t < 240 && golem.Machine.CurrentName != "Defeated")
		{
			await FightTick(golem.GlobalPosition, 15.0f);
			t += 0.1;
			if (!shot && golem.Phase >= 2)
			{
				Shot("story_jefe_fase2");
				shot = true;
			}
		}
		Release("fire");
		SetMove(Vector3.Zero);
		Log($"jefe: {golem.Machine.CurrentName} en {t:0} s (fase {golem.Phase}), vida jugador {GameState.Instance.Health}, muertes {_deaths}");
		Shot("story_jefe_derrotado");
	}

	/// <summary>Recorrido por la ciudad: capturas de cada distrito y una vista general.</summary>
	private async Task Tour()
	{
		await Load("res://level/city.tscn");
		await Seconds(2.5);
		Shot("ciudad_inicio");
		await Seconds(2.0);
		Shot("ciudad_dialogo");
		DialogueManager.Instance.Finish();
		await Seconds(0.3);
		var player = (Player)GetFirstNodeInGroup("player");
		var cam = CurrentScene.GetNode<CameraRig>("CameraRig");
		const float p = 48.66f;
		var stops = new (string, Vector3)[]
		{
			("mercado", new Vector3(0.5f * p + 5, 0, 0.5f * p - 4)),
			("industrial", new Vector3(2.5f * p, 0, 0.5f * p - 12)),
			("puerto", new Vector3(2.5f * p + 4, 0, 1.5f * p + 8)),
			("plaza", new Vector3(1.0f * p, 0, 1.0f * p)),
		};
		foreach ((string name, Vector3 at) in stops)
		{
			player.GlobalPosition = at;
			player.ResetPhysicsInterpolation();
			cam.Snap();
			await Seconds(0.6);
			Shot("ciudad_" + name);
		}
		cam.SetZoom(150.0f);
		player.GlobalPosition = new Vector3(1.5f * p, 0, 1.0f * p);
		cam.Snap();
		await Seconds(3.0);
		Shot("ciudad_mapa");
	}

	/// <summary>Un bot que pelea solo: apunta al enemigo más cercano, mantiene la distancia,
	/// esquiva las embestidas y usa el pulso cuando le rodean. Sirve para ver la IA y equilibrar.</summary>
	private async Task CombatBot()
	{
		await Load(OS.GetCmdlineUserArgs().Length > 1 ? OS.GetCmdlineUserArgs()[1] : "res://level/arena.tscn");
		await Seconds(1.2);
		Tap("debug_states");
		var player = (Player)GetFirstNodeInGroup("player");
		int deaths = 0;
		double t = 0.0;
		var rng = new RandomNumberGenerator { Seed = 7 };
		float side = 1.0f;
		double nextShot = 2.0, nextLog = 0.0;
		var stateLog = new Dictionary<string, string>();
		while (t < 60.0)
		{
			await Seconds(0.1);
			t += 0.1;
			if (!player.IsAlive)
			{
				deaths++;
				Release("fire");
				await Seconds(2.0);
				Log($"t={t:0.0} muerte #{deaths}; reintento");
				GameFlow.Instance.Retry();
				await Seconds(0.5);
				continue;
			}
			var enemies = new List<Enemy>();
			foreach (Node n in GetNodesInGroup("enemies"))
				if (n is Enemy e && e.IsAlive)
					enemies.Add(e);
			foreach (Enemy e in enemies)
			{
				string st = e.Machine.CurrentName;
				if (!stateLog.TryGetValue(e.Name, out string prev) || prev != st)
				{
					stateLog[e.Name] = st;
					Log($"t={t:0.0} {e.Name}: {prev ?? "-"} -> {st}");
				}
			}
			if (enemies.Count == 0)
			{
				Log($"t={t:0.0} todos destruidos. Muertes del jugador: {deaths}. Chatarra {GameState.Instance.Scrap}");
				break;
			}
			enemies.Sort((a, b) => a.GlobalPosition.DistanceTo(player.GlobalPosition).CompareTo(b.GlobalPosition.DistanceTo(player.GlobalPosition)));
			Enemy target = enemies[0];
			float dist = target.GlobalPosition.DistanceTo(player.GlobalPosition);
			AimAt(target.GlobalPosition);
			if (player.Weapon.IsVenting || dist > 30.0f)
				Release("fire");
			else
				Press("fire");
			// Movimiento: lateral alrededor del objetivo, alejándose si está muy cerca.
			if (rng.Randf() < 0.03f)
				side = -side;
			Vector3 to = (target.GlobalPosition - player.GlobalPosition).Normalized();
			Vector3 move = to.Cross(Vector3.Up) * side + (dist < 9.0f ? -to : dist > 16.0f ? to : Vector3.Zero);
			SetMove(move);
			bool lunging = false;
			int close = 0;
			foreach (Enemy e in enemies)
			{
				float d = e.GlobalPosition.DistanceTo(player.GlobalPosition);
				if (d < 11.0f)
					close++;
				if (e.Machine.CurrentName == "LungeState" && d < 12.0f)
					lunging = true;
			}
			if (lunging && player.DashCooldownLeft <= 0.0)
				Tap("dash");
			if (close >= 2 && player.Pulse.Charge >= 1.0f)
				Tap("pulse");
			if (t >= nextShot)
			{
				Shot($"combate_{(int)t:00}");
				nextShot += 6.0;
			}
			if (t >= nextLog)
			{
				nextLog += 3.0;
				Log($"t={t:0.0} vida {GameState.Instance.Health} calor {player.Weapon.Heat:0} enemigos {enemies.Count} más cerca {target.Name} a {dist:0.0} m ({target.Machine.CurrentName})");
			}
		}
		Release("fire");
		SetMove(Vector3.Zero);
		Log($"fin: t={t:0.0}, muertes {deaths}, bajas {GameState.Instance.Kills}");
	}

	/// <summary>Convierte una dirección del mundo en pulsaciones de las cuatro teclas de movimiento.</summary>
	private void SetMove(Vector3 world)
	{
		Camera3D cam = Root.GetViewport().GetCamera3D();
		Basis b = cam.GlobalBasis;
		Vector3 right = new Vector3(b.X.X, 0, b.X.Z).Normalized();
		Vector3 forward = new Vector3(-b.Z.X, 0, -b.Z.Z).Normalized();
		float x = world.Dot(right);
		float y = world.Dot(forward);
		SetAxis("move_right", "move_left", x);
		SetAxis("move_up", "move_down", y);
	}

	private static void SetAxis(string positive, string negative, float value)
	{
		Input.ActionRelease(positive);
		Input.ActionRelease(negative);
		if (value > 0.3f)
			Input.ActionPress(positive, Mathf.Min(value, 1.0f));
		else if (value < -0.3f)
			Input.ActionPress(negative, Mathf.Min(-value, 1.0f));
	}

	// --- Ayudas ---

	private async Task Load(string path)
	{
		ChangeSceneToFile(path);
		await Frame();
		await Frame();
		_scene = CurrentScene;
	}

	private static void Log(string text) => GD.Print("[playtest] " + text);

	private static void Press(string action) => Input.ActionPress(action);

	private static void Release(string action) => Input.ActionRelease(action);

	private void Tap(string action)
	{
		Input.ActionPress(action);
		CreateTimer(0.05).Timeout += () => Input.ActionRelease(action);
	}

	/// <summary>Mueve el ratón (virtualmente) sobre un punto del mundo.</summary>
	private void AimAt(Vector3 world)
	{
		Camera3D cam = Root.GetViewport().GetCamera3D();
		Vector2 screen = cam.UnprojectPosition(world + Vector3.Up * 2.6f);
		Root.WarpMouse(screen);
		Input.ParseInputEvent(new InputEventMouseMotion { Position = screen, GlobalPosition = screen });
	}

	private static void Click(Vector2 at)
	{
		Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
		Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at });
		Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at });
	}

	private async Task Frame() => await ToSignal(this, SceneTree.SignalName.ProcessFrame);

	private async Task Seconds(double s) => await ToSignal(CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

	private void Shot(string file)
	{
		DirAccess.MakeDirRecursiveAbsolute("res://shots");
		Root.GetTexture().GetImage().SavePng($"res://shots/{file}.png");
	}
}
