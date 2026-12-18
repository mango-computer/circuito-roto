using System;
using Godot;

/// <summary>Piezas de interfaz compartidas por los menús: paneles, botones y textos con el mismo estilo.</summary>
public static class UiKit
{
	public static readonly Color Accent = new(0.4f, 0.9f, 1.0f);
	public const string ControlsText =
		"Mover: WASD / flechas / stick izquierdo\n" +
		"Apuntar: ratón / stick derecho\n" +
		"Disparar: clic izquierdo / J / gatillo derecho (vigila el calor)\n" +
		"Esquivar: Espacio / Mayús / A (eres invulnerable un instante)\n" +
		"Pulso EMP: clic derecho / Q / gatillo izquierdo (aturde y destruye proyectiles)\n" +
		"Interactuar: E / Y      Pausa: Esc / P / Start\n" +
		"F3: ver el estado de la IA de cada robot\n" +
		"Móvil: stick izquierdo para moverse, stick derecho para apuntar y disparar,\n" +
		"botones ESQUIVAR, PULSO y USAR a la derecha; II para pausar\n\n" +
		"Los obuses y misiles se pueden derribar a tiros.\nLos círculos rojos en el suelo avisan de un impacto.";

	private static Theme _theme;

	public static Theme Theme => _theme ??= BuildTheme();

	private static Theme BuildTheme()
	{
		var t = new Theme();
		t.SetFontSize("font_size", "Button", 24);
		t.SetFontSize("font_size", "Label", 20);
		t.SetFontSize("font_size", "CheckButton", 20);
		var normal = Box(new Color(0.08f, 0.1f, 0.14f, 0.92f), new Color(0.25f, 0.4f, 0.5f));
		var hover = Box(new Color(0.12f, 0.2f, 0.27f, 0.95f), Accent);
		var pressed = Box(new Color(0.2f, 0.35f, 0.45f, 1.0f), Accent);
		t.SetStylebox("normal", "Button", normal);
		t.SetStylebox("hover", "Button", hover);
		t.SetStylebox("focus", "Button", hover);
		t.SetStylebox("pressed", "Button", pressed);
		t.SetColor("font_color", "Button", new Color(0.88f, 0.92f, 0.96f));
		t.SetColor("font_hover_color", "Button", Colors.White);
		t.SetColor("font_focus_color", "Button", Colors.White);
		t.SetStylebox("panel", "PanelContainer", Box(new Color(0.04f, 0.05f, 0.08f, 0.94f), new Color(0.3f, 0.5f, 0.6f), 16));
		return t;
	}

	public static StyleBoxFlat Box(Color bg, Color border, int margin = 10) => new()
	{
		BgColor = bg,
		BorderColor = border,
		BorderWidthBottom = 2, BorderWidthTop = 2, BorderWidthLeft = 2, BorderWidthRight = 2,
		CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6,
		ContentMarginLeft = margin * 1.6f, ContentMarginRight = margin * 1.6f, ContentMarginTop = margin, ContentMarginBottom = margin,
	};

	/// <summary>Panel centrado con una columna dentro.</summary>
	public static (PanelContainer Panel, VBoxContainer Column) CenteredPanel(Control parent, float width)
	{
		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		parent.AddChild(center);
		var panel = new PanelContainer { CustomMinimumSize = new Vector2(width, 0), Theme = Theme };
		center.AddChild(panel);
		var column = new VBoxContainer();
		column.AddThemeConstantOverride("separation", 10);
		panel.AddChild(column);
		return (panel, column);
	}

	public static Label Title(Container parent, string text, int size = 40, Color? color = null)
	{
		var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
		label.AddThemeFontSizeOverride("font_size", size);
		label.AddThemeColorOverride("font_color", color ?? Accent);
		parent.AddChild(label);
		return label;
	}

	public static Label Text(Container parent, string text, int size = 19)
	{
		var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center };
		label.AddThemeFontSizeOverride("font_size", size);
		label.AddThemeColorOverride("font_color", new Color(0.85f, 0.88f, 0.92f));
		parent.AddChild(label);
		return label;
	}

	public static Button Button(Container parent, string text, Action onPressed)
	{
		var b = new Button { Text = text, CustomMinimumSize = new Vector2(0, 44), FocusMode = Control.FocusModeEnum.All };
		b.Pressed += () =>
		{
			Events.Sound("ui_accept", Vector3.Zero);
			onPressed();
		};
		b.FocusEntered += () => Events.Sound("ui_move", Vector3.Zero);
		parent.AddChild(b);
		return b;
	}

	/// <summary>Deslizador de volumen con su etiqueta.</summary>
	public static HSlider Slider(Container parent, string text, float value, Action<float> onChanged)
	{
		var row = new HBoxContainer();
		parent.AddChild(row);
		var label = new Label { Text = text, CustomMinimumSize = new Vector2(170, 0) };
		row.AddChild(label);
		var slider = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = value, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.All };
		slider.ValueChanged += v => onChanged((float)v);
		row.AddChild(slider);
		return slider;
	}

	/// <summary>Pantalla completa oscura con un texto de espera que bloquea los clics y toques.</summary>
	public static Control LoadingScreen(string text = "Cargando la ciudad…")
	{
		var root = new ColorRect { Color = new Color(0.03f, 0.04f, 0.06f), MouseFilter = Control.MouseFilterEnum.Stop };
		root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
		label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		label.AddThemeFontSizeOverride("font_size", 34);
		label.AddThemeColorOverride("font_color", Accent);
		root.AddChild(label);
		return root;
	}

	public static void PopIn(Control panel)
	{
		panel.PivotOffset = panel.Size / 2.0f;
		panel.Scale = new Vector2(0.92f, 0.92f);
		panel.Modulate = new Color(1, 1, 1, 0);
		Tween t = panel.CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetParallel();
		t.TweenProperty(panel, "scale", Vector2.One, 0.2).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		t.TweenProperty(panel, "modulate:a", 1.0f, 0.15);
	}
}
