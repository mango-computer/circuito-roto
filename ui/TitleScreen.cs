using Godot;

/// <summary>
/// Pantalla de título: una esquina de la ciudad al atardecer con T-7 y Chispa, robots rebeldes
/// patrullando al fondo y la cámara ortogonal moviéndose despacio. Encima, el menú principal.
/// </summary>
public partial class TitleScreen : Node3D
{
	private Camera3D _cam;
	private Control _ui;
	private VBoxContainer _menu;
	private float _time;
	private RobotRig[] _walkers;

	public override void _Ready()
	{
		Input.MouseMode = Input.MouseModeEnum.Visible;
		if (OS.HasFeature("mobile"))
			BuildBehindNotice();
		else
			Build();
	}

	private void Build()
	{
		BuildScene();
		BuildUi();
		Settings.ApplyQuality(this);
	}

	/// <summary>
	/// En móvil, el primer arranque compila los shaders en el driver (~20 s en una GPU PowerVR) y la
	/// pantalla se queda quieta: se avisa antes de montar la escena. Después la caché de pipelines lo
	/// deja en un instante y el aviso apenas se ve.
	/// </summary>
	private async void BuildBehindNotice()
	{
		var layer = new CanvasLayer { Layer = 100 };
		layer.AddChild(UiKit.LoadingScreen("Preparando gráficos…\n(la primera vez tarda un poco)"));
		AddChild(layer);
		for (int i = 0; i < 2; i++)
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		Build();
		for (int i = 0; i < 4; i++)
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		layer.QueueFree();
	}

