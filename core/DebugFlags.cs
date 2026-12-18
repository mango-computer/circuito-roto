using Godot;

/// <summary>
/// Interruptores para aislar un problema en un dispositivo sin recompilar. Solo en builds de depuración;
/// se activan creando user://debug_&lt;nombre&gt; (en Android:
/// adb shell run-as com.josemorales.circuitoroto touch files/debug_&lt;nombre&gt;).
/// Nombres: sin_retrato, sin_particulas, sin_niebla, sin_sombras.
/// </summary>
public static class DebugFlags
{
	public static bool Has(string name) => OS.IsDebugBuild() && FileAccess.FileExists($"user://debug_{name}");
}
