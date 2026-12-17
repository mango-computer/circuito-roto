using Godot;

/// <summary>
/// Luchador blindado: su escudo frontal desvía casi todo el daño. Golpea el suelo delante de él
/// (aviso de 0,7 s) y queda expuesto un segundo después del golpe. Flanquéalo, espera su error
/// o apágale el escudo con el pulso.
/// </summary>
public partial class Fighter : Enemy
{
	[Export] public int SlamDamage { get; set; } = 24;
	[Export] public float FrontArmor { get; set; } = 0.85f;

	private bool _exposed;

	public Fighter()
	{
		RobotId = "fighter";
		MaxHealth = 95;
		Speed = 5.0f;
		ChaseSpeed = 7.2f;
		AttackRange = 6.5f;
		KnockbackResistance = 0.7f;
		ScrapDrop = 12;
		HealthDropChance = 0.35f;
		BodyRadius = 1.3f;
	}

	protected override void AddStates(StateMachine<Enemy> machine) => machine.Add(new SlamState());

	public override void StartAttack() => Machine.Request<SlamState>();

	protected override int ModifyDamage(HitInfo hit)
	{
		if (_exposed || hit.Explosive || Machine.Is<EnemyStunned>())
			return hit.Damage;
		Vector3 forward = Combat.DirOf(Rig.AimYaw);
		// El golpe viene de delante si va en sentido contrario a donde mira.
		bool frontal = forward.Dot(-hit.Direction) > 0.35f;
		if (!frontal)
			return Mathf.RoundToInt(hit.Damage * 1.25f);
		Events.Sparks(hit.Point, -hit.Direction, new Color(1.0f, 0.9f, 0.5f));
		return Mathf.RoundToInt(hit.Damage * (1.0f - FrontArmor));
	}

	private sealed class SlamState : State<Enemy>
	{
		private bool _slammed;
		private Vector3 _center;

		public override void Enter()
		{
			Enemy e = Owner;
			_slammed = false;
			e.FaceTowards(e.Target.GlobalPosition);
			e.Rig.Heading = e.Rig.AimYaw;
			_center = e.GlobalPosition + Combat.DirOf(e.Rig.AimYaw) * 3.5f;
			GroundMarker.Spawn(e, _center, 4.5f, 0.7f);
			e.Rig.Flash(new Color(1.0f, 0.5f, 0.1f), 0.7);
			Events.Sound("windup", e.GlobalPosition);
		}

		public override void Update(double delta)
		{
			var e = (Fighter)Owner;
			e.Stop((float)delta);
			if (!_slammed && TimeInState >= 0.7)
			{
				_slammed = true;
				e._exposed = true;
				e.Rig.Recoil(1.0f);
				Combat.Blast(e, _center, 4.5f, e.SlamDamage, Layers.Player | Layers.Destructibles, false, 20.0f);
				Events.Explosion(_center, 0.6f, "ground");
				Events.Shake(0.45f);
				Events.Sound("slam", _center);
			}
			if (TimeInState >= 1.8)
				Go<EnemyChase>();
		}

		public override void Exit() => ((Fighter)Owner)._exposed = false;
	}
}
