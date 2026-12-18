using Godot;

/// <summary>
/// Menús del nivel: pausa (con opciones y controles), derrota y victoria. Cada pantalla se muestra
/// cuando GameFlow cambia de estado (señal FlowChanged); los botones solo dan órdenes a GameFlow.
/// </summary>
public partial class Menus : CanvasLayer
{
	private Control _root;
	private Control _current;

	private static readonly System.Collections.Generic.Dictionary<string, (string Title, string Text)> Endings = new()
	{
		["reinicio"] = ("FINAL: REINICIO", "NODO vuelve a sus parámetros de fábrica. Las farolas se encienden una a una y los robots regresan a sus rutas. La ciudad recuerda cómo funcionar."),
		["simbiosis"] = ("FINAL: SIMBIOSIS", "Chispa y NODO comparten un mismo núcleo. La ciudad tiene ahora una mente que sabe dar los buenos días. T-7 vuelve al taller... de momento."),
		["demolicion"] = ("FINAL: DEMOLICIÓN", "El núcleo de NODO se apaga para siempre. Los robots se detienen donde estaban. La ciudad es libre, y está a oscuras."),
	};

	public override void _Ready()
	{
		Layer = 30;
		ProcessMode = ProcessModeEnum.Always;
		_root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = UiKit.Theme };
		_root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);
		GameFlow.Instance.FlowChanged += OnFlow;
	}

	public override void _ExitTree() => GameFlow.Instance.FlowChanged -= OnFlow;

	private void OnFlow(string state)
	{
		switch (state)
		{
			case "PausedState":
				ShowPause();
				break;
			case "GameOverState":
				ShowGameOver();
				break;
			case "VictoryState":
				GetTree().CreateTimer(3.0).Timeout += ShowVictory;
				break;
			default:
				Clear();
				break;
		}
	}

	private void Clear()
	{
		_current?.QueueFree();
		_current = null;
	}

	private VBoxContainer Open(float width, bool dim = true)
	{
		Clear();
		var holder = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
		holder.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(holder);
		_current = holder;
		if (dim)
		{
			var shade = new ColorRect { Color = new Color(0, 0, 0, 0.55f), MouseFilter = Control.MouseFilterEnum.Ignore };
			shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			holder.AddChild(shade);
		}
		(PanelContainer panel, VBoxContainer column) = UiKit.CenteredPanel(holder, width);
		Callable.From(() => UiKit.PopIn(panel)).CallDeferred();
		return column;
	}

	private static void FocusFirst(Container column)
	{
		foreach (Node n in column.GetChildren())
		{
			if (n is Button b)
			{
				b.CallDeferred(Control.MethodName.GrabFocus);
				return;
			}
		}
	}

	private void ShowPause()
	{
		VBoxContainer c = Open(460);
		UiKit.Title(c, "PAUSA");
		UiKit.Button(c, "Continuar", () => GameFlow.Instance.Resume());
		UiKit.Button(c, "Opciones", ShowOptions);
		UiKit.Button(c, "Controles", ShowControls);
		UiKit.Button(c, "Salir al título", () => GameFlow.Instance.GoToTitle());
		FocusFirst(c);
	}

	private void ShowOptions()
	{
		VBoxContainer c = Open(560);
		UiKit.Title(c, "OPCIONES", 32);
		UiKit.Slider(c, "Música", Settings.MusicVolume, Settings.SetMusic);
		UiKit.Slider(c, "Efectos", Settings.SfxVolume, Settings.SetSfx);
		var full = new CheckButton { Text = "Pantalla completa", ButtonPressed = Settings.Fullscreen, Visible = !OS.HasFeature("mobile") };
		full.Toggled += Settings.SetFullscreen;
		c.AddChild(full);
		var perf = new CheckButton { Text = "Modo rendimiento (sin SSAO ni antialiasing)", ButtonPressed = Settings.Performance };
		perf.Toggled += Settings.SetPerformance;
		c.AddChild(perf);
		var touchRow = new HBoxContainer();
		touchRow.AddChild(new Label { Text = "Controles táctiles", CustomMinimumSize = new Vector2(170, 0) });
		var touch = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		touch.AddItem("Automático");
		touch.AddItem("Siempre");
		touch.AddItem("Nunca");
		touch.Selected = Settings.TouchMode;
		touch.ItemSelected += i => Settings.SetTouchMode((int)i);
		touchRow.AddChild(touch);
		c.AddChild(touchRow);
		UiKit.Button(c, "Volver", ShowPause);
		FocusFirst(c);
	}

	private void ShowControls()
	{
		VBoxContainer c = Open(720);
		UiKit.Title(c, "CONTROLES", 32);
		UiKit.Text(c, UiKit.ControlsText);
		UiKit.Button(c, "Volver", ShowPause);
		FocusFirst(c);
	}

	private void ShowGameOver()
	{
		VBoxContainer c = Open(520);
		UiKit.Title(c, "T-7 DESTRUIDO", 44, new Color(1.0f, 0.35f, 0.3f));
		UiKit.Text(c, "Chispa: «¡Te recompongo en la última estación de carga! Aguanta...»");
		UiKit.Button(c, "Reintentar desde la estación", () => GameFlow.Instance.Retry());
		UiKit.Button(c, "Salir al título", () => GameFlow.Instance.GoToTitle());
		FocusFirst(c);
	}

	private void ShowVictory()
	{
		GameState gs = GameState.Instance;
		(string title, string text) = Endings.TryGetValue(gs.EndingId, out var e) ? e : ("FIN", "");
		VBoxContainer c = Open(760);
		UiKit.Title(c, title, 42, new Color(1.0f, 0.85f, 0.4f));
		UiKit.Text(c, text, 21);
		UiKit.Text(c, $"Tiempo {GameState.FormatTime(gs.PlayTime)}   ·   Robots desactivados {gs.Kills}   ·   Chatarra {gs.Scrap}", 18);
		string trust = gs.Story.TryGetValue("chispa_trust", out object t) && t is double d ? ((int)d).ToString() : "0";
		string mercy = gs.Story.TryGetValue("mercy", out object m) && m is double dm ? ((int)dm).ToString() : "0";
		UiKit.Text(c, $"Confianza de Chispa {trust}   ·   Compasión {mercy}   ·   Vigía {(gs.StoryText("vigia_choice") == "" ? "sin encontrar" : gs.StoryText("vigia_choice"))}", 18);
		UiKit.Text(c, "Hay tres finales. Lo que dices y lo que haces por el camino decide cuáles puedes elegir.", 16);
		UiKit.Button(c, "Volver al título", () => GameFlow.Instance.GoToTitle());
		FocusFirst(c);
	}
}
