using Godot;

/// <summary>
/// Estación de carga: punto de control. Al pisarla repara al jugador, recarga el pulso y guarda
/// la posición para reaparecer. Inactiva → Activa (la última activada es la que cuenta).
/// </summary>
public partial class ChargeStation : Area3D
{
	[Export] public string StationName { get; set; } = "Estación de carga";

	private StandardMaterial3D _ringMat;
	private OmniLight3D _light;
	private bool _active;
	private static readonly Color Idle = new(0.3f, 0.5f, 0.6f);
	private static readonly Color Lit = new(0.35f, 1.0f, 0.6f);

	public override void _Ready()
	{
		AddToGroup("charge_stations");
		CollisionLayer = 0;
		CollisionMask = Layers.Player;
		AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 3.0f, Height = 4.0f }, Position = Vector3.Up * 2.0f });
		var baseMat = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.23f, 0.26f), Metallic = 0.6f, Roughness = 0.5f };
		AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 3.0f, BottomRadius = 3.2f, Height = 0.3f }, MaterialOverride = baseMat, Position = Vector3.Up * 0.15f });
		_ringMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Idle, EmissionEnabled = true, Emission = Idle, EmissionEnergyMultiplier = 2.0f };
		AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 2.4f, OuterRadius = 2.7f }, MaterialOverride = _ringMat, Position = Vector3.Up * 0.35f, Scale = new Vector3(1, 0.3f, 1) });
		_light = new OmniLight3D { LightColor = Idle, OmniRange = 6.0f, LightEnergy = 1.0f, Position = Vector3.Up * 1.5f };
		AddChild(_light);
		BodyEntered += OnBodyEntered;
	}

	private void OnBodyEntered(Node3D body)
	{
		if (body is not Player)
			return;
		GameState gs = GameState.Instance;
		bool first = !_active;
		foreach (Node n in GetTree().GetNodesInGroup("charge_stations"))
			if (n is ChargeStation s && s != this)
				s.SetActive(false);
		SetActive(true);
		gs.SetCheckpoint(GlobalPosition);
		gs.RestoreFullHealth();
		((Player)body).Pulse.Refill();
		Events.Bus.EmitSignal(Events.SignalName.CheckpointReached, GlobalPosition);
		Events.Sound("checkpoint", GlobalPosition);
		if (first)
			Events.Message($"{StationName}: sistemas reparados", 2.5f);
	}

	public void SetActive(bool active)
	{
		_active = active;
		Color c = active ? Lit : Idle;
		_ringMat.AlbedoColor = c;
		_ringMat.Emission = c;
		_light.LightColor = c;
		_light.LightEnergy = active ? 2.0f : 1.0f;
	}
}
