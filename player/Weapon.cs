using Godot;

/// <summary>
/// Bláster de dos cañones con calor, gobernado por su propia máquina de estados:
/// Lista → Disparando → (calor al máximo) Purgando → Lista. Enfundada mientras el jugador no puede actuar.
/// Funciona en paralelo a la máquina del jugador: se puede disparar caminando o esquivando.
/// </summary>
public partial class Weapon : Node
{
	[Export] public float BaseFireInterval { get; set; } = 0.13f;
	[Export] public float HeatPerShot { get; set; } = 6.5f;
	[Export] public float BaseMaxHeat { get; set; } = 100.0f;
	[Export] public float CoolRate { get; set; } = 55.0f;
	[Export] public float CoolDelay { get; set; } = 0.3f;
	[Export] public float VentTime { get; set; } = 1.5f;
	[Export] public float BoltSpeed { get; set; } = 52.0f;
	[Export] public int BaseDamage { get; set; } = 9;

	public Player Player { get; private set; }
	public StateMachine<Weapon> Machine { get; private set; }
	public float Heat { get; private set; }
	public bool TriggerHeld { get; set; }
	public bool IsVenting => Machine.Is<VentingState>();

	public float FireInterval => BaseFireInterval * (1.0f - 0.15f * GameState.Instance.UpgradeLevel("blaster"));
	public int Damage => BaseDamage + 3 * GameState.Instance.UpgradeLevel("blaster");
	public float MaxHeat => BaseMaxHeat + 35.0f * GameState.Instance.UpgradeLevel("coolant");

	private double _sinceShot = 10.0;
	private int _barrel;
	private float _reportedHeat = -1.0f;
	private OmniLight3D _flash;

	public override void _Ready()
	{
		Player = GetParent<Player>();
		_flash = new OmniLight3D { LightColor = new Color(0.4f, 0.85f, 1.0f), OmniRange = 7.0f, LightEnergy = 0.0f, ShadowEnabled = false };
		Player.CallDeferred(Node.MethodName.AddChild, _flash);
		Machine = new StateMachine<Weapon>(this, "arma")
			.Add(new ReadyState())
			.Add(new FiringState())
			.Add(new VentingState())
			.Add(new HolsteredState())
			.AddGlobal<HolsteredState>(() => !Player.CanAct);
		Machine.Start<ReadyState>();
	}

	public override void _PhysicsProcess(double delta)
	{
		_sinceShot += delta;
		Machine.Update(delta);
		_flash.LightEnergy = Mathf.MoveToward(_flash.LightEnergy, 0.0f, (float)delta * 40.0f);
		if (Mathf.Abs(Heat - _reportedHeat) > 0.5f || (_reportedHeat > 0 && Heat == 0))
		{
			_reportedHeat = Heat;
			Events.Bus.EmitSignal(Events.SignalName.PlayerHeatChanged, Heat / MaxHeat, IsVenting);
		}
	}

	private void Cool(double delta, float rate)
	{
		if (_sinceShot >= CoolDelay)
			Heat = Mathf.Max(Heat - rate * (float)delta, 0.0f);
	}

	private void Shoot()
	{
		_sinceShot = 0.0;
		Heat += HeatPerShot;
		RobotRig rig = Player.Rig;
		Vector3 aim = Player.AimDirection;
		// Los dos cañones se alternan a izquierda y derecha del torso.
		Vector3 side = aim.Cross(Vector3.Up).Normalized() * (_barrel++ % 2 == 0 ? 0.7f : -0.7f);
		Vector3 muzzle = rig.MuzzlePosition(0.8f, 0.5f) + side;
		var bolt = new Projectile
		{
			Velocity = aim * BoltSpeed,
			Damage = Damage,
			FromPlayer = true,
			Shooter = Player,
			Knockback = 2.5f,
			Tint = new Color(0.35f, 0.85f, 1.0f),
		};
		Player.GetParent().AddChild(bolt);
		bolt.GlobalPosition = muzzle;
		_flash.GlobalPosition = muzzle;
		_flash.LightEnergy = 4.0f;
		rig.Recoil(0.35f);
		Events.Shake(0.05f);
		Events.Sound("shot", muzzle);
		Events.Noise(muzzle, 22.0f);
	}

	// --- Estados ---

	private sealed class ReadyState : State<Weapon>
	{
		public override void Update(double delta)
		{
			Owner.Cool(delta, Owner.CoolRate);
			if (Owner.TriggerHeld)
				Go<FiringState>();
		}
	}

	private sealed class FiringState : State<Weapon>
	{
		public override void Enter()
		{
			if (Owner._sinceShot >= Owner.FireInterval)
				Owner.Shoot();
		}

		public override void Update(double delta)
		{
			if (Owner.Heat >= Owner.MaxHeat)
			{
				Go<VentingState>();
				return;
			}
			if (!Owner.TriggerHeld)
			{
				Go<ReadyState>();
				return;
			}
			if (Owner._sinceShot >= Owner.FireInterval)
				Owner.Shoot();
		}
	}

	/// <summary>Sobrecalentado: no dispara hasta purgar todo el calor.</summary>
	private sealed class VentingState : State<Weapon>
	{
		public override void Enter()
		{
			Events.Sound("overheat", Owner.Player.GlobalPosition);
			Events.Message("¡Sobrecalentado! Purgando...", 1.2f);
			Owner.Player.Rig.Flash(new Color(1.0f, 0.45f, 0.1f), 0.4);
		}

		public override void Update(double delta)
		{
			Owner.Heat = Mathf.Max(Owner.Heat - Owner.MaxHeat / Owner.VentTime * (float)delta, 0.0f);
			if (Owner.Heat <= 0.0f)
				Go<ReadyState>();
		}
	}

	private sealed class HolsteredState : State<Weapon>
	{
		public override void Update(double delta)
		{
			Owner.Cool(delta, Owner.CoolRate * 2.0f);
			if (Owner.Player.CanAct)
				Go<ReadyState>();
		}
	}
}
