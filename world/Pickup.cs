using Godot;

public enum PickupKind { Scrap, Repair, Coolant }

/// <summary>
/// Objeto que se recoge al pasar cerca: chatarra (moneda para mejoras), kit de reparación (vida)
/// o refrigerante (recarga el pulso). Salta al aparecer y la chatarra vuela hacia el jugador
/// cuando está cerca (imán).
/// </summary>
public partial class Pickup : Node3D
{
	[Export] public PickupKind Kind { get; set; } = PickupKind.Scrap;
	[Export] public int Value { get; set; } = 1;

	private const float MagnetRange = 8.0f;
	private const float CollectRange = 1.8f;
	private Vector3 _velocity;
	private float _age;
	private Node3D _visual;
	private static readonly System.Collections.Generic.Dictionary<PickupKind, StandardMaterial3D> Materials = new();

	public static void DropScrap(Node from, Vector3 at, int total)
	{
		int pieces = Mathf.Clamp(total / 2, 1, 6);
		for (int i = 0; i < pieces; i++)
		{
			int value = total / pieces + (i < total % pieces ? 1 : 0);
			Spawn(from, at, PickupKind.Scrap, value);
		}
	}

	public static void Spawn(Node from, Vector3 at, PickupKind kind, int value = 1)
	{
		var p = new Pickup { Kind = kind, Value = value };
		from.GetTree().CurrentScene.CallDeferred(Node.MethodName.AddChild, p);
		p.Position = at + Vector3.Up * 1.0f;
		float angle = GD.Randf() * Mathf.Tau;
		p._velocity = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (float)GD.RandRange(2.0, 6.0) + Vector3.Up * (float)GD.RandRange(6.0, 9.0);
	}

	public override void _Ready()
	{
		AddToGroup("pickups");
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		float size = Kind == PickupKind.Scrap ? 0.45f : 0.8f;
		_visual = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = Vector3.One * size },
			MaterialOverride = MaterialFor(Kind),
		};
		AddChild(_visual);
		if (Kind != PickupKind.Scrap)
			AddChild(new OmniLight3D { LightColor = ColorOf(Kind), OmniRange = 3.0f, LightEnergy = 1.5f, Position = Vector3.Up * 0.5f });
	}

	private static Color ColorOf(PickupKind kind) => kind switch
	{
		PickupKind.Repair => new Color(0.3f, 1.0f, 0.45f),
		PickupKind.Coolant => new Color(0.35f, 0.8f, 1.0f),
		_ => new Color(1.0f, 0.62f, 0.2f),
	};

	private static StandardMaterial3D MaterialFor(PickupKind kind)
	{
		if (Materials.TryGetValue(kind, out StandardMaterial3D m))
			return m;
		Color c = ColorOf(kind);
		m = new StandardMaterial3D { AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = 1.6f, Metallic = 0.4f, Roughness = 0.4f };
		Materials[kind] = m;
		return m;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_age += dt;
		_visual.RotateY(dt * 3.0f);
		_visual.Position = new Vector3(0, Mathf.Sin(_age * 4.0f) * 0.12f, 0);
		var player = GetTree().GetFirstNodeInGroup("player") as Player;
		Vector3 pos = Position;
		if (player != null && player.IsAlive && _age > 0.5f)
		{
			Vector3 target = player.GlobalPosition + Vector3.Up * 1.5f;
			float dist = pos.DistanceTo(target);
			if (dist < CollectRange)
			{
				Collect();
				return;
			}
			if (dist < MagnetRange && (Kind == PickupKind.Scrap || dist < 3.0f))
				_velocity = _velocity.Lerp((target - pos).Normalized() * 24.0f, 1.0f - Mathf.Exp(-8.0f * dt));
		}
		if (pos.Y > 0.5f || _velocity.Y > 0.0f)
			_velocity.Y -= 25.0f * dt;
		pos += _velocity * dt;
		if (pos.Y < 0.5f)
		{
			pos.Y = 0.5f;
			_velocity = new Vector3(_velocity.X * 0.5f, Mathf.Abs(_velocity.Y) * 0.3f, _velocity.Z * 0.5f);
			if (_velocity.Length() < 0.6f)
				_velocity = Vector3.Zero;
		}
		Position = pos;
		if (_age > 40.0f)
			QueueFree();
	}

	private void Collect()
	{
		GameState gs = GameState.Instance;
		switch (Kind)
		{
			case PickupKind.Scrap:
				gs.AddScrap(Value);
				Events.Sound("pickup", GlobalPosition);
				break;
			case PickupKind.Repair:
				gs.Heal(25);
				Events.Sound("heal", GlobalPosition);
				Events.Message("+25 integridad", 1.2f);
				break;
			case PickupKind.Coolant:
				(GetTree().GetFirstNodeInGroup("player") as Player)?.Pulse.Refill();
				Events.Sound("heal", GlobalPosition);
				Events.Message("Pulso recargado", 1.2f);
				break;
		}
		QueueFree();
	}
}
