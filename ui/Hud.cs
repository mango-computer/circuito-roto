using Godot;

/// <summary>
/// Interfaz de juego. No consulta a nadie cada fotograma: se suscribe al bus de eventos y cambia
/// cuando algo cambia (vida, calor, chatarra, objetivo, jefe...). Solo la flecha del objetivo y la
/// mira se recolocan cada fotograma, porque dependen de la cámara.
/// </summary>
public partial class Hud : CanvasLayer
{
	private static readonly Color Cyan = new(0.4f, 0.9f, 1.0f);
	private static readonly Color Amber = new(1.0f, 0.75f, 0.25f);
	private static readonly Color Danger = new(1.0f, 0.3f, 0.25f);

	private Control _root;
	private ProgressBar _health;
	private Label _healthText;
	private ProgressBar _heat;
	private Label _heatText;
	private ProgressBar _pulse;
	private Label _pulseText;
	private Label _scrap;
	private Label _relays;
	private Label _objective;
	private Label _message;
	private Label _prompt;
	private Label _zone;
	private Control _bossPanel;
	private ProgressBar _bossBar;
	private Label _bossName;
	private Control _relayPanel;
	private ProgressBar _relayBar;
	private Label _relayText;
	private Control _arrow;
	private Label _arrowDistance;
	private Control _crosshair;
	private ColorRect _vignette;
	private PanelContainer _radio;
	private Label _radioName;
	private Label _radioText;
	private Tween _radioTween;
	private ShaderMaterial _vignetteMat;
	private bool _lowHealth;
	private Tween _messageTween;
	private Tween _zoneTween;
	private Vector3 _markerAt;
	private bool _markerVisible;
	private double _relayHideTimer;

	public override void _Ready()
	{
		Layer = 10;
		Build();
		Events bus = Events.Bus;
		bus.PlayerHealthChanged += OnHealth;
		bus.PlayerHeatChanged += OnHeat;
		bus.PlayerAbilityChanged += OnPulse;
		bus.ScrapChanged += OnScrap;
		bus.RelaysChanged += OnRelays;
		bus.ObjectiveChanged += OnObjective;
		bus.ObjectiveMarkerChanged += OnMarker;
		bus.MessageShown += OnMessage;
		bus.PromptChanged += OnPrompt;
		bus.ZoneEntered += OnZone;
		bus.BossStarted += OnBossStarted;
		bus.BossHealthChanged += OnBossHealth;
		bus.BossDefeated += OnBossDefeated;
		bus.RelayStateChanged += OnRelayState;
		bus.DamageDealt += OnDamage;
		bus.Radio += OnRadio;
		GameFlow.Instance.FlowChanged += OnFlow;
		InputDevice.Changed += OnDevice;
		GameState gs = GameState.Instance;
		OnHealth(gs.Health, gs.MaxHealth);
		OnScrap(gs.Scrap);
		OnRelays(gs.RelaysOnline, gs.RelaysTotal);
		OnHeat(0, false);
		OnPulse(1);
	}

