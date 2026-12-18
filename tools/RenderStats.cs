using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Mide cuánto dibuja cada escena (objetos, triángulos y llamadas de dibujo, en la pasada visible y en
/// la de sombras) para comparar ajustes de calidad pensando en móviles. Necesita ventana:
/// ~/godot/godot.sh --path . --rendering-method mobile --script res://tools/RenderStats.cs [-- --rendimiento]
/// Con "--rendimiento" mide con el modo rendimiento (el de serie en móvil) y guarda capturas en shots/.
/// </summary>
public partial class RenderStats : SceneTree
{
	public override void _Initialize()
	{
		SaveGame.Path = "user://playtest_autosave.json";
		_ = Run();
	}

	private async Task Run()
	{
		await Frames(2);
		Root.Size = new Vector2I(1600, 720); // Proporción de un móvil (20:9).
		bool performance = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--rendimiento") >= 0;
		bool wasPerformance = Settings.Performance;
		Settings.SetPerformance(performance);
		ChangeSceneToFile(GameFlow.TitleScene);
		await Frames(90);
		Report(performance ? "título, modo rendimiento" : "título");
		Shot("stats_titulo");

		GameState.Instance.NewGame();
		RenderingServer.ViewportSetMeasureRenderTime(Root.GetViewportRid(), true);
		ChangeSceneToFile(GameFlow.LevelScene);
		// Primeros fotogramas del nivel: tiempo de CPU del fotograma y de GPU del visor (en ms).
		var line = new System.Text.StringBuilder("primeros fotogramas del nivel (CPU total / GPU ms):");
		ulong last = Time.GetTicksUsec();
		for (int i = 0; i < 12; i++)
		{
			await Frames(1);
			ulong now = Time.GetTicksUsec();
			line.Append($" {(now - last) / 1000.0:0}/{RenderingServer.ViewportGetMeasuredRenderTimeGpu(Root.GetViewportRid()):0.0}");
			last = now;
		}
		GD.Print(line.ToString());
		await Frames(78);
		DialogueManager.Instance.Finish();
		await Frames(30);
		Report(performance ? "nivel, inicio, modo rendimiento" : "nivel, inicio");
		Shot("stats_nivel");
		Breakdown();
		if (performance)
		{
			Settings.SetPerformance(wasPerformance);
			Quit();
			return;
		}

		var sun = CurrentScene.GetNode<DirectionalLight3D>("Sun");
		sun.ShadowEnabled = false;
		await Frames(10);
		Report("nivel sin sombras del sol");
		sun.ShadowEnabled = true;
		sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal;
		await Frames(10);
		Report("nivel, sombra ortogonal (1 corte)");
		sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
		await Frames(10);
		Report("nivel, sombra en 2 cortes");
		foreach (float d in new[] { 100.0f, 80.0f })
		{
			sun.DirectionalShadowMaxDistance = d;
			await Frames(10);
			Report($"nivel, 2 cortes, distancia {d}");
		}
		foreach (float lod in new[] { 4.0f, 8.0f, 16.0f })
		{
			Root.MeshLodThreshold = lod;
			await Frames(10);
			Report($"nivel, 2 cortes 80 m, LOD {lod}");
		}
		var robots = CurrentScene.FindChildren("*", "", true, false).OfType<RobotRig>().Cast<Node3D>().ToList();
		robots.ForEach(r => r.Visible = false);
		await Frames(10);
		Report($"nivel sin robots ({robots.Count})");
		robots.ForEach(r => r.Visible = true);
		var kit = CurrentScene.FindChildren("*", "Node3D", true, false).Cast<Node3D>()
			.Where(n => n.SceneFilePath.StartsWith("res://assets/city/")).ToList();
		kit.ForEach(n => n.Visible = false);
		await Frames(10);
		Report($"nivel sin piezas del kit ({kit.Count})");
		Quit();
	}

	private void Shot(string name) =>
		Root.GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath($"res://shots/{name}.png"));

	private async Task Frames(int n)
	{
		for (int i = 0; i < n; i++)
			await ToSignal(this, SceneTree.SignalName.ProcessFrame);
	}

	private void Report(string label)
	{
		Rid vp = Root.GetViewportRid();
		long Info(RenderingServer.ViewportRenderInfoType type, RenderingServer.ViewportRenderInfo info) =>
			RenderingServer.ViewportGetRenderInfo(vp, type, info);
		var vis = RenderingServer.ViewportRenderInfoType.Visible;
		var sh = RenderingServer.ViewportRenderInfoType.Shadow;
		GD.Print($"[{label}] visible: {Info(vis, RenderingServer.ViewportRenderInfo.ObjectsInFrame)} objetos, " +
			$"{Info(vis, RenderingServer.ViewportRenderInfo.PrimitivesInFrame) / 1000}k triángulos, {Info(vis, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} dibujos | " +
			$"sombras: {Info(sh, RenderingServer.ViewportRenderInfo.ObjectsInFrame)} objetos, " +
			$"{Info(sh, RenderingServer.ViewportRenderInfo.PrimitivesInFrame) / 1000}k triángulos, {Info(sh, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} dibujos | " +
			$"FPS {Engine.GetFramesPerSecond()}");
	}

	/// <summary>Triángulos por tipo de pieza en toda la escena (sin LOD ni recorte): qué pesa más.</summary>
	private void Breakdown()
	{
		var tris = new Dictionary<string, long>();
		var counts = new Dictionary<string, int>();
		foreach (Node n in CurrentScene.FindChildren("*", "MeshInstance3D", true, false))
		{
			var mi = (MeshInstance3D)n;
			if (mi.Mesh == null || !mi.IsVisibleInTree())
				continue;
			long t = 0;
			for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
			{
				var arrays = mi.Mesh.SurfaceGetArrays(s);
				var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
				t += idx.Length > 0 ? idx.Length / 3 : arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length / 3;
			}
			string key = Source(mi);
			tris[key] = tris.GetValueOrDefault(key) + t;
			counts[key] = counts.GetValueOrDefault(key) + 1;
		}
		GD.Print($"Total en escena: {tris.Values.Sum() / 1000}k triángulos en {counts.Values.Sum()} mallas");
		foreach ((string key, long t) in tris.OrderByDescending(kv => kv.Value).Take(20))
			GD.Print($"  {t / 1000,6}k  x{counts[key],-4} {key}");
	}

	private static string Source(Node n)
	{
		for (Node p = n; p != null; p = p.GetParent())
		{
			if (p is RobotRig rig)
				return "robot " + rig.RobotId;
			if (!string.IsNullOrEmpty(p.SceneFilePath) && p.SceneFilePath != GameFlow.LevelScene)
				return p.SceneFilePath.GetFile();
		}
		return n.GetParent()?.GetType().Name ?? "?";
	}
}
