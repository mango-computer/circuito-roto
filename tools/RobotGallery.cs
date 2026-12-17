using System.Threading.Tasks;
using Godot;

/// <summary>
/// Galería de robots para revisar los rigs: los coloca en fila caminando y guarda capturas.
/// ~/godot/godot.sh --path . --script res://tools/RobotGallery.cs
/// </summary>
public partial class RobotGallery : SceneTree
{
	private static readonly string[] Ids = { "trooper", "recon", "spider", "tank", "fighter", "golem", "chispa", "cargo", "guardian" };

	public override void _Initialize() => _ = Run();

	private async Task Run()
	{
		await ToSignal(this, SceneTree.SignalName.ProcessFrame);
		var world = new Node3D();
		Root.AddChild(world);
		var sun = new DirectionalLight3D { RotationDegrees = new Vector3(-50, -35, 0), ShadowEnabled = true };
		world.AddChild(sun);
		var env = new Environment
		{
			BackgroundMode = Environment.BGMode.Color,
			BackgroundColor = new Color(0.35f, 0.38f, 0.42f),
			AmbientLightSource = Environment.AmbientSource.Color,
			AmbientLightColor = new Color(0.6f, 0.62f, 0.7f),
			TonemapMode = Environment.ToneMapper.Agx,
			GlowEnabled = true,
		};
		world.AddChild(new WorldEnvironment { Environment = env });
		var floor = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(120, 40) } };
		world.AddChild(floor);

		var rigs = new RobotRig[Ids.Length];
		var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 26.0f };
		world.AddChild(cam);
		cam.Current = true;
		// La misma vista que en el juego: desde +X+Z, 35° hacia abajo. Robots mirando a la cámara.
		float facing = Mathf.DegToRad(45.0f);
		Vector3 right = new Vector3(1, 0, -1).Normalized();
		Vector3 down = new Vector3(1, 0, 1).Normalized();
		for (int i = 0; i < Ids.Length; i++)
		{
			var rig = new RobotRig { RobotId = Ids[i] };
			world.AddChild(rig);
			rig.Position = right * ((i % 3) - 1) * 10.0f + down * ((i / 3) - 1) * 10.0f;
			rig.Stride = 0.7f;
			rig.SnapTo(facing, facing);
			rigs[i] = rig;
			GD.Print($"{Ids[i]}: alto {rig.Height:0.0} m, radio {rig.Radius:0.0} m, piernas {rig.Meshes.Legs.Count}");
		}
		cam.Position = new Vector3(30, 30 * 0.7071f * 1.0f, 30);
		cam.LookAt(new Vector3(0, 2, 0));
		await Frames(40);
		Save("galeria_iso.png");
		foreach (RobotRig rig in rigs)
			rig.AimYaw = facing + Mathf.DegToRad(70);
		await Frames(30);
		Save("galeria_apuntando.png");
		// Perfil: robots mirando a -Z y cámara en +X; el frente de cada robot queda a la derecha.
		for (int i = 0; i < rigs.Length; i++)
		{
			rigs[i].Position = new Vector3(0, (2 - i / 3) * 9.0f, ((i % 3) - 1) * 12.0f);
			rigs[i].SnapTo(0.0f, 0.0f);
			rigs[i].Stride = 0.0f;
		}
		sun.RotationDegrees = new Vector3(-25, 90, 0);
		floor.Visible = false;
		cam.Position = new Vector3(60, 11, 0);
		cam.LookAt(new Vector3(0, 11, 0));
		cam.Size = 30.0f;
		await Frames(20);
		Save("galeria_perfil.png");
		// De frente: cámara en -Z mirando a +Z (lo que vería alguien delante del robot).
		for (int i = 0; i < rigs.Length; i++)
			rigs[i].Position = new Vector3(((i % 3) - 1) * -12.0f, (2 - i / 3) * 9.0f, 0);
		sun.RotationDegrees = new Vector3(-25, 180, 0);
		cam.Position = new Vector3(0, 11, -60);
		cam.LookAt(new Vector3(0, 11, 0));
		await Frames(20);
		Save("galeria_cara.png");
		Quit();
	}

	private async Task Frames(int n)
	{
		for (int i = 0; i < n; i++)
			await ToSignal(this, SceneTree.SignalName.ProcessFrame);
	}

	private void Save(string file)
	{
		DirAccess.MakeDirRecursiveAbsolute("res://shots");
		Root.GetTexture().GetImage().SavePng("res://shots/" + file);
	}
}
