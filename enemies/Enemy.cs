using Godot;

/// <summary>
/// Base de todos los robots enemigos. Organizada en capas, como recomienda la IA de juegos:
/// percibir (sensor → pizarra) → decidir (máquina de estados) → ruta (NavigationAgent3D) → mover → animar (RobotRig).
/// Los estados comunes están en EnemyStates.cs; cada tipo añade su estado de ataque.
/// Las salidas compartidas (desactivado durante diálogos, muerto) se declaran una vez con AddGlobal.
/// </summary>
public abstract partial class Enemy : CharacterBody3D, IDamageable
{
	[Export] public string RobotId { get; set; } = "recon";
	[Export] public int MaxHealth { get; set; } = 40;
	[Export] public float Speed { get; set; } = 6.0f;
	[Export] public float ChaseSpeed { get; set; } = 8.0f;
	[Export] public float SightRange { get; set; } = 26.0f;
	[Export] public float LoseRange { get; set; } = 38.0f;
	[Export] public float ViewHalfAngle { get; set; } = 75.0f;
	[Export] public float AttackRange { get; set; } = 6.0f;
	[Export] public float KnockbackResistance { get; set; } = 0.0f;
	[Export] public int ScrapDrop { get; set; } = 6;
	[Export] public float HealthDropChance { get; set; } = 0.2f;
	[Export] public float BodyRadius { get; set; } = 1.2f;
	/// <summary>Si está, patrulla entre los Marker3D hijos de este nodo.</summary>
	[Export] public NodePath PatrolPath { get; set; } = "";
	/// <summary>Grupo de oleada o de zona (para saber cuándo se ha limpiado).</summary>
	[Export] public string Squad { get; set; } = "";
	/// <summary>Torretas: no se desplazan, solo giran.</summary>
	[Export] public bool Stationary { get; set; }

	public RobotRig Rig { get; private set; }
	public NavigationAgent3D Agent { get; private set; }
	public Health Health { get; private set; }
	public StateMachine<Enemy> Machine { get; private set; }
	public Label3D StateLabel { get; private set; }

	// --- Pizarra: hechos que escribe el sensor y leen los estados ---
	public Player Target { get; private set; }
	public bool CanSee { get; private set; }
	public Vector3 LastKnown { get; set; }
	public double SinceSeen { get; private set; } = 999.0;
	public float Awareness { get; set; }
	public Vector3? HeardAt { get; set; }
	public Vector3 Home { get; private set; }
	public Vector3[] PatrolPoints { get; private set; } = System.Array.Empty<Vector3>();
	public int PatrolIndex { get; set; }
	public HitInfo LastHit { get; private set; }
	public float StunLeft { get; set; }

	public bool IsAlive => !Health.IsDead;
	public float DistanceToTarget => Target == null ? float.MaxValue : Flat(Target.GlobalPosition - GlobalPosition).Length();

	private const float SensorInterval = 0.15f;
	private float _sensorTimer;
	private Vector3 _knockback;
	private double _repathTimer;
	private Vector3 _pathGoal = new(float.MaxValue, 0, 0);
	private static bool _showStates;
	private static ulong _toggleFrame;

