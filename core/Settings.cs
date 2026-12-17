using Godot;

/// <summary>Opciones del jugador (volumen y pantalla completa), guardadas en user://settings.cfg.</summary>
public static class Settings
{
	private const string Path = "user://settings.cfg";

	public static float MusicVolume { get; private set; } = 0.7f;
	public static float SfxVolume { get; private set; } = 0.8f;
	public static bool Fullscreen { get; private set; }

	public static void Load()
	{
		var cfg = new ConfigFile();
		if (cfg.Load(Path) == Error.Ok)
		{
			MusicVolume = (float)cfg.GetValue("audio", "music", MusicVolume);
			SfxVolume = (float)cfg.GetValue("audio", "sfx", SfxVolume);
			Fullscreen = (bool)cfg.GetValue("video", "fullscreen", Fullscreen);
		}
		Apply();
	}

	public static void SetMusic(float v) { MusicVolume = v; Apply(); Save(); }

	public static void SetSfx(float v) { SfxVolume = v; Apply(); Save(); }

	public static void SetFullscreen(bool v) { Fullscreen = v; Apply(); Save(); }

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
		cfg.Save(Path);
	}
}