	public override void _ExitTree()
	{
		Events bus = Events.Bus;
		bus.PlayerHealthChanged -= OnHealth;
		bus.PlayerHeatChanged -= OnHeat;
		bus.PlayerAbilityChanged -= OnPulse;
		bus.ScrapChanged -= OnScrap;
		bus.RelaysChanged -= OnRelays;
		bus.ObjectiveChanged -= OnObjective;
		bus.ObjectiveMarkerChanged -= OnMarker;
		bus.MessageShown -= OnMessage;
		bus.PromptChanged -= OnPrompt;
		bus.ZoneEntered -= OnZone;
		bus.BossStarted -= OnBossStarted;
		bus.BossHealthChanged -= OnBossHealth;
		bus.BossDefeated -= OnBossDefeated;
		bus.RelayStateChanged -= OnRelayState;
		bus.DamageDealt -= OnDamage;
		bus.Radio -= OnRadio;
		GameFlow.Instance.FlowChanged -= OnFlow;
		InputDevice.Changed -= OnDevice;
		Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	// --- Construcción ---

	private void Build()
	{
		_root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		_root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);

		var stats = new VBoxContainer { Position = new Vector2(24, 20), CustomMinimumSize = new Vector2(330, 0) };
		stats.AddThemeConstantOverride("separation", 6);
		_root.AddChild(stats);
		(_health, _healthText) = Bar(stats, "INTEGRIDAD", new Color(0.35f, 0.95f, 0.55f), 22);
		(_heat, _heatText) = Bar(stats, "CALOR", Amber, 12);
		(_pulse, _pulseText) = Bar(stats, "PULSO", Cyan, 12);

		var right = new VBoxContainer();
		right.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
		right.OffsetLeft = -260;
		right.OffsetRight = -24;
		right.OffsetTop = 20;
		right.Alignment = BoxContainer.AlignmentMode.End;
		_root.AddChild(right);
		_scrap = MakeLabel(right, "", 24, Amber, HorizontalAlignment.Right);
		_relays = MakeLabel(right, "", 20, Cyan, HorizontalAlignment.Right);

		var objPanel = new PanelContainer();
		objPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
		objPanel.OffsetTop = 18;
		objPanel.GrowHorizontal = Control.GrowDirection.Both;
		objPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.45f), ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 6, ContentMarginBottom = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6 });
		_root.AddChild(objPanel);
		_objective = MakeLabel(objPanel, "", 20, Colors.White, HorizontalAlignment.Center);

		_zone = MakeLabel(_root, "", 52, Colors.White, HorizontalAlignment.Center);
		_zone.Modulate = new Color(1, 1, 1, 0);
		_zone.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
		_zone.OffsetTop = 120;
		_zone.GrowHorizontal = Control.GrowDirection.Both;
		_zone.AddThemeConstantOverride("outline_size", 10);
		_zone.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));

		_message = MakeLabel(_root, "", 26, Colors.White, HorizontalAlignment.Center);
		_message.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
		_message.OffsetTop = -190;
		_message.GrowHorizontal = Control.GrowDirection.Both;
		_message.AddThemeConstantOverride("outline_size", 8);
		_message.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));

		_prompt = MakeLabel(_root, "", 24, new Color(0.7f, 1.0f, 0.8f), HorizontalAlignment.Center);
		_prompt.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
		_prompt.OffsetTop = -120;
		_prompt.GrowHorizontal = Control.GrowDirection.Both;
		_prompt.AddThemeConstantOverride("outline_size", 8);
		_prompt.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));

		_bossPanel = new VBoxContainer { Visible = false };
		_bossPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
		_bossPanel.OffsetLeft = -360;
		_bossPanel.OffsetRight = 360;
		_bossPanel.OffsetTop = -70;
		_root.AddChild(_bossPanel);
		_bossName = MakeLabel(_bossPanel, "", 22, Danger, HorizontalAlignment.Center);
		_bossBar = MakeProgress(_bossPanel, Danger, 18);

		_relayPanel = new VBoxContainer { Visible = false };
		_relayPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
		_relayPanel.OffsetLeft = -220;
		_relayPanel.OffsetRight = 220;
		_relayPanel.OffsetTop = 64;
		_root.AddChild(_relayPanel);
		_relayText = MakeLabel(_relayPanel, "", 18, Amber, HorizontalAlignment.Center);
		_relayBar = MakeProgress(_relayPanel, Amber, 14);

		_arrow = new ObjectiveArrow { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		_root.AddChild(_arrow);
		_arrowDistance = MakeLabel(_arrow, "", 16, Cyan, HorizontalAlignment.Center);
		_arrowDistance.Position = new Vector2(-40, 22);
		_arrowDistance.Size = new Vector2(80, 20);

		_crosshair = new Crosshair { MouseFilter = Control.MouseFilterEnum.Ignore };
		_root.AddChild(_crosshair);

		// Radio: subtítulo abajo a la izquierda que no detiene la partida.
		_radio = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		_radio.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
		_radio.OffsetLeft = 24;
		_radio.OffsetRight = 560;
		_radio.OffsetTop = -150;
		_radio.OffsetBottom = -24;
		_radio.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.03f, 0.05f, 0.08f, 0.8f), BorderColor = new Color(0.45f, 0.8f, 0.5f, 0.8f), BorderWidthLeft = 4, ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 8, ContentMarginBottom = 8 });
		_root.AddChild(_radio);
		var radioCol = new VBoxContainer();
		_radio.AddChild(radioCol);
		_radioName = MakeLabel(radioCol, "", 17, new Color(0.7f, 0.95f, 0.5f), HorizontalAlignment.Left);
		_radioText = MakeLabel(radioCol, "", 19, Colors.White, HorizontalAlignment.Left);
		_radioText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_radioText.CustomMinimumSize = new Vector2(500, 0);

		// Viñeta roja que late cuando queda poca integridad.
		_vignetteMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://ui/vignette.gdshader") };
		_vignette = new ColorRect { Material = _vignetteMat, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
		_vignette.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(_vignette);
		_root.MoveChild(_vignette, 0);
	}

	private static (ProgressBar, Label) Bar(Container parent, string title, Color color, int height)
	{
		var row = new HBoxContainer();
		parent.AddChild(row);
		Label name = MakeLabel(row, title, 14, new Color(0.85f, 0.9f, 0.95f), HorizontalAlignment.Left);
		name.CustomMinimumSize = new Vector2(96, 0);
		var stack = new Control { CustomMinimumSize = new Vector2(230, height), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		row.AddChild(stack);
		ProgressBar bar = MakeProgress(stack, color, height);
		bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		Label text = MakeLabel(stack, "", 13, Colors.White, HorizontalAlignment.Center);
		text.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		text.VerticalAlignment = VerticalAlignment.Center;
		return (bar, text);
	}

	private static ProgressBar MakeProgress(Node parent, Color color, int height)
	{
		var bar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, height), MaxValue = 1.0, Step = 0.001 };
		bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.05f, 0.06f, 0.08f, 0.75f), BorderColor = new Color(1, 1, 1, 0.15f), BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1 });
		bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = color });
		parent.AddChild(bar);
		return bar;
	}

	private static Label MakeLabel(Node parent, string text, int size, Color color, HorizontalAlignment align)
	{
		var label = new Label { Text = text, HorizontalAlignment = align, MouseFilter = Control.MouseFilterEnum.Ignore };
		label.AddThemeFontSizeOverride("font_size", size);
		label.AddThemeColorOverride("font_color", color);
		label.AddThemeConstantOverride("outline_size", 6);
		label.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.7f));
		parent.AddChild(label);
		return label;
	}

	private static void SetFill(ProgressBar bar, Color color) =>
		((StyleBoxFlat)bar.GetThemeStylebox("fill")).BgColor = color;

	// --- Eventos ---

	private void OnHealth(int health, int max)
	{
		float ratio = max > 0 ? (float)health / max : 0;
		Tween t = _health.CreateTween();
		t.TweenProperty(_health, "value", (double)ratio, 0.2);
		_healthText.Text = $"{health} / {max}";
		SetFill(_health, ratio < 0.3f ? Danger : new Color(0.35f, 0.95f, 0.55f));
		bool low = health > 0 && ratio < 0.3f;
		if (low && !_lowHealth)
			Events.Sound("alarm", Vector3.Zero);
		_lowHealth = low;
		_vignette.Visible = low;
	}

	private void OnHeat(float heat, bool overheated)
	{
		_heat.Value = heat;
		SetFill(_heat, overheated ? Danger : heat > 0.75f ? new Color(1.0f, 0.5f, 0.2f) : Amber);
		_heatText.Text = overheated ? "¡PURGANDO!" : "";
	}

	private void OnPulse(float charge)
	{
		_pulse.Value = charge;
		_pulseText.Text = charge >= 1.0f ? $"LISTO {InputDevice.PulseLabel}" : "";
		SetFill(_pulse, charge >= 1.0f ? Cyan : new Color(0.25f, 0.45f, 0.55f));
	}

	private void OnScrap(int scrap) => _scrap.Text = $"Chatarra: {scrap}";

	private void OnRelays(int online, int total) => _relays.Text = $"Repetidores {online}/{total}";

	private void OnObjective(string text)
	{
		_objective.Text = text;
		_objective.GetParent<Control>().Visible = text != "";
		_objective.Modulate = new Color(1, 1, 0.6f);
		_objective.CreateTween().TweenProperty(_objective, "modulate", Colors.White, 1.0);
	}

	private void OnMarker(Vector3 at, bool visible)
	{
		_markerAt = at;
		_markerVisible = visible;
	}

	private void OnMessage(string text, float seconds)
	{
		_message.Text = text;
		_message.Modulate = Colors.White;
		_messageTween?.Kill();
		_messageTween = _message.CreateTween();
		_messageTween.TweenInterval(seconds);
		_messageTween.TweenProperty(_message, "modulate:a", 0.0f, 0.5);
	}

	private string _promptText = "";

	private void OnPrompt(string text)
	{
		_promptText = text;
		_prompt.Text = text != "" ? $"{InputDevice.InteractLabel}  {text}" : "";
	}

	private void OnDevice(InputKind kind)
	{
		OnPrompt(_promptText);
		OnPulse((float)_pulse.Value);
		_crosshair.Visible = kind != InputKind.Touch && GameFlow.Instance.CanPlayerAct;
	}

	private void OnZone(string zone)
	{
		_zone.Text = zone;
		_zoneTween?.Kill();
		// Se desvanece todo el rótulo (texto y contorno) con modulate.
		_zone.Modulate = new Color(1, 1, 1, 0);
		_zoneTween = _zone.CreateTween();
		_zoneTween.TweenProperty(_zone, "modulate:a", 1.0f, 0.5);
		_zoneTween.TweenInterval(2.0);
		_zoneTween.TweenProperty(_zone, "modulate:a", 0.0f, 0.8);
		Events.Sound("zone", Vector3.Zero);
	}

	private void OnBossStarted(string name, int max)
	{
		_bossName.Text = name;
		_bossBar.Value = 1.0;
		_bossPanel.Visible = true;
	}

	private void OnBossHealth(int health, int max) =>
		_bossBar.CreateTween().TweenProperty(_bossBar, "value", max > 0 ? (double)health / max : 0.0, 0.15);

	private void OnBossDefeated() => _bossPanel.Visible = false;

	private void OnRelayState(string id, string state, float progress)
	{
		_relayPanel.Visible = state != "online";
		_relayBar.Value = progress;
		_relayText.Text = state == "paused" ? $"SEÑAL EN PAUSA: vuelve al repetidor ({progress:P0})" : $"Subiendo señal... {progress:P0}";
		SetFill(_relayBar, state == "paused" ? Danger : Amber);
		_relayHideTimer = 1.0;
	}

	private readonly System.Collections.Generic.Dictionary<ulong, DamageNumber> _numbers = new();

	/// <summary>Los impactos seguidos al mismo objetivo se suman en un solo número.</summary>
	private void OnDamage(Node3D target, int amount, Vector3 at)
	{
		if (target is Player || amount <= 0 || !IsInstanceValid(target))
			return;
		ulong id = target.GetInstanceId();
		if (_numbers.TryGetValue(id, out DamageNumber last) && IsInstanceValid(last) && last.Add(amount))
			return;
		_numbers[id] = DamageNumber.Spawn(target, at, amount);
	}

	private void OnRadio(string speakerId, string text)
	{
		DialogueManager.Instance.Speakers.TryGetValue(speakerId, out SpeakerData speaker);
		_radioName.Text = $"RADIO · {speaker?.Name ?? speakerId}";
		_radioText.Text = text;
		_radio.Visible = true;
		_radio.Modulate = Colors.White;
		_radioTween?.Kill();
		_radioTween = _radio.CreateTween();
		_radioTween.TweenInterval(Mathf.Clamp(text.Length / 14.0f, 3.5f, 8.0f));
		_radioTween.TweenProperty(_radio, "modulate:a", 0.0f, 0.6);
		_radioTween.TweenCallback(Callable.From(() => _radio.Visible = false));
		Events.Sound("radio", Vector3.Zero);
	}

	private void OnFlow(string state)
	{
		bool playing = state == "PlayingState";
		_root.Visible = state != "TitleState" && state != "VictoryState";
		_crosshair.Visible = playing && !InputDevice.IsTouch;
		Input.MouseMode = playing ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;
	}

	public override void _Process(double delta)
	{
		_relayHideTimer -= delta;
		if (_relayHideTimer <= 0.0)
			_relayPanel.Visible = false;
		_crosshair.Position = _root.GetLocalMousePosition();
		UpdateArrow();
	}

	/// <summary>Flecha al objetivo: sobre él si está en pantalla; si no, en el borde, apuntando hacia él.</summary>
	private void UpdateArrow()
	{
		Camera3D cam = GetViewport().GetCamera3D();
		if (!_markerVisible || cam == null || GetTree().GetFirstNodeInGroup("player") is not Node3D player)
		{
			_arrow.Visible = false;
			return;
		}
		Vector2 size = _root.Size;
		Vector2 target = cam.UnprojectPosition(_markerAt + Vector3.Up * 6.0f);
		Vector2 center = size / 2.0f;
		var margin = new Vector2(60, 60);
		bool onScreen = target.X > margin.X && target.X < size.X - margin.X && target.Y > margin.Y && target.Y < size.Y - margin.Y;
		Vector2 pos = target;
		float angle = Mathf.Pi / 2.0f;
		if (!onScreen)
		{
			Vector2 dir = (target - center).Normalized();
			Vector2 half = center - margin;
			float t = Mathf.Min(Mathf.Abs(half.X / (dir.X == 0 ? 0.0001f : dir.X)), Mathf.Abs(half.Y / (dir.Y == 0 ? 0.0001f : dir.Y)));
			pos = center + dir * t;
			angle = dir.Angle();
		}
		_arrow.Visible = true;
		_arrow.Position = pos;
		_arrow.Rotation = angle;
		_arrowDistance.Rotation = -angle;
		_arrowDistance.Text = $"{Enemy.Flat(_markerAt - player.GlobalPosition).Length():0} m";
	}
}

