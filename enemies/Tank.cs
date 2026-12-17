using Godot;

/// <summary>
/// Tanque cuadrúpedo: lento y blindado. Bombardea desde lejos con obuses parabólicos: primero marca
/// el suelo donde caerá (aviso de 1,1 s) y luego dispara. Los obuses se pueden derribar a tiros.
/// Si el jugador se le acerca demasiado, pisotea el suelo.
/// </summary>
public partial class Tank : Enemy
{
	[Export] public int ShellDamage { get; set; } = 24;
	[Export] public float BlastRadius { get; set; } = 4.5f;

	public Tank()
	{
		RobotId = "tank";
		MaxHealth = 120;
		Speed = 3.2f;
		ChaseSpeed = 4.2f;
		AttackRange = 32.0f;
		SightRange = 32.0f;
		LoseRange = 44.0f;
		KnockbackResistance = 0.85f;
		ScrapDrop = 16;
		HealthDropChance = 0.5f;
		BodyRadius = 1.9f;
	}

	protected override void AddStates(StateMachine<Enemy> machine) => machine.Add(new BombardState()).Add(new StompState());

	public override void StartAttack()
	{
		if (DistanceToTarget < 7.0f)
			Machine.Request<StompState>();
		else
			Machine.Request<BombardState>();
	}

	private void FireShell(Vector3 target)
	{
		Vector3 from = Rig.MuzzlePosition(0.6f, 0.75f);
		const float flightTime = 1.1f;
		const float gravity = 30.0f;
		Vector3 delta = target - from;
		// Velocidad para llegar al objetivo en flightTime con esa gravedad.
		var velocity = new Vector3(delta.X / flightTime, (delta.Y + 0.5f * gravity * flightTime * flightTime) / flightTime, delta.Z / flightTime);
		var shell = new Projectile
		{
			Velocity = velocity,
			Gravity = gravity,
			Damage = ShellDamage,
			BlastRadius = BlastRadius,
			FromPlayer = false,
			Shootable = true,
			Shooter = this,
			Lifetime = 3.0f,
			Tint = new Color(1.0f, 0.55f, 0.15f),
			Size = new Vector3(0.6f, 0.6f, 0.9f),
		};
		GetParent().AddChild(shell);
		shell.GlobalPosition = from;
		Rig.Recoil(1.0f);
		Events.Sound("mortar", from);
		Events.Shake(0.12f);
	}

	private sealed class BombardState : State<Enemy>
	{
		private double _cooldown;
		private GroundMarker _marker;
		private Vector3 _aim;

		public override void Enter() => _cooldown = 0.6;

		public override void Update(double delta)
		{
			var e = (Tank)Owner;
			e.Stop((float)delta);
			e.FaceTowards(e.LastKnown);
			e.Rig.Heading = e.Rig.AimYaw;
			if (_marker != null)
			{
				if (!IsInstanceValid(_marker) || _marker.IsQueuedForDeletion())
					_marker = null;
				return;
			}
			_cooldown -= delta;
			if (_cooldown > 0.0)
				return;
			if (!e.CanSee && e.SinceSeen > 2.0)
			{
				Go<EnemyChase>();
				return;
			}
			if (e.DistanceToTarget < 7.0f)
			{
				Go<StompState>();
				return;
			}
			// Apunta un poco por delante de hacia donde se mueve el jugador.
			_aim = e.Target.GlobalPosition + Flat(e.Target.Velocity) * 0.6f;
			_marker = GroundMarker.Spawn(e, _aim, e.BlastRadius, 1.1f);
			Events.Sound("lock", _aim);
			e.FireShell(_aim);
			_cooldown = GD.RandRange(2.2, 3.0);
		}

		public override void Exit()
		{
			if (_marker != null && IsInstanceValid(_marker))
				_marker.QueueFree();
			_marker = null;
		}
	}

	/// <summary>Pisotón: aviso de 0,6 s y onda expansiva alrededor.</summary>
	private sealed class StompState : State<Enemy>
	{
		private bool _done;

		public override void Enter()
		{
			_done = false;
			GroundMarker.Spawn(Owner, Owner.GlobalPosition, 6.5f, 0.6f);
			Owner.Rig.Flash(new Color(1.0f, 0.5f, 0.1f), 0.6);
			Events.Sound("windup", Owner.GlobalPosition);
		}

		public override void Update(double delta)
		{
			Enemy e = Owner;
			e.Stop((float)delta);
			if (!_done && TimeInState >= 0.6)
			{
				_done = true;
				Combat.Blast(e, e.GlobalPosition, 6.5f, 18, Layers.Player | Layers.Destructibles, false, 22.0f);
				Events.Explosion(e.GlobalPosition, 0.7f, "ground");
				Events.Shake(0.5f);
			}
			if (TimeInState >= 1.4)
				Go<EnemyChase>();
		}
	}
}