	public override void _Ready()
	{
		AddToGroup("enemies");
		if (Squad != "")
			AddToGroup("squad_" + Squad);
		MotionMode = MotionModeEnum.Floating;
		CollisionLayer = Layers.Enemies;
		CollisionMask = Layers.World | Layers.Player | Layers.Enemies | Layers.Destructibles;
		Home = GlobalPosition;
		_sensorTimer = GD.Randf() * SensorInterval; // Fase aleatoria: no todos miran en el mismo fotograma.

		Rig = new RobotRig { Name = "Rig", RobotId = RobotId };
		AddChild(Rig);
		var shape = new CollisionShape3D
		{
			Shape = new CylinderShape3D { Radius = BodyRadius, Height = Rig.Height },
			Position = new Vector3(0, Rig.Height / 2.0f, 0),
		};
		AddChild(shape);
		Agent = new NavigationAgent3D
		{
			Radius = BodyRadius,
			PathDesiredDistance = 1.0f,
			TargetDesiredDistance = 1.2f,
			PathMaxDistance = 4.0f,
		};
		AddChild(Agent);
		StateLabel = new Label3D
		{
			Position = new Vector3(0, Rig.Height + 1.0f, 0),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FontSize = 64,
			OutlineSize = 16,
			PixelSize = 0.012f,
			NoDepthTest = true,
			Visible = _showStates,
		};
		AddChild(StateLabel);

		Health = new Health(MaxHealth);
		Rig.SnapTo(Rotation.Y, Rotation.Y);
		Rotation = Vector3.Zero;
		if (PatrolPath != null && !PatrolPath.IsEmpty && GetNodeOrNull(PatrolPath) is Node path)
		{
			var points = new System.Collections.Generic.List<Vector3>();
			foreach (Node child in path.GetChildren())
				if (child is Node3D marker)
					points.Add(marker.GlobalPosition);
			PatrolPoints = points.ToArray();
		}

		Machine = new StateMachine<Enemy>(this, Name)
			.Add(new EnemyIdle())
			.Add(new EnemyPatrol())
			.Add(new EnemyAlert())
			.Add(new EnemyChase())
			.Add(new EnemySearch())
			.Add(new EnemyStunned())
			.Add(new EnemyDead())
			.Add(new EnemyFrozen());
		AddStates(Machine);
		Machine.AddGlobal<EnemyFrozen>(() => FreezesDuringDialogue && IsAlive && GameFlow.Instance != null && !GameFlow.Instance.CanPlayerAct
			&& GameFlow.Instance.CurrentState != "PausedState");
		Machine.Changed += (_, next) => StateLabel.Text = next.Name.Replace("Enemy", "").Replace("State", "");
		StartMachine();

		Events.Bus.NoiseMade += OnNoise;
	}

	/// <summary>Estado inicial: patrulla si tiene ruta; si no, vigila. El jefe empieza dormido.</summary>
	protected virtual void StartMachine()
	{
		if (PatrolPoints.Length > 0)
			Machine.Start<EnemyPatrol>();
		else
			Machine.Start<EnemyIdle>();
	}

	public override void _ExitTree() => Events.Bus.NoiseMade -= OnNoise;

	/// <summary>Cada tipo registra aquí su estado de ataque (y los que necesite).</summary>
	protected abstract void AddStates(StateMachine<Enemy> machine);

