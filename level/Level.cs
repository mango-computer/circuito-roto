using Godot;

/// <summary>
/// Raíz de un nivel: fundido de entrada, precalentado de efectos y mensaje inicial.
/// Los sistemas (cámara, efectos, audio, HUD) son nodos de la escena y se comunican por el bus.
/// </summary>
public partial class Level : Node3D
{
	[Export] public string IntroMessage { get; set; } = "";
	[Export] public string IntroObjective { get; set; } = "";

	public override void _Ready()
	{
		BakeNavigationIfEmpty();
		Settings.ApplyQuality(this);
		if (DebugFlags.Has("sin_niebla") && GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment is Environment env)
			env.FogEnabled = false;
		if (DebugFlags.Has("sin_sombras") && GetNodeOrNull<DirectionalLight3D>("Sun") is DirectionalLight3D sun)
			sun.ShadowEnabled = false;
		var player = GetTree().GetFirstNodeInGroup("player") as Node3D;
		Vector3 at = player?.GlobalPosition ?? Vector3.Zero;
		PerfProbe.Measure("precalentar efectos", () => GetNodeOrNull<FxDirector>("FxDirector")?.WarmUp(at));
		GetNodeOrNull<CameraRig>("CameraRig")?.Snap();
		FadeIn();
		if (IntroObjective != "")
			Events.Objective(IntroObjective);
		if (IntroMessage != "")
			GetTree().CreateTimer(1.0).Timeout += () => Events.Message(IntroMessage, 4.0f);
	}

	/// <summary>La ciudad trae la malla de navegación horneada; una escena de pruebas puede traerla
	/// vacía y se hornea aquí, a partir de los colisionadores del grupo "nav_source".</summary>
	private void BakeNavigationIfEmpty()
	{
		var region = GetNodeOrNull<NavigationRegion3D>("Navigation");
		if (region == null)
			return;
		region.NavigationMesh ??= new NavigationMesh();
		if (region.NavigationMesh.GetPolygonCount() > 0)
			return;
		ulong start = Time.GetTicksMsec();
		region.BakeNavigationMesh(false);
		GD.Print($"Navegación horneada en {Time.GetTicksMsec() - start} ms ({region.NavigationMesh.GetPolygonCount()} polígonos)");
	}

	/// <summary>Pantalla negra que se desvanece: tapa el primer fotograma y el precalentado.</summary>
	private void FadeIn()
	{
		var layer = new CanvasLayer { Layer = 50 };
		var rect = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
		rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(rect);
		AddChild(layer);
		Tween tween = rect.CreateTween();
		tween.TweenInterval(0.5);
		tween.TweenProperty(rect, "color:a", 0.0f, 0.7);
		tween.TweenCallback(Callable.From(layer.QueueFree));
	}
}
