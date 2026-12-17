using System.Text.Json;
using Godot;

/// <summary>
/// Lectura de los JSON del juego (diálogos, personajes, variables).
/// Se leen con FileAccess para que funcione también con res:// dentro de una exportación.
/// Las claves en snake_case del JSON se asocian a propiedades PascalCase de C#.
/// </summary>
public static class JsonData
{
	public static readonly JsonSerializerOptions Options = new()
	{
		PropertyNameCaseInsensitive = true,
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
	};

	public static T Load<T>(string path) where T : class
	{
		if (!FileAccess.FileExists(path))
		{
			GD.PushError($"No existe {path}");
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<T>(FileAccess.GetFileAsString(path), Options);
		}
		catch (JsonException e)
		{
			GD.PushError($"JSON no válido en {path}: {e.Message}");
			return null;
		}
	}

	/// <summary>Convierte un valor JSON en bool, double, string o null.</summary>
	public static object ToPlain(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.True => true,
		JsonValueKind.False => false,
		JsonValueKind.Number => value.GetDouble(),
		JsonValueKind.String => value.GetString(),
		_ => null,
	};
}
