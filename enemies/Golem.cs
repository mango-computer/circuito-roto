using Godot;

/// <summary>
/// El Gólem, cuerpo de NODO y jefe final. Máquina de estados jerárquica:
///   Dormido → Pelea ⇄ Sobrecarga → Derrotado
/// El estado Pelea contiene su propia máquina con los ataques (perseguir, golpe, embestida,
/// lluvia de misiles, láser, recuperación) y elige el siguiente según la fase (1, 2 o 3).
/// Cada cambio de fase pasa por Sobrecarga: el blindaje cae y recibe más daño un momento.
/// No muere: al llegar a 0 queda Derrotado con el núcleo al aire y decide el diálogo final.
/// </summary>
public partial class Golem : Enemy
{
	[Export] public string BossName { get; set; } = "NODO · Gólem de obras";
	[Export] public int FullHealth { get; set; } = 2800;
	[Export] public int WeakHealth { get; set; } = 2200;

	public int Phase { get; private set; } = 1;
	public bool Vulnerable { get; set; }
	public StateMachine<Golem> Attacks { get; private set; }
	public MeshInstance3D Laser { get; private set; }

	public Golem()
	{
		RobotId = "golem";
		MaxHealth = 2800;
		Speed = 4.5f;
		ChaseSpeed = 5.5f;
		AttackRange = 40.0f;
		SightRange = 60.0f;
		LoseRange = 80.0f;
		ViewHalfAngle = 180.0f;
		KnockbackResistance = 1.0f;
		BodyRadius = 2.6f;
		ScrapDrop = 0;
	}

