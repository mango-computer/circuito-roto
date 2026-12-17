using Godot;

/// <summary>Farola: poste, brazo y una luz cálida. La ciudad está al atardecer y las farolas guían.</summary>
public partial class StreetLight : Node3D
{
	[Export] public Color LightColor { get; set; } = new(1.0f, 0.78f, 0.5f);
	[Export] public float Energy { get; set; } = 2.2f;

	private static StandardMaterial3D _pole;
	private static StandardMaterial3D _lamp;

	public override void _Ready()
	{
		_pole ??= new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.16f, 0.18f), Metallic = 0.8f, Roughness = 0.4f };
		_lamp ??= new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = LightColor, EmissionEnabled = true, Emission = LightColor, EmissionEnergyMultiplier = 3.0f };
		AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.16f, Height = 6.0f }, MaterialOverride = _pole, Position = Vector3.Up * 3.0f });
		AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.16f, 1.6f) }, MaterialOverride = _pole, Position = new Vector3(0, 5.9f, -0.7f) });
		AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.15f, 0.7f) }, MaterialOverride = _lamp, Position = new Vector3(0, 5.8f, -1.4f) });
		AddChild(new OmniLight3D { LightColor = LightColor, LightEnergy = Energy, OmniRange = 14.0f, OmniAttenuation = 1.4f, Position = new Vector3(0, 5.4f, -1.4f) });
	}
}
