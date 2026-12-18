using Godot;

/// <summary>
/// Controles táctiles de doble stick para móvil. Todo pasa por las mismas acciones que el teclado
/// y el mando, así el jugador no sabe de dónde le llega la entrada:
/// - stick izquierdo flotante (aparece donde se apoya el pulgar) → move_*;
/// - stick derecho flotante → aim_* y, al inclinarlo, "fire" (apuntar es disparar);
/// - botones multitáctiles: esquivar, pulso, usar (solo cuando hay algo con lo que interactuar) y pausa.
/// Solo se ven en modo táctil y mientras se juega (no en diálogos ni menús).
/// </summary>
public partial class TouchControls : CanvasLayer
{
	private const float FireThreshold = 0.35f;

	private Control _root;
	private VirtualJoystick _move;
	private VirtualJoystick _aim;
	private TouchScreenButton _dash;
	private TouchScreenButton _pulse;
	private TouchScreenButton _use;
	private TouchScreenButton _pause;
	private bool _firing;
	private bool _playing = true;

	public override void _Ready()
	{
		AddToGroup("touch_controls");
		Layer = 15;
		_root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		_root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);

		_move = MakeStick("move_left", "move_right", "move_up", "move_down");
		_aim = MakeStick("aim_left", "aim_right", "aim_up", "aim_down");
		_dash = MakeButton("dash", "ESQUIVAR", 64, new Color(0.35f, 0.85f, 1.0f));
		_pulse = MakeButton("pulse", "PULSO", 52, new Color(0.45f, 0.95f, 1.0f));
		_use = MakeButton("interact", "USAR", 52, new Color(0.5f, 1.0f, 0.6f));
		_pause = MakeButton("pause", "II", 34, new Color(0.9f, 0.9f, 0.95f));
		_use.Visible = false;

