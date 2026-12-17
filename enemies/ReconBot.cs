using Godot;

/// <summary>
/// Explorador: rápido y frágil. Ataca embistiendo: se agacha (aviso), sale disparado en línea recta
/// y queda expuesto un momento al terminar. Esquivar en el último instante es la respuesta.
/// </summary>
public partial class ReconBot : Enemy
{
	[Export] public int LungeDamage { get; set; } = 16;
	[Export] public float LungeSpeed { get; set; } = 27.0f;

	public ReconBot()
	{
		RobotId = "recon";
		MaxHealth = 34;
		Speed = 6.5f;
		ChaseSpeed = 10.5f;
		AttackRange = 8.0f;
		ScrapDrop = 5;
		BodyRadius = 1.0f;
	}

	protected override void AddStates(StateMachine<Enemy> machine) => machine.Add(new LungeState());

	public override void StartAttack() => Machine.Request<LungeState>();

	/// <summary>Aviso (0.45 s) → embestida (0.3 s) → recuperación (0.6 s), en un solo estado con fases.</summary>
	private sealed class LungeState : State<Enemy>
	{
		private Vector3 _dir;
		private bool _hitDone;
		private bool _launched;

		public override void Enter()
		{
			Enemy e = Owner;
			_dir = Flat(e.Target.GlobalPosition - e.GlobalPosition).Normalized();
			_hitDone = false;
			_launched = false;
			e.Rig.Flash(new Color(1.0f, 0.55f, 0.1f), 0.45);
			Events.Sound("windup", e.GlobalPosition);
		}

		public override void Update(double delta)
		{
			var e = (ReconBot)Owner;
			float dt = (float)delta;
			double t = TimeInState;
			if (t < 0.45)
			{
				// Aviso: frena y sigue apuntando, pero cada vez más despacio.
				e.Stop(dt);
				Vector3 to = Flat(e.Target.GlobalPosition - e.GlobalPosition);
				if (to.LengthSquared() > 0.1f)
					_dir = _dir.Slerp(to.Normalized(), dt * 4.0f).Normalized();
				e.Rig.AimYaw = Combat.YawOf(_dir);
				e.Rig.Heading = e.Rig.AimYaw;
			}
			else if (t < 0.75)
			{
				if (!_launched)
				{
					_launched = true;
					Events.Sound("lunge", e.GlobalPosition);
				}
				e.Velocity = _dir * e.LungeSpeed;
				if (!_hitDone && e.Target.IsAlive && Flat(e.Target.GlobalPosition - e.GlobalPosition).Length() < e.BodyRadius + 1.8f)
				{
					_hitDone = true;
					e.Target.TakeHit(new HitInfo { Damage = e.LungeDamage, Direction = _dir, Knockback = 16.0f, Point = e.Target.GlobalPosition, Source = e });
				}
				if (t > 0.5 && _hitDone)
					e.Velocity *= 0.5f;
			}
			else if (t < 1.35)
			{
				e.Steer(Vector3.Zero, dt, 25.0f);
			}
			else
			{
				Go<EnemyChase>();
			}
		}

		public override bool OnEvent(string name, object data) => false; // Los golpes no interrumpen la embestida.
	}
}
