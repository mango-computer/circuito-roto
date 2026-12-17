using Godot;

// Estados comunes a todos los enemigos. Las transiciones viven dentro de cada estado y usan
// histéresis (ver a 26 m, perder a 38 m) y tiempos mínimos para que no parpadeen.

/// <summary>De guardia: mira a su alrededor. Si algo le llama la atención, se gira hacia allí.</summary>
public sealed class EnemyIdle : State<Enemy>
{
	private double _lookTimer;

	public override void Enter() => _lookTimer = GD.RandRange(1.5, 3.0);

	public override void Update(double delta)
	{
		Enemy e = Owner;
		e.Stop((float)delta);
		_lookTimer -= delta;
		if (_lookTimer <= 0.0)
		{
			_lookTimer = GD.RandRange(2.0, 4.0);
			e.Rig.AimYaw += (float)GD.RandRange(-1.4, 1.4);
			e.Rig.Heading = e.Rig.AimYaw;
		}
		EnemyShared.Watch(this);
	}

	public override bool OnEvent(string name, object data) => EnemyShared.OnCalm(this, name, data);
}

/// <summary>Patrulla entre los puntos de su ruta, con una pausa en cada uno.</summary>
public sealed class EnemyPatrol : State<Enemy>
{
	private double _wait;

	public override void Update(double delta)
	{
		Enemy e = Owner;
		float dt = (float)delta;
		if (e.PatrolPoints.Length == 0)
		{
			Go<EnemyIdle>();
			return;
		}
		Vector3 point = e.PatrolPoints[e.PatrolIndex % e.PatrolPoints.Length];
		if (_wait > 0.0)
		{
			_wait -= delta;
			e.Stop(dt);
		}
		else if (e.Reached(point, 1.5f))
		{
			e.PatrolIndex++;
			_wait = 1.0;
		}
		else
		{
			e.MoveTo(point, e.Speed * 0.6f, dt);
			e.FaceMovement();
		}
		EnemyShared.Watch(this);
	}

	public override bool OnEvent(string name, object data) => EnemyShared.OnCalm(this, name, data);
}

/// <summary>¡Lo ha visto! Se para, lo encara y avisa a los cercanos antes de perseguir.
/// Ese medio segundo es el margen del jugador para reaccionar.</summary>
public sealed class EnemyAlert : State<Enemy>
{
	public override void Enter()
	{
		Enemy e = Owner;
		e.Emote("!", new Color(1.0f, 0.35f, 0.2f));
		Events.Sound("alert", e.GlobalPosition);
		Events.Noise(e.GlobalPosition, 14.0f); // Los compañeros cercanos lo oyen.
	}

	public override void Update(double delta)
	{
		Enemy e = Owner;
		e.Stop((float)delta);
		e.FaceTowards(e.LastKnown);
		e.Rig.Heading = e.Rig.AimYaw;
		if (TimeInState >= 0.45)
			Go<EnemyChase>();
	}
}

/// <summary>Persigue la última posición conocida; si lo tiene a tiro, ataca.</summary>
public sealed class EnemyChase : State<Enemy>
{
	public override void Update(double delta)
	{
		Enemy e = Owner;
		float dt = (float)delta;
		if (e.CanSee && e.DistanceToTarget <= e.AttackRange && TimeInState >= 0.25)
		{
			e.StartAttack();
			return;
		}
		if (e.Stationary)
		{
			e.Stop(dt);
			e.FaceTowards(e.LastKnown);
		}
		else
		{
			e.MoveTo(e.LastKnown, e.ChaseSpeed, dt);
			if (e.CanSee)
				e.FaceTowards(e.Target.GlobalPosition);
			else
				e.FaceMovement();
		}
		bool lost = !e.CanSee && (e.SinceSeen > 6.0 || (e.SinceSeen > 0.6 && e.Reached(e.LastKnown, 2.5f)));
		if (lost)
		{
			e.HeardAt = e.LastKnown;
			Go<EnemySearch>();
		}
	}
}

/// <summary>Va a donde lo vio u oyó por última vez y mira a su alrededor. Si no hay nada, vuelve.</summary>
public sealed class EnemySearch : State<Enemy>
{
	private double _lookAround;

