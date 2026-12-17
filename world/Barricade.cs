using Godot;

/// <summary>
/// Barricada de bloques de hormigón. Si es destructible, solo cede a explosiones (barriles,
/// obuses), así enseña a usar el entorno. Al romperse dispara su canal.
/// </summary>
public partial class Barricade : StaticBody3D, IDamageable
{
	[Export] public float Width { get; set; } = 12.0f;
	[Export] public bool Destructible { get; set; }
	[Export] public int MaxHealth { get; set; } = 40;
	[Export] public string Channel { get; set; } = "";

	public bool IsAlive => _health > 0;

	private int _health;
	private static StandardMaterial3D _concrete;
	private static StandardMaterial3D _stripes;

	public override void _Ready()
	{
		if (Destructible && Channel != "" && GameState.Instance.StoryFlag("broken_" + Channel))
		{
			QueueFree(); // Ya se rompió en esta partida (al continuar un guardado).
			return;
		}
		_health = MaxHealth;
		CollisionLayer = Destructible ? Layers.World | Layers.Destructibles : Layers.World;
		CollisionMask = 0;
		AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Width, 2.4f, 1.6f) }, Position = Vector3.Up * 1.2f });
		_concrete ??= new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.6f, 0.56f), Roughness = 0.9f };
		_stripes ??= new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.75f, 0.1f), Roughness = 0.7f };
		int blocks = Mathf.Max(1, Mathf.RoundToInt(Width / 2.0f));
		var rng = new RandomNumberGenerator { Seed = (ulong)Mathf.Abs(GetInstanceId().GetHashCode()) };
		for (int i = 0; i < blocks; i++)
		{
			float x = -Width / 2.0f + (i + 0.5f) * Width / blocks;
			var block = new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(Width / blocks - 0.15f, 1.6f + rng.RandfRange(0, 0.5f), 1.4f) },
				MaterialOverride = i % 2 == 0 ? _concrete : _stripes,
				Position = new Vector3(x, 0.9f, rng.RandfRange(-0.15f, 0.15f)),
				Rotation = new Vector3(0, rng.RandfRange(-0.08f, 0.08f), 0),
			};
			AddChild(block);
		}
	}

	public void TakeHit(HitInfo hit)
	{
		if (!Destructible || !IsAlive)
			return;
		if (!hit.Explosive)
		{
			Events.Sparks(hit.Point, -hit.Direction, new Color(0.8f, 0.8f, 0.7f));
			Events.Message("Demasiado resistente: hace falta una explosión", 1.5f);
			return;
		}
		_health -= hit.Damage;
		if (_health > 0)
			return;
		Events.Explosion(GlobalPosition + Vector3.Up, 1.2f, "ground");
		Events.Shake(0.6f);
		Events.Sound("crumble", GlobalPosition);
		if (Channel != "")
		{
			GameState.Instance.Story["broken_" + Channel] = true;
			Events.Trigger(Channel);
		}
		QueueFree();
	}
}
