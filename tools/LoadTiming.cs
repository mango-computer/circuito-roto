using System.Diagnostics;
using Godot;

/// <summary>
/// Cuánto tarda cada paso de cargar la ciudad (para encontrar lo que bloquea al empezar partida en móvil).
/// ~/godot/godot.sh --headless --path . --script res://tools/LoadTiming.cs
/// </summary>
public partial class LoadTiming : SceneTree
{
	public override void _Initialize()
	{
		SaveGame.Path = "user://playtest_autosave.json";
		Time("sonidos (SfxSynth.BuildLibrary)", () => SfxSynth.BuildLibrary());
		Time("música tranquila", () => SfxSynth.Music(false));
		Time("música de combate", () => SfxSynth.Music(true));
		foreach (string id in RobotLibrary.Defs.Keys)
			Time($"robot {id}", () => RobotLibrary.Get(id));
		PackedScene scene = null;
		Time("cargar city.tscn", () => scene = GD.Load<PackedScene>(GameFlow.LevelScene));
		Node level = null;
		Time("instanciar", () => level = scene.Instantiate());
		GameState.Instance?.NewGame();
		Time("añadir al árbol (_Ready)", () => Root.AddChild(level));
		Quit();
	}

	private static void Time(string label, System.Action action)
	{
		var sw = Stopwatch.StartNew();
		action();
		GD.Print($"TIEMPO {sw.Elapsed.TotalMilliseconds,8:0} ms  {label}");
	}
}
