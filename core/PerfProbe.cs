using Godot;

/// <summary>
/// Registro de rendimiento para probar en el móvil: cada 2 s escribe en el log (adb logcat, etiqueta
/// "godot") los FPS, el peor fotograma, el tiempo de GPU y de CPU de dibujo, triángulos y llamadas de
/// dibujo. Avisa aparte de cualquier fotograma de más de medio segundo (cargas, shaders).
/// Lo crea GameFlow en móvil, o en escritorio con el argumento "-- --perf".
/// </summary>
public partial class PerfProbe : Node
{
	private const double Interval = 2.0;

	/// <summary>Activo en móvil o con "-- --perf": entonces también se registran los pasos de carga.</summary>
	public static bool Enabled { get; } =
		OS.HasFeature("mobile") || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--perf") >= 0;

	/// <summary>Mide un paso (carga, síntesis de sonido, mallas) y lo escribe en el log si está activo.</summary>
	public static T Measure<T>(string label, System.Func<T> step)
	{
		if (!Enabled)
			return step();
		var sw = System.Diagnostics.Stopwatch.StartNew();
		T result = step();
		GD.Print($"PERF paso {label}: {sw.Elapsed.TotalMilliseconds:0} ms");
		return result;
	}

	public static void Measure(string label, System.Action step) =>
		Measure(label, () => { step(); return 0; });

	private double _elapsed;
	private int _frames;
	private double _worstFrame;
	private ulong _lastTicks;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
		foreach (string flag in new[] { "sin_retrato", "sin_particulas", "sin_niebla", "sin_sombras" })
			if (DebugFlags.Has(flag))
				GD.Print($"PERF interruptor activo: {flag}");
		_lastTicks = Time.GetTicksUsec();
	}

	public override void _Process(double delta)
	{
		// Tiempo real entre fotogramas (delta se limita y no mostraría un bloqueo de 20 s).
		ulong now = Time.GetTicksUsec();
		double frame = (now - _lastTicks) / 1e6;
		_lastTicks = now;
		if (frame > 0.5)
			GD.Print($"PERF fotograma lento: {frame * 1000:0} ms en {SceneName()}");
		_elapsed += frame;
		_frames++;
		_worstFrame = Mathf.Max(_worstFrame, frame);
		if (_elapsed < Interval)
			return;
		Rid vp = GetViewport().GetViewportRid();
		GD.Print($"PERF {SceneName()} fps={_frames / _elapsed:0.0} peor={_worstFrame * 1000:0}ms " +
			$"gpu={RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp):0.0}ms " +
			$"cpu_dibujo={RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp) + RenderingServer.GetFrameSetupTimeCpu():0.0}ms " +
			$"proceso={Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0}ms " +
			$"tris={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame) / 1000}k " +
			$"dibujos={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} " +
			$"vram={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / 1048576}MB " +
			$"escala3d={GetViewport().Scaling3DScale:0.00}");
		_elapsed = 0;
		_frames = 0;
		_worstFrame = 0;
	}

	private string SceneName() => GetTree().CurrentScene?.SceneFilePath.GetFile().GetBaseName() ?? "-";
}