	public override void Enter()
	{
		Owner.Emote("?", new Color(1.0f, 0.85f, 0.3f));
		_lookAround = 0.0;
	}

	public override void Update(double delta)
	{
		Enemy e = Owner;
		float dt = (float)delta;
		if (e.CanSee && e.Awareness >= 0.6f)
		{
			e.Awareness = 1.0f;
			Go<EnemyChase>();
			return;
		}
		Vector3 point = e.HeardAt ?? e.LastKnown;
		if (!e.Stationary && !e.Reached(point, 2.0f) && TimeInState < 8.0)
		{
			e.MoveTo(point, e.Speed, dt);
			e.FaceMovement();
			return;
		}
		e.Stop(dt);
		_lookAround += delta;
		e.Rig.AimYaw += dt * 1.6f;
		if (_lookAround >= 3.5)
		{
			e.HeardAt = null;
			e.Awareness = 0.0f;
			if (e.PatrolPoints.Length > 0)
				Go<EnemyPatrol>();
			else
				Go<EnemyIdle>();
		}
	}

	public override bool OnEvent(string name, object data)
	{
		if (name != "heard" && name != "hit")
			return false;
		if (name == "hit")
		{
			Go<EnemyChase>();
			return true;
		}
		Owner.HeardAt = (Vector3)data;
		_lookAround = 0.0;
		return true;
	}
}

/// <summary>Aturdido por el pulso: luces apagadas y chispas. No se mueve ni ataca.</summary>
public sealed class EnemyStunned : State<Enemy>
{
	private double _sparkTimer;

	public override void Enter()
	{
		Owner.Rig.SetGlow(0.05f);
		Owner.Emote("~", new Color(0.4f, 0.9f, 1.0f));
		Owner.OnStunned();
	}

	public override void Update(double delta)
	{
		Enemy e = Owner;
		e.Stop((float)delta);
		e.StunLeft -= (float)delta;
		_sparkTimer -= delta;
		if (_sparkTimer <= 0.0)
		{
			_sparkTimer = 0.25;
			Vector3 at = e.GlobalPosition + new Vector3((float)GD.RandRange(-1, 1), e.Rig.Height * 0.7f, (float)GD.RandRange(-1, 1));
			Events.Sparks(at, Vector3.Up, new Color(0.4f, 0.9f, 1.0f));
		}
		if (e.StunLeft <= 0.0f)
		{
			e.Awareness = 1.0f;
			Go<EnemyChase>();
		}
	}

	public override void Exit() => Owner.Rig.SetGlow(1.0f);
}

/// <summary>Destruido.</summary>
public sealed class EnemyDead : State<Enemy>
{
	public override void Enter() => Owner.Die();
}

/// <summary>Quieto mientras el jugador no puede actuar (diálogos, final).</summary>
public sealed class EnemyFrozen : State<Enemy>
{
	public override void Update(double delta)
	{
		Owner.Stop((float)delta);
		if (GameFlow.Instance == null || GameFlow.Instance.CanPlayerAct)
		{
			if (Owner.Awareness >= 1.0f)
				Go<EnemyChase>();
			else if (Owner.PatrolPoints.Length > 0)
				Go<EnemyPatrol>();
			else
				Go<EnemyIdle>();
		}
	}
}

internal static class EnemyShared
{
	/// <summary>Estados tranquilos: si la conciencia se llena, alerta; si sube, mira hacia allí.</summary>
	public static void Watch(State<Enemy> state)
	{
		Enemy e = state.Owner;
		if (e.Awareness >= 1.0f)
			state.Machine.Request<EnemyAlert>();
		else if (e.Awareness > 0.3f)
			e.FaceTowards(e.LastKnown);
	}

	/// <summary>Un ruido o un golpe saca de la calma.</summary>
	public static bool OnCalm(State<Enemy> state, string name, object data)
	{
		Enemy e = state.Owner;
		switch (name)
		{
			case "heard":
				state.Machine.Request<EnemySearch>();
				return true;
			case "hit":
				e.Awareness = 1.0f;
				state.Machine.Request<EnemyAlert>();
				return true;
		}
		return false;
	}
}