	private void BuildScene()
	{
		var env = new Environment
		{
			BackgroundMode = Environment.BGMode.Sky,
			Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial { SkyTopColor = new Color(0.2f, 0.25f, 0.45f), SkyHorizonColor = new Color(0.98f, 0.55f, 0.35f), GroundHorizonColor = new Color(0.55f, 0.4f, 0.35f) } },
			AmbientLightSource = Environment.AmbientSource.Sky,
			TonemapMode = Environment.ToneMapper.Agx,
			TonemapExposure = 1.1f,
			GlowEnabled = true,
			GlowBloom = 0.2f,
		};
		AddChild(new WorldEnvironment { Environment = env });
		// Luz desde el lado de la cámara para que se vean las caras de los robots.
		AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-38, 25, 0), LightColor = new Color(1.0f, 0.82f, 0.62f), LightEnergy = 1.7f, ShadowEnabled = true });
		var ground = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(300, 300) }, Position = Vector3.Down * 0.02f };
		ground.MaterialOverride = new StandardMaterial3D { AlbedoTexture = GD.Load<Texture2D>("res://assets/city/T_Concrete_Asphalt_BaseColor.png"), AlbedoColor = new Color(0.55f, 0.55f, 0.58f), Uv1Scale = new Vector3(40, 40, 40) };
		AddChild(ground);
		// Cruce en primer plano; calles y edificios hacia el fondo (lejos de la cámara, -X y -Z).
		Place("Street_4WayIntersection", new Vector3(0, 0.15f, 0), 0);
		for (int i = 0; i < 4; i++)
		{
			Place("Street_4Lane", new Vector3(-15.33f - i * 6, 0.15f, 0), 0);
			Place("Street_4Lane", new Vector3(0, 0.15f, -15.33f - i * 6), 90);
		}
		Place("Building_Large_2", new Vector3(-30, 0.15f, -14), 90);
		Place("Building_Medium_2_001", new Vector3(-14, 0.15f, -30), 0);
		Place("Building_Small_1", new Vector3(-36, 0.15f, 14), 90);
		AddChild(new StreetLight { Position = new Vector3(11.3f, 0.15f, -11.3f), RotationDegrees = new Vector3(0, 135, 0) });
		AddChild(new StreetLight { Position = new Vector3(-11.3f, 0.15f, 11.3f), RotationDegrees = new Vector3(0, -45, 0) });

		float facingCamera = Mathf.DegToRad(-135); // Mirar hacia +X+Z, donde está la cámara.
		var hero = new RobotRig { RobotId = "trooper", Position = new Vector3(5, 0, 5) };
		AddChild(hero);
		hero.SnapTo(facingCamera, facingCamera + 0.25f);
		var chispa = new RobotRig { RobotId = "chispa", Position = new Vector3(1.5f, 0, 9) };
		AddChild(chispa);
		chispa.SnapTo(facingCamera + 0.4f, facingCamera + 0.6f);
		string[] enemies = { "recon", "spider", "fighter" };
		_walkers = new RobotRig[enemies.Length];
		for (int i = 0; i < enemies.Length; i++)
		{
			var rig = new RobotRig { RobotId = enemies[i], Position = new Vector3(-40 + i * 12, 0, -4 + i * 1.5f) };
			AddChild(rig);
			rig.Stride = 0.6f;
			rig.SnapTo(Mathf.DegToRad(-90), Mathf.DegToRad(-90));
			_walkers[i] = rig;
		}
		var golem = new RobotRig { RobotId = "golem", Position = new Vector3(-16, 0, -16) };
		AddChild(golem);
		golem.SnapTo(facingCamera, facingCamera);

		_cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 28, Current = true, Far = 300 };
		AddChild(_cam);
		PlaceCamera();
	}

	private void Place(string piece, Vector3 pos, float yaw)
	{
		var node = GD.Load<PackedScene>($"res://assets/city/{piece}.gltf").Instantiate<Node3D>();
		node.Position = pos;
		node.RotationDegrees = new Vector3(0, yaw, 0);
		AddChild(node);
	}

	private void PlaceCamera()
	{
		float yaw = Mathf.DegToRad(45 + Mathf.Sin(_time * 0.15f) * 6);
		var focus = new Vector3(-6, 3, -6);
		var offset = new Vector3(Mathf.Sin(yaw), 0.82f, Mathf.Cos(yaw)) * 80;
		_cam.Position = focus + offset;
		_cam.LookAt(focus);
		_cam.HOffset = -9.0f; // La escena a la derecha; el título a la izquierda.
	}

	public override void _Process(double delta)
	{
		if (_cam == null)
			return; // En móvil la escena se monta unos fotogramas después.
		_time += (float)delta;
		PlaceCamera();
		foreach (RobotRig r in _walkers)
		{
			r.Position += Vector3.Right * (float)delta * 3.0f;
			if (r.Position.X > 26)
				r.Position = new Vector3(-44, 0, r.Position.Z);
		}
	}

	private void BuildUi()
	{
		var layer = new CanvasLayer();
		AddChild(layer);
		_ui = new Control { Theme = UiKit.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
		_ui.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(_ui);
		var left = new VBoxContainer { Position = new Vector2(70, 46), CustomMinimumSize = new Vector2(440, 0) };
		left.AddThemeConstantOverride("separation", 12);
		_ui.AddChild(left);
		var title = new Label { Text = "CIRCUITO\nROTO" };
		title.AddThemeFontSizeOverride("font_size", 76);
		title.AddThemeColorOverride("font_color", new Color(0.45f, 0.92f, 1.0f));
		title.AddThemeConstantOverride("outline_size", 18);
		title.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.05f, 0.1f));
		title.AddThemeConstantOverride("line_spacing", -18);
		left.AddChild(title);
		var subtitle = new Label { Text = "Una demo de acción con vista ortogonal" };
		subtitle.AddThemeFontSizeOverride("font_size", 22);
		subtitle.AddThemeConstantOverride("outline_size", 8);
		subtitle.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
		left.AddChild(subtitle);
		left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });
		_menu = new VBoxContainer();
		_menu.AddThemeConstantOverride("separation", 8);
		left.AddChild(_menu);
		ShowMain();
		var credit = new Label { Text = "Godot 4.8 · C# · Ciudad: Quaternius (CC0) · Explosiones: BinbunVFX (CC0)" };
		credit.AddThemeFontSizeOverride("font_size", 14);
		credit.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
		credit.GrowHorizontal = Control.GrowDirection.Begin;
		credit.OffsetRight = -24;
		credit.OffsetTop = -36;
		_ui.AddChild(credit);
	}

	private void ClearMenu()
	{
		foreach (Node n in _menu.GetChildren())
			n.QueueFree();
	}

	private void ShowMain()
	{
		ClearMenu();
		if (SaveGame.Exists())
			UiKit.Button(_menu, "Continuar", () => GameFlow.Instance.ContinueGame()).CallDeferred(Control.MethodName.GrabFocus);
		Button play = UiKit.Button(_menu, "Nueva partida", () => GameFlow.Instance.StartNewGame());
		UiKit.Button(_menu, "Opciones", ShowOptions);
		UiKit.Button(_menu, "Controles", ShowControls);
		UiKit.Button(_menu, "About Us", ShowAbout);
		UiKit.Button(_menu, "Salir", () => GetTree().Quit());
		if (!SaveGame.Exists())
			play.CallDeferred(Control.MethodName.GrabFocus);
	}

	private void ShowOptions()
	{
		ClearMenu();
		var panel = new PanelContainer();
		_menu.AddChild(panel);
		var c = new VBoxContainer();
		panel.AddChild(c);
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
		UiKit.Button(_menu, "Volver", ShowMain).CallDeferred(Control.MethodName.GrabFocus);
	}

	private void ShowAbout()
	{
		ClearMenu();
		var panel = new PanelContainer { CustomMinimumSize = new Vector2(620, 0) };
		_menu.AddChild(panel);
		var c = new VBoxContainer();
		c.AddThemeConstantOverride("separation", 8);
		panel.AddChild(c);
		UiKit.Title(c, "ABOUT US", 30);
		UiKit.Text(c, "Demo creada por Jose Andres Morales", 24).AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.4f));
		UiKit.Text(c, "Circuito Roto · Godot 4.8 con C# (.NET 10)", 18);
		UiKit.Text(c,
			"Ciudad: Downtown City MegaKit de Quaternius (CC0)\n" +
			"Explosiones: Explosion FX de BinbunVFX (CC0)\n" +
			"Robots: modelos de vóxeles de MagicaVoxel\n" +
			"Efectos de sonido y música: sintetizados por código", 16);
		UiKit.Button(c, "Volver", ShowMain).CallDeferred(Control.MethodName.GrabFocus);
	}

	private void ShowControls()
	{
		ClearMenu();
		var panel = new PanelContainer { CustomMinimumSize = new Vector2(620, 0) };
		_menu.AddChild(panel);
		var label = new Label { Text = UiKit.ControlsText, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		label.AddThemeFontSizeOverride("font_size", 17);
		panel.AddChild(label);
		UiKit.Button(_menu, "Volver", ShowMain).CallDeferred(Control.MethodName.GrabFocus);
	}
}
