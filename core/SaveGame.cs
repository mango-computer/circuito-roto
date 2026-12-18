using System.Collections.Generic;
using System.Text.Json;
using Godot;

/// <summary>Lo que se guarda: datos simples (números, ids, variables), nunca nodos.</summary>
public sealed class SaveData
{
	public int Version { get; set; } = SaveGame.CurrentVersion;
	public int Scrap { get; set; }
	public int Kills { get; set; }
	public double PlayTime { get; set; }
	public Dictionary<string, int> Upgrades { get; set; } = new();
	public List<string> Relays { get; set; } = new();
	public Dictionary<string, JsonElement> Story { get; set; } = new();
	public float[] Checkpoint { get; set; } = { 0, 0, 0 };
}

/// <summary>
/// Autoguardado en user://autosave.json (skill save-systems): versión en el archivo, escritura
/// atómica (temporal + renombrado, con la copia anterior en .bak) y carga que cae al .bak si el
/// principal está dañado. Se guarda en puntos seguros: estaciones de carga y repetidores.
/// </summary>
public static class SaveGame
{
	public const int CurrentVersion = 1;
	public const string DefaultPath = "user://autosave.json";

	/// <summary>Archivo del autoguardado. Las herramientas (bot de pruebas) usan otro para no pisar el del jugador.</summary>
	public static string Path { get; set; } = DefaultPath;

	public static bool Exists() => FileAccess.FileExists(Path) || FileAccess.FileExists(Path + ".bak");

	public static SaveData Capture(GameState gs)
	{
		var data = new SaveData
		{
			Scrap = gs.Scrap,
			Kills = gs.Kills,
			PlayTime = gs.PlayTime,
			Checkpoint = new[] { gs.CheckpointPosition.X, gs.CheckpointPosition.Y, gs.CheckpointPosition.Z },
		};
		foreach (string id in GameState.UpgradeIds)
			data.Upgrades[id] = gs.UpgradeLevel(id);
		foreach (string id in GameState.RelayIds)
			if (gs.IsRelayOnline(id))
				data.Relays.Add(id);
		foreach ((string key, object value) in gs.Story)
			data.Story[key] = JsonSerializer.SerializeToElement(value);
		return data;
	}

	public static Error Save(GameState gs) => Write(Path, Capture(gs));

	public static Error Write(string path, SaveData data)
	{
		string tmp = path + ".tmp";
		using (FileAccess f = FileAccess.Open(tmp, FileAccess.ModeFlags.Write))
		{
			if (f == null)
				return FileAccess.GetOpenError();
			if (!f.StoreString(JsonSerializer.Serialize(data, JsonData.Options)))
				return Error.FileCantWrite;
		}
		string abs = ProjectSettings.GlobalizePath(path);
		if (FileAccess.FileExists(path))
			DirAccess.RenameAbsolute(abs, abs + ".bak");
		return DirAccess.RenameAbsolute(ProjectSettings.GlobalizePath(tmp), abs);
	}

	/// <summary>Lee el guardado (o su copia .bak). Null si no hay nada válido o es de una versión más nueva.</summary>
	public static SaveData Load(string path = null)
	{
		path ??= Path;
		foreach (string p in new[] { path, path + ".bak" })
		{
			if (!FileAccess.FileExists(p))
				continue;
			try
			{
				var data = JsonSerializer.Deserialize<SaveData>(FileAccess.GetFileAsString(p), JsonData.Options);
				if (data == null || data.Version < 1)
					continue;
				if (data.Version > CurrentVersion)
				{
					GD.PushWarning($"El guardado {p} es de una versión más nueva ({data.Version}); no se carga.");
					return null;
				}
				return data; // Versión 1: aún no hay migraciones.
			}
			catch (JsonException e)
			{
				GD.PushWarning($"Guardado dañado en {p}: {e.Message}");
			}
		}
		return null;
	}

	public static void Delete()
	{
		foreach (string p in new[] { Path, Path + ".bak", Path + ".tmp" })
			if (FileAccess.FileExists(p))
				DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(p));
	}
}