	public override void _Ready()
	{
		base._Ready();
		AddToGroup("boss");
		Rig.TorsoTurnSpeed = 140.0f;
		Rig.LegTurnSpeed = 160.0f;
		Rig.StepRate = 1.3f;
		Rig.SetGlow(0.15f);
		// Cada pisada del Gólem se oye y hace temblar la cámara si está cerca.
		Rig.Footstep += () =>
		{
			Events.Sound("step_heavy", GlobalPosition);
			if (Target != null && DistanceToTarget < 30.0f)
				Events.Shake(0.12f);
		};
		Laser = new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(0.7f, 0.7f, 34.0f) },
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(1.0f, 0.2f, 0.3f),
				EmissionEnabled = true,
				Emission = new Color(1.0f, 0.2f, 0.3f),
				EmissionEnergyMultiplier = 5.0f,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Visible = false,
			Position = new Vector3(0, (Rig.Height - Rig.Meshes.HipHeight) * 0.55f, -17.5f),
		};
		Rig.Torso.AddChild(Laser);
	}

	protected override void AddStates(StateMachine<Enemy> machine)
	{
		machine.Add(new Dormant()).Add(new Fight()).Add(new Overload()).Add(new Defeated());
		Attacks = new StateMachine<Golem>(this, "ataques")
			.Add(new Pursue()).Add(new Slam()).Add(new Charge()).Add(new Barrage()).Add(new LaserSweep()).Add(new Recover());
	}

	protected override void StartMachine() => Machine.Start<Dormant>();

	public override void StartAttack() { }

	/// <summary>Lo llama el diálogo de presentación (orden "boss_fight"). Débil si el jugador conoce el núcleo.</summary>
	public void StartFight(bool weak)
	{
		Health.Reset(weak ? WeakHealth : FullHealth);
		Machine.Send("wake");
	}

	protected override int ModifyDamage(HitInfo hit)
	{
		if (Machine.Is<Dormant>() || Machine.Is<Defeated>())
			return 0;
		float mult = Vulnerable ? 1.6f : 1.0f;
		return Mathf.RoundToInt(hit.Damage * mult * (hit.Explosive ? 0.6f : 1.0f));
	}

	public override void TakeHit(HitInfo hit)
	{
		if (!IsAlive || Machine.Is<Defeated>())
			return;
		// El pulso no lo aturde: solo hace daño.
		var noStun = new HitInfo { Damage = hit.Damage, Point = hit.Point, Direction = hit.Direction, Knockback = 0, Explosive = hit.Explosive, Source = hit.Source, FromPlayer = hit.FromPlayer };
		int before = Health.Current;
		base.TakeHit(noStun);
		if (Health.Current != before)
			Events.Bus.EmitSignal(Events.SignalName.BossHealthChanged, Health.Current, Health.Max);
	}

	/// <summary>Al llegar a 0 no explota: queda derrotado (el final lo decide el diálogo).</summary>
	protected override void OnKilled() => Machine.Force<Defeated>();

	protected override bool FreezesDuringDialogue => false;

	protected override float HitFlashStrength => 0.3f;

	public float HealthRatio => Health.Ratio;

	// --- Estados de arriba ---

	private sealed class Dormant : State<Enemy>
	{
		public override void Update(double delta)
		{
			Owner.Stop((float)delta);
			Owner.Awareness = 0.0f;
		}

		public override bool OnEvent(string name, object data)
		{
			if (name != "wake")
				return false;
			Go<Fight>();
			return true;
		}
	}

	private sealed class Fight : State<Enemy>
	{
		public override void Enter()
		{
			var g = (Golem)Owner;
			g.Rig.SetGlow(1.0f);
			g.Awareness = 1.0f;
			if (g.Phase == 1 && g.Attacks.Current == null)
			{
				Events.Bus.EmitSignal(Events.SignalName.BossStarted, g.BossName, g.Health.Max);
				Events.Bus.EmitSignal(Events.SignalName.BossHealthChanged, g.Health.Current, g.Health.Max);
				Events.Sound("boss_roar", g.GlobalPosition);
				Events.Shake(0.6f);
				g.Attacks.Start<Pursue>();
			}
			else
			{
				g.Attacks.Request<Pursue>();
			}
		}

		public override void Update(double delta)
		{
			var g = (Golem)Owner;
			if (GameFlow.Instance != null && !GameFlow.Instance.CanPlayerAct)
			{
				g.Stop((float)delta); // Quieto mientras habla o si el jugador ha caído.
				return;
			}
			int phase = g.HealthRatio > 0.66f ? 1 : g.HealthRatio > 0.33f ? 2 : 3;
			if (phase > g.Phase)
			{
				g.Phase = phase;
				Go<Overload>();
				return;
			}
			g.Attacks.Update(delta);
		}

		public override void Exit()
		{
			var g = (Golem)Owner;
			g.Laser.Visible = false;
			g.Vulnerable = false;
		}
	}

	/// <summary>Cambio de fase: ruge, suelta chispas, el blindaje cae (más daño) y en la fase 2 llama refuerzos.</summary>
	private sealed class Overload : State<Enemy>
	{
		public override void Enter()
		{
			var g = (Golem)Owner;
			g.Vulnerable = true;
			g.Rig.Flash(new Color(1.0f, 0.3f, 0.2f), 2.5, 0.45f);
			Events.Sound("boss_roar", g.GlobalPosition);
			Events.Shake(0.8f);
			Events.Bus.EmitSignal(Events.SignalName.BossPhaseChanged, g.Phase);
			Events.Message(g.Phase == 2 ? "¡NODO llama a refuerzos!" : "¡NODO está desesperado: su núcleo brilla!", 2.5f);
			for (int i = 0; i < (g.Phase == 2 ? 2 : 3); i++)
			{
				float a = i * Mathf.Tau / 3.0f + 0.5f;
				Spawner.Spawn(g.GetParent(), g.Phase == 2 ? "res://enemies/recon.tscn" : "res://enemies/spider.tscn", g.GlobalPosition + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 14.0f, "boss");
			}
		}

		public override void Update(double delta)
		{
			var g = (Golem)Owner;
			g.Stop((float)delta);
			if ((int)(TimeInState * 8) % 2 == 0)
				Events.Sparks(g.GlobalPosition + new Vector3((float)GD.RandRange(-2, 2), g.Rig.Height * 0.7f, (float)GD.RandRange(-2, 2)), Vector3.Up, new Color(1.0f, 0.5f, 0.2f));
			if (TimeInState >= 2.6)
			{
				g.Vulnerable = false;
				Go<Fight>();
			}
		}
	}

	private sealed class Defeated : State<Enemy>
	{
		public override void Enter()
		{
			var g = (Golem)Owner;
			g.Laser.Visible = false;
			g.Velocity = Vector3.Zero;
			g.Rig.Flash(new Color(1.0f, 0.2f, 0.2f), 1.5);
			g.Rig.Stride = 0;
			// Se arrodilla: el torso cae hacia delante.
			Tween t = g.CreateTween();
			t.TweenProperty(g.Rig, "position:y", -1.2f, 0.8).SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
			foreach (Node n in g.GetTree().GetNodesInGroup("squad_boss"))
				if (n is Enemy e && e.IsAlive)
					e.TakeHit(new HitInfo { Damage = 9999, Direction = Vector3.Up, Point = e.GlobalPosition, Explosive = true });
			Events.Explosion(g.GlobalPosition + Vector3.Up * 4, 1.2f, "air");
			Events.Shake(1.0f);
			Events.HitStop(0.2f);
			Events.Bus.EmitSignal(Events.SignalName.BossDefeated);
			g.GetTree().CreateTimer(1.6).Timeout += () => Events.Trigger("boss_defeated");
			Events.Bus.GameWon += g.OnEnding;
		}

		public override void Update(double delta) => Owner.Velocity = Vector3.Zero;
	}

	/// <summary>Lo que se ve según el final elegido.</summary>
	private void OnEnding(string ending)
	{
		Events.Bus.GameWon -= OnEnding;
		if (ending == "demolicion")
		{
			Rig.Shatter(Vector3.Up * 4.0f, 500);
			Events.Explosion(GlobalPosition, 1.0f, "nuke");
			Events.Shake(1.0f);
		}
		else
		{
			Rig.Flash(new Color(0.3f, 0.9f, 1.0f), 3.0);
		}
	}

	// --- Ataques (submáquina del estado Pelea) ---

	private static Vector3 PlayerPos(Golem g) => g.Target?.GlobalPosition ?? g.LastKnown;

	/// <summary>Se acerca y decide el siguiente ataque según la distancia y la fase.</summary>
	private sealed class Pursue : State<Golem>
	{
		private double _wait;

		public override void Enter() => _wait = Owner.Phase == 3 ? 0.6 : 1.2;

		public override void Update(double delta)
		{
			Golem g = Owner;
			float dt = (float)delta;
			Vector3 target = PlayerPos(g);
			float dist = Flat(target - g.GlobalPosition).Length();
			g.FaceTowards(target);
			if (dist > 8.0f)
				g.MoveTo(target, g.Phase == 3 ? g.ChaseSpeed * 1.3f : g.ChaseSpeed, dt);
			else
				g.Stop(dt);
			_wait -= delta;
			if (_wait > 0.0)
				return;
			float roll = GD.Randf();
			if (dist < 10.0f)
				Go<Slam>();
			else if (g.Phase >= 2 && roll < 0.35f)
				Go<Barrage>();
			else if (g.Phase == 3 && roll < 0.65f)
				Go<LaserSweep>();
			else if (dist > 14.0f)
				Go<Charge>();
			else
				Go<Slam>();
		}
	}

	/// <summary>Golpe al suelo delante: aviso de 1 s y onda que empuja.</summary>
	private sealed class Slam : State<Golem>
	{
		private Vector3 _center;
		private bool _done;

		public override void Enter()
		{
			Golem g = Owner;
			_done = false;
			g.FaceTowards(PlayerPos(g));
			g.Rig.Heading = g.Rig.AimYaw;
			_center = g.GlobalPosition + Combat.DirOf(g.Rig.AimYaw) * 5.0f;
			GroundMarker.Spawn(g, _center, 7.0f, g.Phase == 3 ? 0.75f : 1.0f);
			g.Rig.Flash(new Color(1.0f, 0.5f, 0.1f), 0.9);
			Events.Sound("windup", g.GlobalPosition);
		}

		public override void Update(double delta)
		{
			Golem g = Owner;
			g.Stop((float)delta);
			double hitTime = g.Phase == 3 ? 0.75 : 1.0;
			if (!_done && TimeInState >= hitTime)
			{
				_done = true;
				g.Rig.Recoil(1.0f);
				Combat.Blast(g, _center, 7.0f, 28, Layers.Player | Layers.Destructibles, false, 26.0f);
				Events.Explosion(_center, 1.1f, "ground");
				Events.Sound("slam", _center);
				Events.Shake(0.7f);
			}
			if (TimeInState >= hitTime + 0.9)
				Go<Recover>();
		}
	}

	/// <summary>Embestida en línea recta. Si choca contra un muro queda aturdido y vulnerable.</summary>
	private sealed class Charge : State<Golem>
	{
		private Vector3 _dir;
		private bool _hit;

		public override void Enter()
		{
			Golem g = Owner;
			_dir = Flat(PlayerPos(g) - g.GlobalPosition).Normalized();
			_hit = false;
			g.Rig.AimYaw = Combat.YawOf(_dir);
			g.Rig.Heading = g.Rig.AimYaw;
			g.Rig.Flash(new Color(1.0f, 0.4f, 0.1f), 0.8);
			Events.Sound("charge", g.GlobalPosition);
		}

		public override void Update(double delta)
		{
			Golem g = Owner;
			if (TimeInState < 0.8)
			{
				g.Stop((float)delta);
				return;
			}
			g.Velocity = _dir * 24.0f;
			g.Rig.Heading = Combat.YawOf(_dir);
			if (!_hit && g.Target != null && Flat(g.Target.GlobalPosition - g.GlobalPosition).Length() < g.BodyRadius + 2.0f)
			{
				_hit = true;
				g.Target.TakeHit(new HitInfo { Damage = 30, Direction = _dir, Knockback = 28, Point = g.Target.GlobalPosition, Source = g });
			}
			// Chocar contra algo (muro de la arena, edificio) o llegar lejos acaba la embestida.
			if (g.GetSlideCollisionCount() > 0 && TimeInState > 0.95)
			{
				Events.Shake(0.8f);
				Events.Sound("slam", g.GlobalPosition);
				Events.Message("¡El Gólem se ha estampado! Dispara ahora", 1.5f);
				g.Vulnerable = true;
				Go<Recover>();
				return;
			}
			if (TimeInState >= 2.2)
				Go<Recover>();
		}
	}

	/// <summary>Lluvia de misiles derribables sobre la zona del jugador, con marcas en el suelo.</summary>
	private sealed class Barrage : State<Golem>
	{
		private int _left;
		private double _timer;

		public override void Enter()
		{
			_left = Owner.Phase == 3 ? 10 : 7;
			_timer = 0.4;
			Owner.Rig.Flash(new Color(1.0f, 0.8f, 0.2f), 0.4);
			Events.Sound("lock", Owner.GlobalPosition);
		}

		public override void Update(double delta)
		{
			Golem g = Owner;
			g.Stop((float)delta);
			g.FaceTowards(PlayerPos(g));
			_timer -= delta;
			if (_left > 0 && _timer <= 0.0)
			{
				_timer = 0.22;
				_left--;
				Vector3 aim = PlayerPos(g) + new Vector3((float)GD.RandRange(-6, 6), 0, (float)GD.RandRange(-6, 6));
				GroundMarker.Spawn(g, aim, 3.5f, 1.3f);
				Vector3 from = g.Rig.MuzzlePosition(0.2f, 1.0f);
				const float flight = 1.3f, gravity = 26.0f;
				Vector3 d = aim - from;
				var vel = new Vector3(d.X / flight, (d.Y + 0.5f * gravity * flight * flight) / flight, d.Z / flight);
				var missile = new Projectile
				{
					Velocity = vel,
					Gravity = gravity,
					Damage = 18,
					BlastRadius = 3.5f,
					FromPlayer = false,
					Shootable = true,
					Shooter = g,
					Lifetime = 3.0f,
					Tint = new Color(1.0f, 0.75f, 0.2f),
					Size = new Vector3(0.5f, 0.5f, 1.2f),
				};
				g.GetParent().AddChild(missile);
				missile.GlobalPosition = from;
				Events.Sound("mortar", from);
			}
			if (_left <= 0 && _timer <= -0.8)
				Go<Recover>();
		}
	}

	/// <summary>Láser que barre un arco desde el torso. Hay que esquivarlo (la esquiva es invulnerable).</summary>
	private sealed class LaserSweep : State<Golem>
	{
		private float _from;
		private float _sweep;
		private double _hitCooldown;

		public override void Enter()
		{
			Golem g = Owner;
			Vector3 to = Flat(PlayerPos(g) - g.GlobalPosition);
			float center = Combat.YawOf(to);
			_sweep = GD.Randf() < 0.5f ? 1.0f : -1.0f;
			_from = center - _sweep * 1.1f;
			g.Rig.TorsoTurnSpeed = 2000.0f;
			g.Rig.AimYaw = _from;
			g.Rig.Flash(new Color(1.0f, 0.2f, 0.3f), 0.8);
			Events.Sound("charge", g.GlobalPosition);
		}

		public override void Update(double delta)
		{
			Golem g = Owner;
			g.Stop((float)delta);
			_hitCooldown -= delta;
			if (TimeInState < 0.8)
				return;
			if (!g.Laser.Visible)
			{
				g.Laser.Visible = true;
				Events.Sound("laser", g.GlobalPosition);
			}
			float t = (float)(TimeInState - 0.8) / 1.6f;
			g.Rig.AimYaw = _from + _sweep * 2.2f * t;
			// Daño si el jugador está cerca de la línea del láser.
			if (g.Target != null && g.Target.IsAlive && _hitCooldown <= 0.0)
			{
				Vector3 origin = Flat(g.GlobalPosition);
				Vector3 dir = Combat.DirOf(g.Rig.AimYaw);
				Vector3 p = Flat(g.Target.GlobalPosition) - origin;
				float along = p.Dot(dir);
				float across = (p - dir * along).Length();
				if (along > 0 && along < 34.0f && across < 1.6f)
				{
					_hitCooldown = 0.4;
					g.Target.TakeHit(new HitInfo { Damage = 16, Direction = dir.Cross(Vector3.Up) * _sweep, Knockback = 12, Point = g.Target.GlobalPosition, Source = g });
				}
			}
			if (t >= 1.0f)
				Go<Recover>();
		}

		public override void Exit()
		{
			Owner.Laser.Visible = false;
			Owner.Rig.TorsoTurnSpeed = 140.0f;
		}
	}

	/// <summary>Pausa tras cada ataque: la ventana para castigarle.</summary>
	private sealed class Recover : State<Golem>
	{
		public override void Update(double delta)
		{
			Golem g = Owner;
			g.Stop((float)delta);
			double time = g.Phase == 3 ? 0.7 : 1.2;
			if (g.Vulnerable)
				time += 1.0;
			if (TimeInState >= time)
			{
				g.Vulnerable = false;
				Go<Pursue>();
			}
		}
	}
}
