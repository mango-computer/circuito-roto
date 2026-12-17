using Godot;

/// <summary>
/// Pulso electromagnético: aturde a los robots cercanos y destruye sus proyectiles.
/// Máquina de estados: Cargando → Listo → Descargando → Cargando.
/// </summary>
public partial class PulseAbility : Node
{
	[Export] public float ChargeTime { get; set; } = 9.0f;
	[Export] public float BaseRadius { get; set; } = 10.0f;
	[Export] public float StunTime { get; set; } = 2.6f;
	[Export] public int Damage { get; set; } = 6;

	public Player Player { get; private set; }
	public StateMachine<PulseAbility> Machine { get; private set; }
	public float Charge { get; private set; }
	public bool Requested { get; set; }
	public float Radius => BaseRadius + 3.0f * GameState.Instance.UpgradeLevel("emp");

	private float _reported = -1.0f;

	public override void _Ready()
	{
		Player = GetParent<Player>();
		Machine = new StateMachine<PulseAbility>(this, "pulso")
			.Add(new ChargingState())
			.Add(new ReadyState())
			.Add(new DischargingState());
		Charge = 1.0f;
		Machine.Start<ReadyState>();
	}

	public override void _PhysicsProcess(double delta)
	{
		Machine.Update(delta);
		Requested = false;
		if (Mathf.Abs(Charge - _reported) > 0.01f)
		{
			_reported = Charge;
			Events.Bus.EmitSignal(Events.SignalName.PlayerAbilityChanged, Charge);
		}
	}

	public void Refill() => Charge = 1.0f;

	private void Fire()
	{
		Vector3 center = Player.GlobalPosition;
		float radius = Radius;
		foreach (Node node in GetTree().GetNodesInGroup("enemies"))
		{
			if (node is not Node3D enemy || node is not IDamageable target || !target.IsAlive)
				continue;
			Vector3 offset = enemy.GlobalPosition - center;
			offset.Y = 0.0f;
			if (offset.Length() > radius + 1.0f)
				continue;
			target.TakeHit(new HitInfo
			{
				Damage = Damage,
				Point = enemy.GlobalPosition,
				Direction = offset.Normalized(),
				Knockback = 10.0f,
				Stun = StunTime,
				Source = Player,
				FromPlayer = true,
			});
		}
		foreach (Node node in GetTree().GetNodesInGroup("enemy_shots"))
		{
			if (node is Projectile shot && shot.GlobalPosition.DistanceTo(center) <= radius)
				shot.ShootDown();
		}
		var ring = new PulseRing { Radius = radius };
		Player.GetParent().AddChild(ring);
		ring.GlobalPosition = center + Vector3.Up * 0.3f;
		Events.Sound("pulse", center);
		Events.Shake(0.45f);
		Events.HitStop(0.06f);
		Events.Noise(center, radius * 2.0f);
	}

	private sealed class ChargingState : State<PulseAbility>
	{
		public override void Update(double delta)
		{
			Owner.Charge = Mathf.Min(Owner.Charge + (float)delta / Owner.ChargeTime, 1.0f);
			if (Owner.Charge >= 1.0f)
			{
				Events.Sound("pulse_ready", Owner.Player.GlobalPosition);
				Go<ReadyState>();
			}
		}
	}

	private sealed class ReadyState : State<PulseAbility>
	{
		public override void Update(double delta)
		{
			if (Owner.Requested && Owner.Player.CanAct)
				Go<DischargingState>();
		}
	}

	private sealed class DischargingState : State<PulseAbility>
	{
		public override void Enter()
		{
			Owner.Charge = 0.0f;
			Owner.Fire();
		}

		public override void Update(double delta)
		{
			if (TimeInState >= 0.3)
				Go<ChargingState>();
		}
	}
}

/// <summary>Anillo que se expande y se desvanece: lo visible del pulso.</summary>
public partial class PulseRing : MeshInstance3D
{
	public float Radius { get; set; } = 10.0f;
	private StandardMaterial3D _mat;
	private OmniLight3D _light;

	public override void _Ready()
	{
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		Mesh = new TorusMesh { InnerRadius = 0.92f, OuterRadius = 1.0f, Rings = 48, RingSegments = 6 };
		_mat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(0.45f, 0.9f, 1.0f, 0.9f),
			EmissionEnabled = true,
			Emission = new Color(0.45f, 0.9f, 1.0f),
			EmissionEnergyMultiplier = 4.0f,
		};
		MaterialOverride = _mat;
		CastShadow = ShadowCastingSetting.Off;
		Scale = new Vector3(0.5f, 1.0f, 0.5f);
		_light = new OmniLight3D { LightColor = new Color(0.45f, 0.9f, 1.0f), OmniRange = Radius * 1.2f, LightEnergy = 6.0f };
		AddChild(_light);
		Tween tween = CreateTween().SetParallel();
		tween.TweenProperty(this, "scale", new Vector3(Radius, 2.0f, Radius), 0.35).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
		tween.TweenProperty(_mat, "albedo_color:a", 0.0f, 0.45);
		tween.TweenProperty(_light, "light_energy", 0.0f, 0.4);
		tween.Chain().TweenCallback(Callable.From(QueueFree));
	}
}
