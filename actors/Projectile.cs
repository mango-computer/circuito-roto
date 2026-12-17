using System.Collections.Generic;
using Godot;

/// <summary>
/// Proyectil con detección por rayo: en cada paso de física lanza un rayo desde donde estaba hasta
/// donde estará, así no atraviesa nada aunque vaya rápido. Los proyectiles enemigos "derribables"
/// (obuses, misiles) llevan además un Area3D en la capa de disparos enemigos para que el jugador
/// pueda abatirlos en el aire.
/// </summary>
public partial class Projectile : Node3D
{
	public Vector3 Velocity { get; set; }
	public int Damage { get; set; } = 10;
	public bool FromPlayer { get; set; } = true;
	public float Lifetime { get; set; } = 1.4f;
	public float Knockback { get; set; } = 3.0f;
	public float Stun { get; set; }
	/// <summary>Si es mayor que 0, explota al impactar y daña en esa esfera.</summary>
	public float BlastRadius { get; set; }
	public bool Shootable { get; set; }
	public Node3D Shooter { get; set; }
	public Color Tint { get; set; } = new(0.3f, 0.8f, 1.0f);
	public Vector3 Size { get; set; } = new(0.22f, 0.22f, 1.2f);
	/// <summary>Gravedad para tiros parabólicos (obuses). 0 = línea recta.</summary>
	public float Gravity { get; set; }

	private static readonly Dictionary<Color, StandardMaterial3D> Materials = new();
	private float _age;
	private Godot.Collections.Array<Rid> _exclude = new();
	private bool _done;

	public override void _Ready()
	{
		var mesh = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = Size },
			MaterialOverride = MaterialFor(Tint),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		AddChild(mesh);
		if (Shooter is CollisionObject3D body)
			_exclude.Add(body.GetRid());
		if (!FromPlayer)
			AddToGroup("enemy_shots");
		if (Shootable)
		{
			var area = new Area3D { CollisionLayer = Layers.EnemyShots, CollisionMask = 0, Monitoring = false };
			area.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = Mathf.Max(Size.X, 0.6f) } });
			AddChild(area);
		}
		Orient();
	}

	private static StandardMaterial3D MaterialFor(Color tint)
	{
		if (Materials.TryGetValue(tint, out StandardMaterial3D mat))
			return mat;
		mat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = tint,
			EmissionEnabled = true,
			Emission = tint,
			EmissionEnergyMultiplier = 3.0f,
		};
		Materials[tint] = mat;
		return mat;
	}

	private void Orient()
	{
		if (Velocity.LengthSquared() > 0.001f)
			LookAt(GlobalPosition + Velocity, Mathf.Abs(Velocity.Normalized().Y) > 0.98f ? Vector3.Right : Vector3.Up);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_done)
			return;
		float dt = (float)delta;
		_age += dt;
		if (_age >= Lifetime)
		{
			Expire(GlobalPosition, Vector3.Up);
			return;
		}
		Velocity += Vector3.Down * Gravity * dt;
		Vector3 from = GlobalPosition;
		Vector3 to = from + Velocity * dt;
		uint mask = Layers.World | Layers.Destructibles | (FromPlayer ? Layers.Enemies | Layers.EnemyShots : Layers.Player);
		var query = PhysicsRayQueryParameters3D.Create(from, to, mask, _exclude);
		query.CollideWithAreas = FromPlayer;
		var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
		if (hit.Count > 0)
		{
			Impact(hit["collider"].AsGodotObject(), (Vector3)hit["position"], (Vector3)hit["normal"]);
			return;
		}
		// El suelo es el plano y = 0: los obuses explotan al tocarlo.
		if (to.Y <= 0.05f && Gravity > 0.0f)
		{
			Impact(null, new Vector3(to.X, 0.0f, to.Z), Vector3.Up);
			return;
		}
		GlobalPosition = to;
		if (Gravity > 0.0f)
			Orient();
	}

	private void Impact(GodotObject collider, Vector3 point, Vector3 normal)
	{
		if (collider is Area3D area && area.GetParent() is Projectile shell)
		{
			shell.ShootDown();
			Expire(point, normal);
			return;
		}
		if (BlastRadius > 0.0f)
		{
			uint targets = FromPlayer ? Layers.Enemies | Layers.Destructibles : Layers.Player | Layers.Destructibles;
			Combat.Blast(this, point, BlastRadius, Damage, targets, FromPlayer);
			Events.Explosion(point, BlastRadius / 3.0f, "ground");
			Events.Shake(0.35f);
			Events.Noise(point, 18.0f);
			Finish();
			return;
		}
		if (collider is IDamageable target && target.IsAlive)
		{
			target.TakeHit(new HitInfo
			{
				Damage = Damage,
				Point = point,
				Direction = new Vector3(Velocity.X, 0.0f, Velocity.Z).Normalized(),
				Knockback = Knockback,
				Stun = Stun,
				Source = Shooter,
				FromPlayer = FromPlayer,
			});
		}
		Expire(point, normal);
	}

	/// <summary>Un disparo del jugador lo ha alcanzado en el aire.</summary>
	public void ShootDown()
	{
		if (_done)
			return;
		Events.Explosion(GlobalPosition, 0.5f, "air");
		Events.Sound("shot_down", GlobalPosition);
		Finish();
	}

	private void Expire(Vector3 point, Vector3 normal)
	{
		Events.Sparks(point, normal, Tint);
		Finish();
	}

	private void Finish()
	{
		_done = true;
		QueueFree();
	}
}
