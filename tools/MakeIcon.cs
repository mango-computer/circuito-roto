using System.Threading.Tasks;
using Godot;

/// <summary>
/// Genera res://icon.png (512x512): T-7 de cerca sobre un fondo de atardecer.
/// ~/godot/godot.sh --path . --script res://tools/MakeIcon.cs
/// </summary>
public partial class MakeIcon : SceneTree
{
	public override void _Initialize() => _ = Run();

	private async Task Run()
	{
		await ToSignal(this, SceneTree.SignalName.ProcessFrame);
		var vp = new SubViewport { Size = new Vector2I(512, 512), TransparentBg = false, Msaa3D = Viewport.Msaa.Msaa4X, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
		Root.AddChild(vp);
		var sky = new ProceduralSkyMaterial { SkyTopColor = new Color(0.12f, 0.16f, 0.3f), SkyHorizonColor = new Color(0.98f, 0.5f, 0.3f), GroundHorizonColor = new Color(0.98f, 0.5f, 0.3f), GroundBottomColor = new Color(0.2f, 0.1f, 0.15f) };
		vp.AddChild(new WorldEnvironment { Environment = new Environment { BackgroundMode = Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = sky }, AmbientLightSource = Environment.AmbientSource.Sky, TonemapMode = Environment.ToneMapper.Agx, GlowEnabled = true, GlowBloom = 0.2f } });
		vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-30, 150, 0), LightEnergy = 1.6f, LightColor = new Color(1.0f, 0.85f, 0.7f) });
		vp.AddChild(new OmniLight3D { Position = new Vector3(-3, 4, -4), LightColor = new Color(0.4f, 0.85f, 1.0f), LightEnergy = 4.0f, OmniRange = 12 });
		var rig = new RobotRig { RobotId = "trooper" };
		vp.AddChild(rig);
		rig.SnapTo(Mathf.DegToRad(25), Mathf.DegToRad(25));
		var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 4.6f, Current = true };
		vp.AddChild(cam);
		cam.Position = new Vector3(-2.5f, 3.4f, -6.5f);
		cam.LookAt(new Vector3(0, 2.4f, 0));
		for (int i = 0; i < 30; i++)
			await ToSignal(this, SceneTree.SignalName.ProcessFrame);
		Image image = vp.GetTexture().GetImage();
		image.SavePng("res://icon.png");
		GD.Print("icono guardado");
		Quit();
	}
}
