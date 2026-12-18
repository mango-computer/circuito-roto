using Godot;

/// <summary>Farola: poste, brazo y una luz cálida. La ciudad está al atardecer y las farolas guían.</summary>
public partial class StreetLight : Node3D
{
	[Export] public Color LightColor { get; set; } = new(1.0f, 0.78f, 0.5f);
	[Export] public float Energy { get; set; } = 2.2f;

	private static StandardMaterial3D _pole;
	private static StandardMaterial3D _lamp;

	private OmniLight3D _light;
	private StandardMaterial3D _lampMat;

	public override void _Ready()
	{
		AddToGroup("street_lights");
		_pole ??= new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.16f, 0.18f), Metallic = 0.8f, Roughness = 0.4f };
		_lamp ??= new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = LightColor, EmissionEnabled = true, Emission = LightColor, EmissionEnergyMultiplier = 3.0f };
		AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.16f, Height = 6.0f }, MaterialOverride = _pole, Position = Vector3.Up * 3.0f });
		AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.16f, 1.6f) }, MaterialOverride = _pole, Position = new Vector3(0, 5.9f, -0.7f) });
		_lampMat = (StandardMaterial3D)_lamp.Duplicate();
		AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.15f, 0.7f) }, MaterialOverride = _lampMat, Position = new Vector3(0, 5.8f, -1.4f) });
		_light = new OmniLight3D { LightColor = LightColor, LightEnergy = Energy, OmniRange = 14.0f, OmniAttenuation = 1.4f, Position = new Vector3(0, 5.4f, -1.4f) };
		AddChild(_light);
		ApplyQuality();
	}

	/// <summary>
	/// En modo rendimiento la farola no ilumina el suelo (el foco emisivo se sigue viendo): decenas de
	/// luces puntuales encarecen cada píxel en una GPU de móvil. Al final, si la ciudad se enciende, sí.
	/// </summary>
	public void ApplyQuality() => _light.Visible = !Settings.Performance || _litByStory;

	private bool _litByStory;

	/// <summary>Cambia la luz con un pequeño retraso (para que la ciudad se encienda o apague en cadena).</summary>
	public void SetLit(float energyScale, Color color, double delay)
	{
		_litByStory = energyScale > 0.0f;
		ApplyQuality();
		Tween t = CreateTween();
		t.TweenInterval(delay);
		t.TweenProperty(_light, "light_energy", Energy * energyScale, 0.6);
		t.Parallel().TweenProperty(_light, "light_color", color, 0.6);
		t.Parallel().TweenProperty(_lampMat, "emission_energy_multiplier", 3.0f * energyScale, 0.6);
	}
}
