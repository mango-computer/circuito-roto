using System.Collections.Generic;
using Godot;

/// <summary>
/// Cuadro de diálogo al estilo novela visual: retrato 3D del robot que habla (en su propio
/// SubViewport, con su luz y su cámara), nombre de color, texto que se escribe solo y opciones
/// navegables con teclado, ratón o mando (también con las teclas 1-9).
/// Solo muestra: el DialogueManager le pasa líneas y opciones y escucha sus señales.
/// </summary>
public partial class DialogueBox : CanvasLayer
{
	[Signal] public delegate void AdvanceRequestedEventHandler();
	[Signal] public delegate void ChoiceMadeEventHandler(int index);

	private const float CharsPerSecond = 55.0f;

	public RichTextLabel TextLabel { get; private set; }
	public Label NameLabel { get; private set; }
	public Control ContinueMark { get; private set; }
	public VBoxContainer ChoicesBox { get; private set; }
	public bool Typing { get; private set; }
	public bool ChoicesVisible => _choicesVisible;

	private Control _root;
	private PanelContainer _portraitFrame;
	private SubViewport _portraitViewport;
	private Node3D _portraitStage;
	private RobotRig _portraitRig;
	private string _portraitRobot = "";
	private Tween _typeTween;
	private readonly List<DialogueChoice> _pendingChoices = new();
	private bool _choicesVisible;
	private ulong _openedMsec;
	private float _blink;

	public override void _Ready()
	{
		Layer = 40;
		ProcessMode = ProcessModeEnum.Always;
		BuildUi();
		Visible = false;
	}

	private void BuildUi()
	{
		_root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		_root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);

		var bottom = new HBoxContainer();
		bottom.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
		bottom.OffsetLeft = 40;
		bottom.OffsetRight = -40;
		bottom.OffsetTop = -250;
		bottom.OffsetBottom = -30;
		// Con muchas opciones el cuadro crece hacia arriba en vez de salirse por abajo.
		bottom.GrowVertical = Control.GrowDirection.Begin;
		bottom.AddThemeConstantOverride("separation", 16);
		_root.AddChild(bottom);

