using Godot;

/// <summary>Contenedor o caja de obstáculo: bloque sólido con franjas, del tamaño y color que se indique.</summary>
public partial class Crate : StaticBody3D
{
	[Export] public Vector3 Size { get; set; } = new(2.6f, 2.6f, 6.0f);
	[Export] public Color Tint { get; set; } = new(0.7f, 0.25f, 0.15f);

	public override void _Ready()
	{
		CollisionLayer = Layers.World;
		CollisionMask = 0;
		AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Size }, Position = Vector3.Up * Size.Y / 2.0f });
		var mat = new StandardMaterial3D { AlbedoColor = Tint, Roughness = 0.7f, Metallic = 0.3f };
		AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = Size }, MaterialOverride = mat, Position = Vector3.Up * Size.Y / 2.0f });
		// Nervios verticales para que parezca un contenedor de carga.
		var rib = new StandardMaterial3D { AlbedoColor = Tint.Darkened(0.35f), Roughness = 0.8f };
		bool alongZ = Size.Z >= Size.X;
		float length = alongZ ? Size.Z : Size.X;
		int ribs = Mathf.Max(2, (int)(length / 1.2f));
		for (int i = 0; i <= ribs; i++)
		{
			float t = -length / 2.0f + i * length / ribs;
			var size = alongZ ? new Vector3(Size.X + 0.08f, Size.Y - 0.2f, 0.12f) : new Vector3(0.12f, Size.Y - 0.2f, Size.Z + 0.08f);
			var pos = alongZ ? new Vector3(0, Size.Y / 2.0f, t) : new Vector3(t, Size.Y / 2.0f, 0);
			AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = rib, Position = pos });
		}
	}
}