/// <summary>Triángulo que apunta al objetivo (dibujado, sin texturas).</summary>
public partial class ObjectiveArrow : Control
{
	public override void _Process(double delta) => QueueRedraw();

	public override void _Draw()
	{
		float pulse = 1.0f + 0.12f * Mathf.Sin(Time.GetTicksMsec() / 150.0f);
		Vector2[] tri = { new Vector2(18, 0) * pulse, new Vector2(-10, -12) * pulse, new Vector2(-10, 12) * pulse };
		DrawColoredPolygon(tri, new Color(0.4f, 0.9f, 1.0f, 0.9f));
		DrawPolyline(new[] { tri[0], tri[1], tri[2], tri[0] }, new Color(0, 0, 0, 0.8f), 2.0f);
	}
}

/// <summary>Mira del ratón.</summary>
public partial class Crosshair : Control
{
	public override void _Draw()
	{
		var c = new Color(0.6f, 0.95f, 1.0f, 0.9f);
		DrawArc(Vector2.Zero, 12, 0, Mathf.Tau, 24, c, 2.0f);
		foreach (Vector2 d in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
			DrawLine(d * 6, d * 18, c, 2.0f);
	}
}

/// <summary>Número de daño que sube y se desvanece sobre el objetivo.</summary>
public partial class DamageNumber : Label3D
{
	private int _total;
	private double _age;

