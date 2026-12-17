using Godot;

/// <summary>Opciones del jugador (volumen y pantalla completa), guardadas en user://settings.cfg.</summary>
public static class Settings
{
	private const string Path = "user://settings.cfg";

	public static float MusicVolume { get; private set; } = 0.7f;
	public static float SfxVolume { get; private set; } = 0.8f;
	public static bool Fullscreen { get; private set; }
	/// <summary>Modo rendimiento: sin SSAO ni antialiasing y sombras más cortas.</summary>
	public static bool Performance { get; private set; }

	public static void Load()
	{
		var cfg = new ConfigFile();
		if (cfg.Load(Path) == Error.Ok)
		{
			MusicVolume = (float)cfg.GetValue("audio", "music", MusicVolume);
			SfxVolume = (float)cfg.GetValue("audio", "sfx", SfxVolume);
			Fullscreen = (bool)cfg.GetValue("video", "fullscreen", Fullscreen);
			Performance = (bool)cfg.GetValue("video", "performance", Performance);
		}
		Apply();
	}

	public static void SetMusic(float v) { MusicVolume = v; Apply(); Save(); }

	public static void SetSfx(float v) { SfxVolume = v; Apply(); Save(); }

	public static void SetFullscreen(bool v) { Fullscreen = v; Apply(); Save(); }

	public static void SetPerformance(bool v)
	{
		Performance = v;
		Save();
		if (Engine.GetMainLoop() is SceneTree tree && tree.CurrentScene != null)
			ApplyQuality(tree.CurrentScene);
	}

	/// <summary>Aplica la calidad a una escena (la llama el nivel al cargar y el menú al cambiarla).</summary>
	public static void ApplyQuality(Node scene)
	{
		scene.GetViewport().Msaa3D = Performance ? Viewport.Msaa.Disabled : Viewport.Msaa.Msaa2X;
		if (scene.GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment is Environment env)
			env.SsaoEnabled = !Performance;
		if (scene.GetNodeOrNull<DirectionalLight3D>("Sun") is DirectionalLight3D sun)
			sun.DirectionalShadowMaxDistance = Performance ? 100.0f : 140.0f;
	}

	private static void Apply()
	{
		AudioDirector.EnsureBuses();
		AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex("Music"), Mathf.LinearToDb(Mathf.Max(MusicVolume, 0.0001f)));
		AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex("SFX"), Mathf.LinearToDb(Mathf.Max(SfxVolume, 0.0001f)));
		if (DisplayServer.GetName() != "headless")
			DisplayServer.WindowSetMode(Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
	}

	private static void Save()
	{
		var cfg = new ConfigFile();
		cfg.SetValue("audio", "music", MusicVolume);
		cfg.SetValue("audio", "sfx", SfxVolume);
		cfg.SetValue("video", "fullscreen", Fullscreen);
		cfg.SetValue("video", "performance", Performance);
		cfg.Save(Path);
	}
}
