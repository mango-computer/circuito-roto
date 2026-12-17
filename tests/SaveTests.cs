using System.Threading.Tasks;
using Godot;

/// <summary>Guardado: ida y vuelta, caída al .bak con el principal dañado, versión nueva rechazada y continuar.</summary>
public class SaveTests
{
	private const string TestPath = "user://test_save.json";

	private static void Clean()
	{
		foreach (string p in new[] { TestPath, TestPath + ".bak", TestPath + ".tmp" })
			if (FileAccess.FileExists(p))
				DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(p));
	}

	[GodotTest]
	public static void RoundTripAndBackupFallback(TestContext t)
	{
		Clean();
		GameState gs = GameState.Instance;
		gs.NewGame();
		gs.AddScrap(42);
		gs.Story["knows_core"] = true;
		gs.Story["chispa_trust"] = 3.0;
		gs.SetRelayOnline("mercado");
		gs.SetCheckpoint(new Vector3(10, 0, -5));
		SaveData first = SaveGame.Capture(gs);
		t.Equal(Error.Ok, SaveGame.Write(TestPath, first), "primer guardado");
		gs.AddScrap(8);
		t.Equal(Error.Ok, SaveGame.Write(TestPath, SaveGame.Capture(gs)), "segundo guardado (el primero pasa a .bak)");
		SaveData loaded = SaveGame.Load(TestPath);
		t.Check(loaded != null, "se lee");
		t.Equal(50, loaded.Scrap, "chatarra");
		t.Check(loaded.Relays.Contains("mercado"), "repetidor");
		gs.Restore(loaded);
		t.Equal(50, gs.Scrap, "restaurada la chatarra");
		t.Check(gs.IsRelayOnline("mercado"), "restaurado el repetidor");
		t.Equal(true, gs.Story["knows_core"], "variable booleana");
		t.Equal(3.0, gs.Story["chispa_trust"], "variable numérica");
		t.Check(gs.ResumeAtCheckpoint && gs.CheckpointPosition.IsEqualApprox(new Vector3(10, 0, -5)), "punto de control");
		using (FileAccess f = FileAccess.Open(TestPath, FileAccess.ModeFlags.Write))
			f.StoreString("{\"version\": 1, \"scr");
		SaveData fallback = SaveGame.Load(TestPath);
		t.Check(fallback != null && fallback.Scrap == 42, "con el principal dañado carga el .bak");
		Clean();
	}

	[GodotTest]
	public static void NewerVersionIsRefused(TestContext t)
	{
		Clean();
		var data = new SaveData { Version = SaveGame.CurrentVersion + 1, Scrap = 5 };
		SaveGame.Write(TestPath, data);
		t.Check(SaveGame.Load(TestPath) == null, "un guardado de una versión más nueva no se carga");
		Clean();
	}

	[GodotTest]
	public static void BrokenBarricadeStaysBroken(TestContext t)
	{
		GameState.Instance.NewGame();
		GameState.Instance.Story["broken_tutorial"] = true;
		var b = new Barricade { Destructible = true, Channel = "tutorial" };
		t.Scratch.AddChild(b);
		t.Check(b.IsQueuedForDeletion(), "al continuar, la barricada ya rota no reaparece");
	}
}
