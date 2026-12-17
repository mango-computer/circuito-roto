using Godot;

/// <summary>
/// Aracnodroide: mantiene la distancia moviéndose de lado y dispara ráfagas de tres. Antes de cada
/// ráfaga sus luces se encienden (aviso). Se le gana acercándose o cortando la línea de tiro.
/// </summary>
public partial class Spider : Enemy
{
	[Export] public float PreferredDistance { get; set; } = 13.0f;
	[Export] public int BoltDamage { get; set; } = 10;

	public Spider()
	{
		RobotId = "spider";
		MaxHealth = 44;
		Speed = 6.0f;
		ChaseSpeed = 7.5f;
		AttackRange = 19.0f;
		ScrapDrop = 7;
		BodyRadius = 1.3f;
	}

	protected override void AddStates(StateMachine<Enemy> machine) => machine.Add(new StrafeState());

	public override void StartAttack() => Machine.Request<StrafeState>();

	public void FireBolt(Vector3 dir)
	{
		var bolt = new Projectile
		{
			Velocity = dir * 24.0f,
			Damage = BoltDamage,
			FromPlayer = false,
			Shooter = this,
			Lifetime = 1.6f,
			Knockback = 5.0f,
			Tint = new Color(1.0f, 0.3f, 0.2f),
			Size = new Vector3(0.3f, 0.3f, 1.0f),
		};
		GetParent().AddChild(bolt);
		bolt.GlobalPosition = Rig.MuzzlePosition(0.7f, 0.4f);
		Rig.Recoil(0.3f);
		Events.Sound("shot_enemy", GlobalPosition);
	}

	private sealed class StrafeState : State<Enemy>
	{
		private double _fireTimer;
		private int _shotsLeft;
		private double _burstTimer;
		private float _side = 1.0f;
		private double _sideTimer;

		public override void Enter()
		{
			_fireTimer = 0.9;
			_shotsLeft = 0;
			_side = GD.Randf() < 0.5f ? 1.0f : -1.0f;
			_sideTimer = GD.RandRange(1.5, 2.5);
		}

		public override void Update(double delta)
		{
			var e = (Spider)Owner;
			float dt = (float)delta;
			if (!e.CanSee && e.SinceSeen > 1.5)
			{
				Go<EnemyChase>();
				return;
			}
			Vector3 to = Flat(e.LastKnown - e.GlobalPosition);
			float dist = to.Length();
			Vector3 dirTo = dist > 0.01f ? to / dist : Vector3.Forward;
			_sideTimer -= delta;
			if (_sideTimer <= 0.0)
			{
				_side = -_side;
				_sideTimer = GD.RandRange(1.5, 2.8);
			}
			// Distancia preferida con margen (histéresis) y movimiento lateral.
			float radial = dist < e.PreferredDistance - 2.0f ? -1.0f : dist > e.PreferredDistance + 3.0f ? 1.0f : 0.0f;
			Vector3 lateral = dirTo.Cross(Vector3.Up) * _side;
			Vector3 move = (dirTo * radial + lateral * 0.8f).Normalized() * e.Speed;
			e.Steer(_shotsLeft > 0 ? move * 0.3f : move, dt, 20.0f);
			if (move.LengthSquared() > 0.1f)
				e.Rig.Heading = Combat.YawOf(move);
			e.FaceTowards(e.LastKnown);

			if (_shotsLeft > 0)
			{
				_burstTimer -= delta;
				if (_burstTimer <= 0.0)
				{
					_burstTimer = 0.14;
					_shotsLeft--;
					Vector3 aim = Flat(e.Target.GlobalPosition - e.GlobalPosition).Normalized();
					e.FireBolt(aim.Rotated(Vector3.Up, (float)GD.RandRange(-0.06, 0.06)));
				}
				return;
			}
			_fireTimer -= delta;
			if (_fireTimer <= 0.35 && _fireTimer + delta > 0.35)
			{
				e.Rig.Flash(new Color(1.0f, 0.3f, 0.2f), 0.35);
				Events.Sound("charge", e.GlobalPosition);
			}
			if (_fireTimer <= 0.0 && e.CanSee)
			{
				_fireTimer = GD.RandRange(1.6, 2.2);
				_shotsLeft = 3;
				_burstTimer = 0.0;
			}
			if (dist > e.AttackRange + 6.0f)
				Go<EnemyChase>();
		}
	}
}
