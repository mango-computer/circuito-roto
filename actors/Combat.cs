using System;
using Godot;

/// <summary>Capas de física (las mismas que en Proyecto → Configuración → Nombres de capas).</summary>
public static class Layers
{
	public const uint World = 1 << 0;
	public const uint Player = 1 << 1;
	public const uint Enemies = 1 << 2;
	public const uint PlayerShots = 1 << 3;
	public const uint EnemyShots = 1 << 4;
	public const uint Destructibles = 1 << 5;
	public const uint Interaction = 1 << 6;
}

/// <summary>Un golpe: cuánto daño, desde dónde y con qué empuje.</summary>
public sealed class HitInfo
{
	public int Damage { get; init; }
	public Vector3 Point { get; init; }
	public Vector3 Direction { get; init; }
	public float Knockback { get; init; }
	public float Stun { get; init; }
	public bool Explosive { get; init; }
	public Node3D Source { get; init; }
	public bool FromPlayer { get; init; }
}

/// <summary>Cualquier cosa que puede recibir golpes: robots, barriles, barricadas.</summary>
public interface IDamageable
{
	bool IsAlive { get; }
	void TakeHit(HitInfo hit);
}

/// <summary>Vida de un actor como clase C# simple: avisa de cada cambio y de la muerte.</summary>
public sealed class Health
{
	public int Max { get; private set; }
	public int Current { get; private set; }
	public bool IsDead => Current <= 0;
	public float Ratio => Max > 0 ? (float)Current / Max : 0.0f;

	public event Action<int, int> Changed;
	public event Action Died;

	public Health(int max)
	{
		Max = max;
		Current = max;
	}

	/// <summary>Resta vida. Devuelve true si este golpe lo ha matado.</summary>
	public bool Damage(int amount)
	{
		if (IsDead || amount <= 0)
			return false;
		Current = Math.Max(Current - amount, 0);
		Changed?.Invoke(Current, Max);
		if (Current > 0)
			return false;
		Died?.Invoke();
		return true;
	}

	public void Heal(int amount)
	{
		if (IsDead)
			return;
		Current = Math.Min(Current + amount, Max);
		Changed?.Invoke(Current, Max);
	}

	public void Reset(int max)
	{
		Max = max;
		Current = max;
		Changed?.Invoke(Current, Max);
	}
}

/// <summary>Ayudas de combate compartidas.</summary>
public static class Combat
{
	/// <summary>Daña a todo lo dañable dentro de una esfera, con menos daño en el borde.</summary>
	public static int Blast(Node3D from, Vector3 center, float radius, int damage, uint mask, bool fromPlayer, float knockback = 14.0f)
	{
		var shape = new SphereShape3D { Radius = radius };
		var query = new PhysicsShapeQueryParameters3D
		{
			Shape = shape,
			Transform = new Transform3D(Basis.Identity, center),
			CollisionMask = mask,
			CollideWithAreas = true,
		};
		var results = from.GetWorld3D().DirectSpaceState.IntersectShape(query, 32);
		int hits = 0;
		foreach (Godot.Collections.Dictionary r in results)
		{
			if (r["collider"].AsGodotObject() is not IDamageable target || !target.IsAlive)
				continue;
			var node = (Node3D)target;
			Vector3 offset = node.GlobalPosition - center;
			offset.Y = 0.0f;
			float falloff = Mathf.Clamp(1.0f - offset.Length() / (radius + 1.5f), 0.35f, 1.0f);
			target.TakeHit(new HitInfo
			{
				Damage = Mathf.RoundToInt(damage * falloff),
				Point = node.GlobalPosition,
				Direction = offset.LengthSquared() > 0.01f ? offset.Normalized() : Vector3.Forward,
				Knockback = knockback * falloff,
				Stun = 0.4f,
				Explosive = true,
				Source = from,
				FromPlayer = fromPlayer,
			});
			hits++;
		}
		return hits;
	}

	/// <summary>Dónde colgar efectos y objetos sueltos: la escena actual o, si no la hay (pruebas), el padre.</summary>
	public static Node SceneRoot(Node from) => from.GetTree().CurrentScene ?? from.GetParent();

	/// <summary>Ángulo de giro (Rotation.Y) para mirar en una dirección del plano.</summary>
	public static float YawOf(Vector3 dir) => Mathf.Atan2(-dir.X, -dir.Z);

	public static Vector3 DirOf(float yaw) => new(-Mathf.Sin(yaw), 0.0f, -Mathf.Cos(yaw));
}