		// Retrato 3D.
		_portraitFrame = new PanelContainer { CustomMinimumSize = new Vector2(220, 220), SizeFlagsVertical = Control.SizeFlags.ShrinkEnd };
		_portraitFrame.AddThemeStyleboxOverride("panel", Panel(new Color(0.06f, 0.08f, 0.11f, 0.92f), new Color(0.4f, 0.75f, 0.9f)));
		bottom.AddChild(_portraitFrame);
		var container = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(212, 212) };
		_portraitFrame.AddChild(container);
		// En móvil sin MSAA: en el Vulkan del emulador de Android la vista con MSAA no llega a crear
		// sus búferes y el renderizador Mobile aborta al abrir el primer diálogo.
		_portraitViewport = new SubViewport
		{
			OwnWorld3D = true,
			TransparentBg = true,
			Size = new Vector2I(256, 256),
			Msaa3D = OS.HasFeature("mobile") ? Viewport.Msaa.Disabled : Viewport.Msaa.Msaa2X,
		};
		container.AddChild(_portraitViewport);
		if (DebugFlags.Has("sin_retrato"))
			_portraitViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
		_portraitStage = new Node3D();
		_portraitViewport.AddChild(_portraitStage);
		_portraitStage.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-30, 30, 0), LightEnergy = 1.4f });
		_portraitStage.AddChild(new WorldEnvironment
		{
			Environment = new Environment
			{
				BackgroundMode = Environment.BGMode.ClearColor,
				AmbientLightSource = Environment.AmbientSource.Color,
				AmbientLightColor = new Color(0.55f, 0.6f, 0.75f),
				AmbientLightEnergy = 0.8f,
				TonemapMode = Environment.ToneMapper.Agx,
				GlowEnabled = true,
			},
		});

		// Texto.
		var textPanel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		textPanel.AddThemeStyleboxOverride("panel", Panel(new Color(0.05f, 0.06f, 0.09f, 0.9f), new Color(0.3f, 0.5f, 0.6f)));
		bottom.AddChild(textPanel);
		// Los paneles se quedan el clic del ratón (no llega a _UnhandledInput): lo atienden aquí.
		textPanel.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
		textPanel.GuiInput += OnPanelInput;
		_portraitFrame.GuiInput += OnPanelInput;
		var margin = new MarginContainer();
		foreach (string side in new[] { "left", "right", "top", "bottom" })
			margin.AddThemeConstantOverride("margin_" + side, 18);
		textPanel.AddChild(margin);
		var column = new VBoxContainer();
		column.AddThemeConstantOverride("separation", 8);
		margin.AddChild(column);
		NameLabel = new Label();
		NameLabel.AddThemeFontSizeOverride("font_size", 24);
		column.AddChild(NameLabel);
		// Ignora el ratón para que el clic llegue al panel (que avanza el diálogo).
		TextLabel = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
		TextLabel.AddThemeFontSizeOverride("normal_font_size", 24);
		TextLabel.AddThemeColorOverride("default_color", new Color(0.95f, 0.95f, 0.98f));
		column.AddChild(TextLabel);
		ChoicesBox = new VBoxContainer();
		ChoicesBox.AddThemeConstantOverride("separation", 6);
		column.AddChild(ChoicesBox);
		// Triángulo dibujado, no el carácter ▼: no está en la fuente y buscarlo en las del sistema
		// bloqueaba un móvil Android ~20 s.
		ContinueMark = new DownArrow { Color = new Color(0.5f, 0.9f, 1.0f), CustomMinimumSize = new Vector2(18, 14), SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
		column.AddChild(ContinueMark);
	}

	/// <summary>Marca de "toca para seguir": un triángulo que apunta hacia abajo.</summary>
	private partial class DownArrow : Control
	{
		public Color Color { get; set; } = Colors.White;

		public override void _Draw() =>
			DrawColoredPolygon(new[] { Vector2.Zero, new Vector2(Size.X, 0), new Vector2(Size.X / 2.0f, Size.Y) }, Color);
	}

	private static StyleBoxFlat Panel(Color bg, Color border) => new()
	{
		BgColor = bg,
		BorderColor = border,
		BorderWidthBottom = 2,
		BorderWidthTop = 2,
		BorderWidthLeft = 2,
		BorderWidthRight = 2,
		CornerRadiusBottomLeft = 6,
		CornerRadiusBottomRight = 6,
		CornerRadiusTopLeft = 6,
		CornerRadiusTopRight = 6,
	};

	public void Open()
	{
		Visible = true;
		_openedMsec = Time.GetTicksMsec();
		TextLabel.Text = "";
		NameLabel.Text = "";
		ContinueMark.Visible = false;
		var tween = _root.CreateTween();
		_root.Modulate = new Color(1, 1, 1, 0);
		tween.TweenProperty(_root, "modulate:a", 1.0f, 0.15);
	}

	public void Close()
	{
		_typeTween?.Kill();
		Typing = false;
		ClearChoices();
		Visible = false;
	}

	public void ShowLine(SpeakerData speaker, string text)
	{
		ClearChoices();
		SetSpeaker(speaker);
		TextLabel.Text = text;
		TextLabel.VisibleRatio = 0.0f;
		ContinueMark.Visible = false;
		Typing = true;
		_typeTween?.Kill();
		float duration = Mathf.Max(TextLabel.GetParsedText().Length / CharsPerSecond, 0.05f);
		_typeTween = CreateTween();
		_typeTween.TweenProperty(TextLabel, "visible_ratio", 1.0f, duration);
		_typeTween.Finished += FinishTyping;
		if (_portraitRig != null)
			_portraitRig.Recoil(0.25f); // Un pequeño gesto al empezar a hablar.
	}

	/// <summary>Clic en el cuadro: termina de escribir el texto o pasa a la siguiente línea.</summary>
	private void OnPanelInput(InputEvent e)
	{
		if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } || _choicesVisible)
			return;
		if (Time.GetTicksMsec() - _openedMsec < 150)
			return;
		GetViewport().SetInputAsHandled();
		if (Typing)
			FinishTyping();
		else if (ContinueMark.Visible)
			RequestAdvance();
	}

	public void ShowChoices(List<DialogueChoice> choices)
	{
		_pendingChoices.Clear();
		_pendingChoices.AddRange(choices);
		if (!Typing)
			BuildChoices();
	}

	/// <summary>Muestra el texto entero de golpe (o, si ya estaba, las opciones pendientes).</summary>
	public void FinishTyping()
	{
		_typeTween?.Kill();
		TextLabel.VisibleRatio = 1.0f;
		Typing = false;
		if (_pendingChoices.Count > 0)
			BuildChoices();
		else if (!_choicesVisible)
			ContinueMark.Visible = true;
	}

	private void BuildChoices()
	{
		ClearButtons();
		for (int i = 0; i < _pendingChoices.Count; i++)
		{
			var button = new Button
			{
				Text = $"{i + 1}.  {_pendingChoices[i].Text}",
				Alignment = HorizontalAlignment.Left,
				FocusMode = Control.FocusModeEnum.All,
			};
			button.AddThemeFontSizeOverride("font_size", 21);
			int index = i;
			button.Pressed += () => Pick(index);
			ChoicesBox.AddChild(button);
		}
		_pendingChoices.Clear();
		_choicesVisible = true;
		ContinueMark.Visible = false;
		if (ChoicesBox.GetChildCount() > 0)
			ChoicesBox.GetChild<Button>(0).GrabFocus();
	}

	public void Pick(int index)
	{
		if (!_choicesVisible || index < 0 || index >= ChoicesBox.GetChildCount())
			return;
		ClearChoices();
		Events.Sound("ui_accept", Vector3.Zero);
		EmitSignal(SignalName.ChoiceMade, index);
	}

	public void RequestAdvance() => EmitSignal(SignalName.AdvanceRequested);

	private void ClearChoices()
	{
		_pendingChoices.Clear();
		ClearButtons();
	}

	private void ClearButtons()
	{
		_choicesVisible = false;
		foreach (Node child in ChoicesBox.GetChildren())
		{
			ChoicesBox.RemoveChild(child);
			child.QueueFree();
		}
	}

	public override void _Process(double delta)
	{
		if (_portraitRig != null)
			_portraitRig.AimYaw = Mathf.Sin(Time.GetTicksMsec() / 900.0f) * 0.25f;
		if (!ContinueMark.Visible)
			return;
		_blink += (float)delta;
		ContinueMark.Modulate = new Color(1, 1, 1, 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(_blink * 3.0f)));
	}

	public override void _UnhandledInput(InputEvent e)
	{
		if (!Visible || Time.GetTicksMsec() - _openedMsec < 150)
			return;
		if (_choicesVisible)
		{
			if (e is InputEventKey { Pressed: true, Echo: false } key)
			{
				Key code = key.PhysicalKeycode;
				int number = code >= Key.Key1 && code <= Key.Key9 ? (int)code - (int)Key.Key1
					: code >= Key.Kp1 && code <= Key.Kp9 ? (int)code - (int)Key.Kp1 : -1;
				if (number >= 0 && number < ChoicesBox.GetChildCount())
				{
					GetViewport().SetInputAsHandled();
					Pick(number);
				}
			}
			return;
		}
		bool advance = e.IsActionPressed("ui_accept") || e.IsActionPressed("interact") || e.IsActionPressed("fire");
		if (advance && !e.IsEcho())
		{
			GetViewport().SetInputAsHandled();
			if (Typing)
				FinishTyping();
			else if (ContinueMark.Visible)
				RequestAdvance();
		}
	}

	// --- Retrato y nombre ---

	private void SetSpeaker(SpeakerData speaker)
	{
		NameLabel.Text = speaker?.Name ?? "";
		NameLabel.AddThemeColorOverride("font_color", speaker != null ? new Color(speaker.Color) : Colors.White);
		string robot = speaker?.Robot ?? "";
		_portraitFrame.Visible = robot != "";
		if (robot == _portraitRobot)
			return;
		_portraitRobot = robot;
		_portraitRig?.QueueFree();
		_portraitRig = null;
		foreach (Node n in _portraitStage.GetChildren())
			if (n is Camera3D)
				n.QueueFree();
		if (robot == "")
			return;
		_portraitRig = new RobotRig { RobotId = robot };
		_portraitStage.AddChild(_portraitRig);
		_portraitRig.SnapTo(0.0f, 0.0f);
		// Encuadre de busto: la cámara mira al tercio superior del robot desde delante.
		float h = _portraitRig.Height;
		var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = h * 0.75f, Current = true };
		_portraitStage.AddChild(cam);
		cam.Position = new Vector3(h * 0.6f, h * 0.75f, -h * 1.6f);
		cam.LookAt(new Vector3(0, h * 0.62f, 0));
	}
}
