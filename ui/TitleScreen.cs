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
		BuildScene();
		BuildUi();
		Input.MouseMode = Input.MouseModeEnum.Visible;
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
		AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-25, -120, 0), LightColor = new Color(1.0f, 0.8f, 0.6f), LightEnergy = 1.6f, ShadowEnabled = true });
		var ground = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(300, 300) }, Position = Vector3.Down * 0.02f };
		ground.MaterialOverride = new StandardMaterial3D { AlbedoTexture = GD.Load<Texture2D>("res://assets/city/T_Concrete_Asphalt_BaseColor.png"), AlbedoColor = new Color(0.55f, 0.55f, 0.58f), Uv1Scale = new Vector3(40, 40, 40) };
		AddChild(ground);
		Place("Street_4WayIntersection", new Vector3(0, 0.15f, 0), 0);
		for (int i = 0; i < 3; i++)
		{
			Place("Street_4Lane", new Vector3(15.33f + i * 6, 0.15f, 0), 0);
			Place("Street_4Lane", new Vector3(0, 0.15f, 15.33f + i * 6), 90);
		}
		Place("Building_Large_2", new Vector3(-20, 0.15f, -10), 90);
		Place("Building_Medium_2_001", new Vector3(18, 0.15f, -14), 180);
		Place("Building_Small_1", new Vector3(-16, 0.15f, 20), 90);
		AddChild(new StreetLight { Position = new Vector3(11.3f, 0.15f, 11.3f), RotationDegrees = new Vector3(0, 45, 0) });

		var hero = new RobotRig { RobotId = "trooper", Position = new Vector3(2, 0, 4) };
		AddChild(hero);
		hero.SnapTo(Mathf.DegToRad(45), Mathf.DegToRad(30));
		var chispa = new RobotRig { RobotId = "chispa", Position = new Vector3(-2.5f, 0, 6) };
		AddChild(chispa);
		chispa.SnapTo(Mathf.DegToRad(70), Mathf.DegToRad(70));
		string[] enemies = { "recon", "spider", "fighter" };
		_walkers = new RobotRig[enemies.Length];
		for (int i = 0; i < enemies.Length; i++)
		{
			var rig = new RobotRig { RobotId = enemies[i], Position = new Vector3(-30 + i * 9, 0, -3 + i * 2.5f) };
			AddChild(rig);
			rig.Stride = 0.6f;
			rig.SnapTo(Mathf.DegToRad(-90), Mathf.DegToRad(-90));
			_walkers[i] = rig;
		}
		var tank = new RobotRig { RobotId = "golem", Position = new Vector3(-6, 0, -26) };
		AddChild(tank);
		tank.SnapTo(Mathf.DegToRad(20), Mathf.DegToRad(20));

		_cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 34, Current = true, Far = 300 };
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
		float yaw = Mathf.DegToRad(45 + Mathf.Sin(_time * 0.15f) * 8);
		var focus = new Vector3(-6, 2, 0);
		var offset = new Vector3(Mathf.Sin(yaw), 0.82f, Mathf.Cos(yaw)) * 80;
		_cam.Position = focus + offset;
		_cam.LookAt(focus);
		_cam.HOffset = 9.0f;
	}

	public override void _Process(double delta)
	{
		_time += (float)delta;
		PlaceCamera();
		foreach (RobotRig r in _walkers)
		{
			r.Position += Vector3.Right * (float)delta * 3.0f;
			if (r.Position.X > 24)
				r.Position = new Vector3(-34, 0, r.Position.Z);
		}
	}

	private void BuildUi()
	{
		var layer = new CanvasLayer();
		AddChild(layer);
		_ui = new Control { Theme = UiKit.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
		_ui.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(_ui);
		var left = new VBoxContainer { Position = new Vector2(70, 90), CustomMinimumSize = new Vector2(440, 0) };
		left.AddThemeConstantOverride("separation", 12);
		_ui.AddChild(left);
		var title = new Label { Text = "CIRCUITO\nROTO" };
		title.AddThemeFontSizeOverride("font_size", 84);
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
		left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 30) });
		_menu = new VBoxContainer();
		_menu.AddThemeConstantOverride("separation", 10);
		left.AddChild(_menu);
		ShowMain();
		var credit = new Label { Text = "Godot 4.8 · C# · Ciudad: Quaternius (CC0) · Explosiones: BinbunVFX (CC0)" };
		credit.AddThemeFontSizeOverride("font_size", 14);
		credit.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
		credit.OffsetLeft = 24;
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
		var full = new CheckButton { Text = "Pantalla completa", ButtonPressed = Settings.Fullscreen };
		full.Toggled += Settings.SetFullscreen;
		c.AddChild(full);
		UiKit.Button(_menu, "Volver", ShowMain).CallDeferred(Control.MethodName.GrabFocus);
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