	/// <summary>Estado al que pasa la persecución cuando el objetivo está a tiro.</summary>
	public abstract void StartAttack();

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		if (Input.IsActionJustPressed("debug_states"))
			ToggleStateLabels();
		if (IsAlive)
			Sense(dt);
		_knockback = _knockback.MoveToward(Vector3.Zero, 40.0f * dt);
		Machine.Update(delta);
		if (!IsAlive)
			return;
		Velocity += _knockback;
		MoveAndSlide();
		Velocity -= _knockback;
		if (Mathf.Abs(GlobalPosition.Y) > 0.001f)
			GlobalPosition = new Vector3(GlobalPosition.X, 0.0f, GlobalPosition.Z);
		Rig.Stride = Mathf.Clamp(Flat(Velocity).Length() / Mathf.Max(Speed, 0.1f), 0.0f, 1.0f);
	}

	// --- Percepción ---

	private void Sense(float dt)
	{
		SinceSeen += dt;
		_sensorTimer -= dt;
		if (_sensorTimer > 0.0f)
			return;
		_sensorTimer = SensorInterval;
		Target ??= GetTree().GetFirstNodeInGroup("player") as Player;
		CanSee = Target != null && Target.IsAlive && LookFor(Target);
		if (CanSee)
		{
			LastKnown = Target.GlobalPosition;
			SinceSeen = 0.0;
			// Conciencia gradual: más rápida cuanto más cerca, para que el jugador tenga tiempo de reaccionar.
			float closeness = 1.0f - Mathf.Clamp(DistanceToTarget / SightRange, 0.0f, 1.0f);
			Awareness = Mathf.Min(Awareness + SensorInterval * (1.2f + closeness * 4.0f), 1.0f);
		}
		else
		{
			Awareness = Mathf.Max(Awareness - SensorInterval * 0.25f, 0.0f);
		}
	}

	/// <summary>De barato a caro: distancia, cono de visión y, solo si pasa, un rayo.</summary>
	private bool LookFor(Node3D target)
	{
		Vector3 to = Flat(target.GlobalPosition - GlobalPosition);
		float range = Awareness >= 1.0f ? LoseRange : SightRange;
		if (to.LengthSquared() > range * range)
			return false;
		// Muy cerca se le "siente" aunque esté a la espalda.
		bool close = to.Length() < 6.0f;
		if (!close && Awareness < 1.0f)
		{
			Vector3 forward = Combat.DirOf(Rig.AimYaw);
			if (forward.Dot(to.Normalized()) < Mathf.Cos(Mathf.DegToRad(ViewHalfAngle)))
				return false;
		}
		Vector3 eye = GlobalPosition + Vector3.Up * Rig.Height * 0.75f;
		foreach (float h in new[] { 3.2f, 1.6f })
		{
			var query = PhysicsRayQueryParameters3D.Create(eye, target.GlobalPosition + Vector3.Up * h, Layers.World | Layers.Player);
			query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
			var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
			if (hit.Count == 0 || hit["collider"].AsGodotObject() == target)
				return true;
		}
		return false;
	}

	private void OnNoise(Vector3 at, float radius)
	{
		if (!IsAlive || Flat(at - GlobalPosition).Length() > radius)
			return;
		HeardAt = at;
		Machine.Send("heard", at);
	}

	// --- Movimiento ---

	/// <summary>Avanza hacia un punto por la malla de navegación. Recalcula la ruta solo si el destino
	/// se ha movido o cada medio segundo, no en cada fotograma.</summary>
	public void MoveTo(Vector3 goal, float speed, float delta)
	{
		_repathTimer -= delta;
		if (_repathTimer <= 0.0 || goal.DistanceSquaredTo(_pathGoal) > 2.0f)
		{
			Agent.TargetPosition = goal;
			_pathGoal = goal;
			_repathTimer = 0.5;
		}
		Vector3 next = Agent.IsNavigationFinished() ? goal : Agent.GetNextPathPosition();
		Vector3 dir = Flat(next - GlobalPosition);
		if (dir.LengthSquared() < 0.04f)
			dir = Flat(goal - GlobalPosition);
		dir = dir.LengthSquared() > 0.01f ? dir.Normalized() : Vector3.Zero;
		Steer(dir * speed, delta, 30.0f);
		if (dir != Vector3.Zero)
			Rig.Heading = Combat.YawOf(dir);
	}

	public void Steer(Vector3 desired, float delta, float accel)
	{
		Vector3 v = Velocity.MoveToward(desired, accel * delta);
		v.Y = 0.0f;
		Velocity = v;
	}

	public void Stop(float delta) => Steer(Vector3.Zero, delta, 40.0f);

	public void FaceTowards(Vector3 point)
	{
		Vector3 dir = Flat(point - GlobalPosition);
		if (dir.LengthSquared() < 0.01f)
			return;
		Rig.AimYaw = Combat.YawOf(dir);
	}

	public void FaceMovement()
	{
		Vector3 v = Flat(Velocity);
		if (v.LengthSquared() > 0.5f)
			Rig.AimYaw = Combat.YawOf(v);
	}

	public bool Reached(Vector3 point, float radius = 1.5f) => Flat(point - GlobalPosition).Length() <= radius;

	public static Vector3 Flat(Vector3 v) => new(v.X, 0.0f, v.Z);

	// --- Daño ---

	public virtual void TakeHit(HitInfo hit)
	{
		if (!IsAlive)
			return;
		LastHit = hit;
		int damage = ModifyDamage(hit);
		Rig.Flash(hit.Stun >= 1.0f ? new Color(0.4f, 0.9f, 1.0f) : Colors.White, 0.1, HitFlashStrength);
		_knockback = hit.Direction * hit.Knockback * (1.0f - KnockbackResistance);
		Events.Bus.EmitSignal(Events.SignalName.DamageDealt, this, damage, hit.Point);
		Events.Sound(damage > 0 ? "enemy_hit" : "deflect", hit.Point);
		if (hit.FromPlayer && Target == null)
			Target = hit.Source as Player;
		if (hit.FromPlayer && hit.Source != null)
		{
			// Si le disparan, sabe de dónde viene el disparo.
			LastKnown = hit.Source.GlobalPosition;
			Awareness = 1.0f;
		}
		if (Health.Damage(damage))
		{
			OnKilled();
			return;
		}
		if (hit.Stun >= 1.0f)
		{
			StunLeft = hit.Stun;
			Machine.Force<EnemyStunned>();
			return;
		}
		Machine.Send("hit", hit);
	}

	/// <summary>Vida a cero. Los enemigos normales pasan a Muerto; el jefe, a Derrotado.</summary>
	protected virtual void OnKilled() => Machine.Force<EnemyDead>();

	/// <summary>Si se queda quieto durante diálogos y finales (el jefe lo gestiona en sus propios estados).</summary>
	protected virtual bool FreezesDuringDialogue => true;

	/// <summary>Intensidad del destello al recibir un disparo (el jefe destella menos).</summary>
	protected virtual float HitFlashStrength => 0.6f;

	/// <summary>Al quedar aturdido (los que tienen ataques en curso los cancelan aquí).</summary>
	public virtual void OnStunned() { }

	/// <summary>Un símbolo que salta sobre la cabeza ("!" al verte, "?" al buscar).</summary>
	public void Emote(string text, Color color)
	{
		var label = new Label3D
		{
			Text = text,
			Modulate = color,
			FontSize = 160,
			OutlineSize = 24,
			PixelSize = 0.01f,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			Position = new Vector3(0, Rig.Height + 1.4f, 0),
			Scale = Vector3.One * 0.2f,
		};
		AddChild(label);
		Tween tween = label.CreateTween();
		tween.TweenProperty(label, "scale", Vector3.One, 0.15).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tween.TweenInterval(0.6);
		tween.TweenProperty(label, "modulate:a", 0.0f, 0.3);
		tween.TweenCallback(Callable.From(label.QueueFree));
	}

	/// <summary>Los blindados (escudo frontal, jefe) cambian el daño aquí.</summary>
	protected virtual int ModifyDamage(HitInfo hit) => hit.Damage;

	/// <summary>Lo que pasa al morir: restos, explosión, chatarra y aviso al bus.</summary>
	public virtual void Die()
	{
		Vector3 push = LastHit != null ? LastHit.Direction * 7.0f : Vector3.Zero;
		Rig.Shatter(push, 120 + (int)(Rig.Height * 20));
		Events.Explosion(GlobalPosition + Vector3.Up * Rig.Height * 0.4f, Mathf.Clamp(Rig.Height / 4.5f, 0.6f, 1.6f), "ground");
		Events.Shake(0.25f + Rig.Height * 0.04f);
		Events.HitStop(0.045f);
		Events.Noise(GlobalPosition, 16.0f);
		Pickup.DropScrap(this, GlobalPosition, ScrapDrop);
		if (GD.Randf() < HealthDropChance)
			Pickup.Spawn(this, GlobalPosition, PickupKind.Repair);
		GameState.Instance.CountKill();
		Events.Bus.EmitSignal(Events.SignalName.EnemyKilled, this, RobotId, GlobalPosition);
		CollisionLayer = 0;
		CollisionMask = 0;
		Velocity = Vector3.Zero;
		GetTree().CreateTimer(0.1).Timeout += QueueFree;
	}

	// --- Depuración (F3): nombre del estado sobre cada robot ---

	private void ToggleStateLabels()
	{
		// Todos los enemigos ven la misma pulsación: solo el primero de cada fotograma la aplica.
		if (_toggleFrame == Engine.GetPhysicsFrames())
			return;
		_toggleFrame = Engine.GetPhysicsFrames();
		_showStates = !_showStates;
		foreach (Node n in GetTree().GetNodesInGroup("enemies"))
			if (n is Enemy e)
				e.StateLabel.Visible = _showStates;
	}
}