	/// <summary>Suma daño a este número si aún es reciente. False si ya está desvaneciéndose.</summary>
	public bool Add(int amount)
	{
		if (_age > 0.35)
			return false;
		_total += amount;
		Text = _total.ToString();
		Modulate = _total >= 40 ? new Color(1.0f, 0.75f, 0.2f) : Colors.White;
		Scale = Vector3.One * Mathf.Min(1.0f + _total / 200.0f, 1.8f);
		return true;
	}

	public override void _Process(double delta) => _age += delta;

	public static DamageNumber Spawn(Node from, Vector3 at, int amount)
	{
		var label = new DamageNumber
		{
			_total = amount,
			Text = amount.ToString(),
			FontSize = 72,
			OutlineSize = 18,
			PixelSize = 0.012f,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			Modulate = amount >= 20 ? new Color(1.0f, 0.75f, 0.2f) : Colors.White,
		};
		// Posición antes de entrar al árbol: _Ready anima desde ella (la escena raíz está en el origen).
		label.Position = at + new Vector3((float)GD.RandRange(-0.6, 0.6), 2.0f, (float)GD.RandRange(-0.6, 0.6));
		Combat.SceneRoot(from).AddChild(label);
		return label;
	}

	public override void _Ready()
	{
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		Tween t = CreateTween().SetParallel();
		t.TweenProperty(this, "position:y", Position.Y + 1.8f, 0.9).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
		t.TweenProperty(this, "modulate:a", 0.0f, 0.4).SetDelay(0.5);
		t.Chain().TweenCallback(Callable.From(QueueFree));
	}
}