		GetViewport().SizeChanged += Layout;
		Layout();
		GameFlow.Instance.FlowChanged += OnFlow;
		InputDevice.Changed += OnDevice;
		Events.Bus.PromptChanged += OnPrompt;
		Events.Bus.PlayerAbilityChanged += OnPulse;
		Refresh();
	}

	public override void _ExitTree()
	{
		ReleaseFire();
		GameFlow.Instance.FlowChanged -= OnFlow;
		InputDevice.Changed -= OnDevice;
		Events.Bus.PromptChanged -= OnPrompt;
		Events.Bus.PlayerAbilityChanged -= OnPulse;
	}

	/// <summary>Táctil activo: forzado en opciones, o automático si el último toque fue en pantalla.</summary>
	public static bool Enabled => Settings.TouchMode switch
	{
		1 => true,
		2 => false,
		_ => InputDevice.IsTouch,
	};

	private VirtualJoystick MakeStick(string left, string right, string up, string down)
	{
		var stick = new VirtualJoystick
		{
			JoystickMode = VirtualJoystick.JoystickModeEnum.Dynamic,
			JoystickSize = 200.0f,
			TipSize = 84.0f,
			DeadzoneRatio = 0.15f,
			ClampzoneRatio = 1.0f,
			ActionLeft = left,
			ActionRight = right,
			ActionUp = up,
			ActionDown = down,
			VisibilityMode = VirtualJoystick.VisibilityModeEnum.Always,
			Modulate = new Color(1, 1, 1, 0.75f),
		};
		_root.AddChild(stick);
		return stick;
	}

	private TouchScreenButton MakeButton(string action, string text, float radius, Color color)
	{
		var button = new TouchScreenButton
		{
			Action = action,
			TextureNormal = Circle((int)(radius * 2), new Color(color, 0.22f), new Color(color, 0.85f)),
			TexturePressed = Circle((int)(radius * 2), new Color(color, 0.55f), Colors.White),
			Shape = new CircleShape2D { Radius = radius * 1.15f }, // Un poco más grande que el dibujo: dedos.
			ShapeCentered = true,
			PassbyPress = false,
			VisibilityMode = TouchScreenButton.VisibilityModeEnum.Always,
		};
		var label = new Label
		{
			Text = text,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Size = new Vector2(radius * 2, radius * 2),
		};
		label.AddThemeFontSizeOverride("font_size", radius > 40 ? 17 : 15);
		label.AddThemeConstantOverride("outline_size", 6);
		label.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
		button.AddChild(label);
		AddChild(button);
		return button;
	}

	/// <summary>Círculo relleno con borde, dibujado a mano para no depender de imágenes.</summary>
	private static ImageTexture Circle(int size, Color fill, Color ring)
	{
		var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
		float r = size / 2.0f;
		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				float d = new Vector2(x + 0.5f - r, y + 0.5f - r).Length();
				Color c = d > r ? Colors.Transparent : d > r - 4.0f ? ring : fill;
				// Borde suavizado.
				if (d > r - 1.0f && d <= r)
					c.A *= r - d;
				image.SetPixel(x, y, c);
			}
		}
		return ImageTexture.CreateFromImage(image);
	}

	/// <summary>Coloca todo según el tamaño de pantalla y la zona segura (muescas, esquinas redondeadas).</summary>
	private void Layout()
	{
		Vector2 size = GetViewport().GetVisibleRect().Size;
		Rect2 safe = SafeArea(size);
		float left = safe.Position.X, top = safe.Position.Y, right = safe.End.X, bottom = safe.End.Y;
		float w = right - left, h = bottom - top;
		// Los sticks ocupan la mitad inferior de cada lado: el pulgar aparece el stick donde toca.
		_move.Position = new Vector2(left, top + h * 0.38f);
		_move.Size = new Vector2(w * 0.42f, h * 0.62f);
		_aim.Position = new Vector2(left + w * 0.58f, top + h * 0.5f);
		_aim.Size = new Vector2(w * 0.42f, h * 0.5f);
		// Botones encima del stick derecho, al alcance del pulgar al levantarlo.
		_dash.Position = new Vector2(right - 92, top + h * 0.37f) - Vector2.One * 64;
		_pulse.Position = new Vector2(right - 232, top + h * 0.40f) - Vector2.One * 52;
		_use.Position = new Vector2(right - 92, top + h * 0.17f) - Vector2.One * 52;
		// Pausa arriba a la izquierda, debajo de las barras del HUD (lejos de los pulgares).
		_pause.Position = new Vector2(left + 50, top + 150) - Vector2.One * 34;
	}

	private Rect2 SafeArea(Vector2 viewport)
	{
		if (DisplayServer.GetName() == "headless")
			return new Rect2(Vector2.Zero, viewport);
		Rect2I safe = DisplayServer.GetDisplaySafeArea();
		Vector2I screen = DisplayServer.WindowGetSize();
		if (safe.Size.X <= 0 || screen.X <= 0)
			return new Rect2(Vector2.Zero, viewport);
		// De píxeles de pantalla a coordenadas del lienzo (estiramiento canvas_items).
		Vector2 scale = viewport / new Vector2(screen.X, screen.Y);
		var rect = new Rect2(new Vector2(safe.Position.X, safe.Position.Y) * scale, new Vector2(safe.Size.X, safe.Size.Y) * scale);
		return rect.Intersection(new Rect2(Vector2.Zero, viewport)).Grow(-8.0f);
	}

	public override void _Process(double delta)
	{
		if (!Visible)
			return;
		// Apuntar con el stick derecho es disparar.
		bool aiming = Input.GetVector("aim_left", "aim_right", "aim_up", "aim_down").Length() > FireThreshold;
		if (aiming && !_firing)
		{
			Input.ActionPress("fire");
			_firing = true;
		}
		else if (!aiming && _firing)
		{
			ReleaseFire();
		}
	}

	private void ReleaseFire()
	{
		if (!_firing)
			return;
		Input.ActionRelease("fire");
		_firing = false;
	}

	private void OnFlow(string state)
	{
		_playing = state == "PlayingState";
		Refresh();
	}

	private void OnDevice(InputKind kind) => Refresh();

	public void Refresh()
	{
		bool show = Enabled && _playing;
		Visible = show;
		if (!show)
			ReleaseFire();
	}

	private void OnPrompt(string text) => _use.Visible = text != "";

	private void OnPulse(float charge) => _pulse.Modulate = new Color(1, 1, 1, charge >= 1.0f ? 1.0f : 0.35f);
}
