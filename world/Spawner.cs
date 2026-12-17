using Godot;

/// <summary>Aparición de robots con un haz de luz desde el cielo (teletransporte).</summary>
public static class Spawner
{
	public static Enemy Spawn(Node parent, string scenePath, Vector3 at, string squad = "", bool alerted = true)
	{
		var enemy = GD.Load<PackedScene>(scenePath).Instantiate<Enemy>();
		enemy.Squad = squad;
		// La posición antes de entrar al árbol: _Ready guarda su "casa" ahí.
		enemy.Position = parent is Node3D p3 ? p3.ToLocal(at) : at;
		parent.AddChild(enemy);
		if (alerted)
		{
			enemy.Awareness = 1.0f;
			enemy.LastKnown = (parent.GetTree().GetFirstNodeInGroup("player") as Node3D)?.GlobalPosition ?? at;
		}
		TeleportBeam.Spawn(parent, at);
		return enemy;
	}
}

/// <summary>Columna de luz que se estrecha y desaparece.</summary>
public partial class TeleportBeam : MeshInstance3D
{
	public static void Spawn(Node parent, Vector3 at)
	{
		var beam = new TeleportBeam();
		parent.AddChild(beam);
		beam.GlobalPosition = at + Vector3.Up * 15.0f;
	}

	public override void _Ready()
	{
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		var mat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			AlbedoColor = new Color(1.0f, 0.35f, 0.25f, 0.9f),
		};
		Mesh = new CylinderMesh { TopRadius = 1.6f, BottomRadius = 1.6f, Height = 30.0f };
		MaterialOverride = mat;
		CastShadow = ShadowCastingSetting.Off;
		var light = new OmniLight3D { LightColor = new Color(1.0f, 0.4f, 0.3f), OmniRange = 8.0f, LightEnergy = 4.0f, Position = Vector3.Down * 13.0f };
		AddChild(light);
		Tween t = CreateTween().SetParallel();
		t.TweenProperty(this, "scale", new Vector3(0.05f, 1.0f, 0.05f), 0.6).SetEase(Tween.EaseType.In);
		t.TweenProperty(mat, "albedo_color:a", 0.0f, 0.6);
		t.TweenProperty(light, "light_energy", 0.0f, 0.6);
		t.Chain().TweenCallback(Callable.From(QueueFree));
		Events.Sound("teleport", GlobalPosition);
	}
}
