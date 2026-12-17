using Godot;

/// <summary>
/// Guardián: torreta fija que defiende un punto. Gira despacio, así que moverse alrededor de él
/// lo deja atrás; dispara ráfagas de cinco con aviso.
/// </summary>
public partial class Guardian : Enemy
{
	[Export] public float TurnSpeed { get; set; } = 70.0f;
	[Export] public int BoltDamage { get; set; } = 8;

	public Guardian()
	{
		RobotId = "guardian";
		MaxHealth = 85;
		Speed = 0.0f;
		ChaseSpeed = 0.0f;
		AttackRange = 24.0f;
		SightRange = 24.0f;
		LoseRange = 30.0f;
		ViewHalfAngle = 180.0f;
		KnockbackResistance = 1.0f;
		Stationary = true;
		ScrapDrop = 10;
		HealthDropChance = 0.4f;
		BodyRadius = 1.4f;
	}

	public override void _Ready()
	{
		base._Ready();
		Rig.TorsoTurnSpeed = TurnSpeed;
	}

	protected override void AddStates(StateMachine<Enemy> machine) => machine.Add(new TurretState());

	public override void StartAttack() => Machine.Request<TurretState>();

	private sealed class TurretState : State<Enemy>
	{
		private double _cooldown;
		private int _shots;
		private double _between;

		public override void Enter() => _cooldown = 0.8;

		public override void Update(double delta)
		{
			var e = (Guardian)Owner;
			e.Stop((float)delta);
			e.FaceTowards(e.LastKnown);
			if (!e.CanSee && e.SinceSeen > 2.0)
			{
				Go<EnemyChase>();
				return;
			}
			if (_shots > 0)
			{
				_between -= delta;
				if (_between <= 0.0)
				{
					_between = 0.12;
					_shots--;
					// Dispara hacia donde apunta el torso, no al jugador: girar a su alrededor funciona.
					Vector3 dir = e.Rig.AimDirection;
					var bolt = new Projectile
					{
						Velocity = dir * 28.0f,
						Damage = e.BoltDamage,
						FromPlayer = false,
						Shooter = e,
						Lifetime = 1.3f,
						Tint = new Color(1.0f, 0.85f, 0.2f),
						Size = new Vector3(0.25f, 0.25f, 1.1f),
					};
					e.GetParent().AddChild(bolt);
					bolt.GlobalPosition = e.Rig.MuzzlePosition(0.8f, 0.45f);
					e.Rig.Recoil(0.25f);
					Events.Sound("shot_enemy", e.GlobalPosition);
				}
				return;
			}
			_cooldown -= delta;
			if (_cooldown <= 0.4 && _cooldown + delta > 0.4)
			{
				e.Rig.Flash(new Color(1.0f, 0.85f, 0.2f), 0.4);
				Events.Sound("charge", e.GlobalPosition);
			}
			if (_cooldown <= 0.0)
			{
				_cooldown = 2.4;
				_shots = 5;
				_between = 0.0;
			}
		}
	}
}
