using Godot;

// Estados del jugador. Cada uno decide sus salidas; las compartidas (desactivado cuando hay diálogo
// o pausa) se declaran una sola vez en la máquina con AddGlobal.

/// <summary>Quieto: frena, mira hacia donde apunta y espera entrada.</summary>
public sealed class PlayerIdle : State<Player>
{
	public override void Update(double delta)
	{
		Player p = Owner;
		p.Steer(Vector3.Zero, (float)delta, p.Acceleration);
		p.FaceLegs(Vector3.Zero);
		p.TryInteract();
		if (p.WantsDash())
			Go<PlayerDash>();
		else if (p.MoveInput() != Vector3.Zero)
			Go<PlayerMove>();
	}

	public override bool OnEvent(string name, object data) => PlayerShared.OnHit(this, name);
}

/// <summary>Caminando: acelera hacia la entrada; más lento mientras dispara.</summary>
public sealed class PlayerMove : State<Player>
{
	public override void Update(double delta)
	{
		Player p = Owner;
		Vector3 input = p.MoveInput();
		float speed = p.MoveSpeed * (p.Weapon.TriggerHeld ? 0.8f : 1.0f);
		p.Steer(input * speed, (float)delta, p.Acceleration);
		p.FaceLegs(input);
		p.TryInteract();
		if (p.WantsDash())
			Go<PlayerDash>();
		else if (input == Vector3.Zero)
			Go<PlayerIdle>();
	}

	public override bool OnEvent(string name, object data) => PlayerShared.OnHit(this, name);
}

/// <summary>Esquiva: un acelerón corto en el que es invulnerable y atraviesa a los enemigos.</summary>
public sealed class PlayerDash : State<Player>
{
	private Vector3 _dir;
	private double _ghostTimer;

	public override void Enter()
	{
		Player p = Owner;
		Vector3 input = p.MoveInput();
		_dir = input != Vector3.Zero ? input.Normalized() : p.AimDirection;
		p.DashCooldownLeft = p.DashCooldown;
		p.SetCollisionMaskValue(3, false); // Atraviesa a los enemigos.
		p.FaceLegs(_dir);
		_ghostTimer = 0.0;
		Events.Sound("dash", p.GlobalPosition);
	}

	public override void Update(double delta)
	{
		Player p = Owner;
		p.Velocity = _dir * p.DashSpeed;
		_ghostTimer -= delta;
		if (_ghostTimer <= 0.0)
		{
			_ghostTimer = 0.045;
			Afterimage.Spawn(p.Rig, new Color(0.35f, 0.85f, 1.0f, 0.45f));
		}
		if (TimeInState >= p.DashTime)
			Go<PlayerMove>();
	}

	public override void Exit()
	{
		Owner.SetCollisionMaskValue(3, true);
		Owner.Velocity *= 0.35f;
	}
}

/// <summary>Herido: un tirón hacia atrás sin control durante un instante.</summary>
public sealed class PlayerHurt : State<Player>
{
	public override void Update(double delta)
	{
		Owner.Steer(Vector3.Zero, (float)delta, Owner.Acceleration * 0.5f);
		if (TimeInState >= 0.16)
			Go<PlayerIdle>();
	}
}

/// <summary>Destruido: estalla en cubos. Sale de aquí al reaparecer (Player.Respawn).</summary>
public sealed class PlayerDead : State<Player>
{
	public override void Enter()
	{
		Player p = Owner;
		p.Velocity = Vector3.Zero;
		Vector3 push = p.LastHit != null ? p.LastHit.Direction * 6.0f : Vector3.Zero;
		p.Rig.Visible = true;
		p.Rig.Shatter(push, 220);
		Events.Explosion(p.GlobalPosition + Vector3.Up, 1.4f, "ground");
		Events.Sound("player_death", p.GlobalPosition);
		Events.Shake(1.0f);
	}

	public override void Update(double delta) => Owner.Velocity = Vector3.Zero;
}

/// <summary>Sin control (diálogo, pausa, final): se detiene y espera.</summary>
public sealed class PlayerDisabled : State<Player>
{
	public override void Update(double delta)
	{
		Owner.Steer(Vector3.Zero, (float)delta, Owner.Acceleration);
		Owner.FaceLegs(Vector3.Zero);
		if (Owner.CanAct)
			Go<PlayerIdle>();
	}
}

internal static class PlayerShared
{
	/// <summary>Un golpe interrumpe caminar o estar quieto (la esquiva es invulnerable).</summary>
	public static bool OnHit(State<Player> state, string name)
	{
		if (name != "hit")
			return false;
		state.Machine.Request<PlayerHurt>();
		return true;
	}
}
