using System.Collections.Generic;
using Godot;

/// <summary>
/// T-7, el robot de mantenimiento que controla el jugador. Control de doble stick: se mueve con
/// WASD o el stick izquierdo y apunta con el ratón o el stick derecho.
/// El comportamiento vive en su máquina de estados (player/PlayerStates.cs); el arma y el pulso
/// tienen las suyas y funcionan en paralelo. Se comunica con el resto del juego por <see cref="Events"/>.
/// </summary>
public partial class Player : CharacterBody3D, IDamageable
{
	[Export] public float MoveSpeed { get; set; } = 9.5f;
	[Export] public float Acceleration { get; set; } = 70.0f;
	[Export] public float DashSpeed { get; set; } = 30.0f;
	[Export] public float DashTime { get; set; } = 0.2f;
	[Export] public float DashCooldown { get; set; } = 0.6f;
	[Export] public float HurtInvulnerability { get; set; } = 0.7f;
	[Export] public float AimHeight { get; set; } = 2.6f;

	public RobotRig Rig { get; private set; }
	public Weapon Weapon { get; private set; }
	public PulseAbility Pulse { get; private set; }
	public StateMachine<Player> Machine { get; private set; }

	public Vector3 AimDirection { get; private set; } = Vector3.Forward;
	public Vector3 AimPoint { get; private set; }
	public Vector3 Knockback { get; set; }
	public double DashCooldownLeft { get; set; }
	public double InvulnerableLeft { get; set; }
	public bool IsAlive => !Machine.Is<PlayerDead>();
	public bool CanAct => GameFlow.Instance == null || GameFlow.Instance.CanPlayerAct;
	public bool IsInvulnerable => InvulnerableLeft > 0.0 || Machine.Is<PlayerDash>();
	public HitInfo LastHit { get; private set; }

	private bool _usingMouse = true;
	private readonly List<Interactable> _interactables = new();
	private string _prompt = "";

	public override void _Ready()
	{
		AddToGroup("player");
		MotionMode = MotionModeEnum.Floating;
		Rig = GetNode<RobotRig>("Rig");
		Weapon = GetNode<Weapon>("Weapon");
		Pulse = GetNode<PulseAbility>("Pulse");
		Rig.EnableXRay(new ShaderMaterial { Shader = GD.Load<Shader>("res://voxel/xray.gdshader") });
		Rig.Footstep += () => Events.Sound("step", GlobalPosition);
		AimPoint = GlobalPosition + Vector3.Forward * 5.0f;

		GameState gs = GameState.Instance;
		if (!gs.Running)
			gs.NewGame();
		if (gs.ResumeAtCheckpoint)
		{
			gs.ResumeAtCheckpoint = false;
			GlobalPosition = gs.CheckpointPosition + new Vector3(0, 0, 4.0f);
		}
		if (!gs.HasCheckpoint)
			gs.SetCheckpoint(GlobalPosition);

		Machine = new StateMachine<Player>(this, "jugador")
			.Add(new PlayerIdle())
			.Add(new PlayerMove())
			.Add(new PlayerDash())
			.Add(new PlayerHurt())
			.Add(new PlayerDead())
			.Add(new PlayerDisabled())
			.AddGlobal<PlayerDisabled>(() => !CanAct && !Machine.Is<PlayerDead>());
		Machine.Start<PlayerIdle>();

		Events.Bus.PlayerDied += OnDied;
		Events.Bus.PlayerRespawned += Respawn;
		Events.Bus.EmitSignal(Events.SignalName.PlayerHealthChanged, gs.Health, gs.MaxHealth);
	}

	public override void _ExitTree()
	{
		// El bus vive más que el jugador: sin esto llamaría a un objeto liberado.
		Events.Bus.PlayerDied -= OnDied;
		Events.Bus.PlayerRespawned -= Respawn;
	}

	public override void _UnhandledInput(InputEvent e)
	{
		// Los toques generan eventos de ratón emulados: esos no activan el apuntado con ratón.
		if (e is InputEventMouse mouse && mouse.Device == Godot.InputEvent.DeviceIdEmulation)
			return;
		if (e is InputEventMouseMotion or InputEventMouseButton)
			_usingMouse = true;
		else if (e is InputEventJoypadMotion m && Mathf.Abs(m.AxisValue) > 0.3f)
			_usingMouse = false;
	}

	/// <summary>
	/// Asistente de puntería para el stick táctil: si hay un enemigo vivo cerca de la dirección del
	/// stick (menos de 25° y 28 m), apunta a él. Con un pulgar no se apunta con precisión de ratón.
	/// </summary>
	private Vector3 AssistAim(Vector3 dir)
	{
		Vector3 best = dir;
		float bestScore = float.MaxValue;
		float maxAngle = Mathf.DegToRad(25.0f);
		foreach (Node n in GetTree().GetNodesInGroup("enemies"))
		{
			if (n is not Enemy e || !e.IsAlive)
				continue;
			Vector3 to = Enemy.Flat(e.GlobalPosition - GlobalPosition);
			float dist = to.Length();
			if (dist < 0.5f || dist > 28.0f)
				continue;
			float angle = dir.AngleTo(to / dist);
			if (angle > maxAngle)
				continue;
			float score = angle * 20.0f + dist; // Prefiere lo que está en la línea del stick.
			if (score < bestScore)
			{
				bestScore = score;
				best = to / dist;
			}
		}
		return best;
	}

	public override void _PhysicsProcess(double delta)
	{
		DashCooldownLeft = Mathf.Max(DashCooldownLeft - delta, 0.0);
		InvulnerableLeft = Mathf.Max(InvulnerableLeft - delta, 0.0);
		Knockback = Knockback.MoveToward(Vector3.Zero, 60.0f * (float)delta);
		UpdateAim();
		Weapon.TriggerHeld = CanAct && IsAlive && Input.IsActionPressed("fire");
		Pulse.Requested = CanAct && IsAlive && Input.IsActionJustPressed("pulse");
		Machine.Update(delta);
		Velocity += Knockback;
		MoveAndSlide();
		Velocity -= Knockback;
		// Siempre a ras de suelo (la ciudad es plana).
		if (Mathf.Abs(GlobalPosition.Y) > 0.001f)
			GlobalPosition = new Vector3(GlobalPosition.X, 0.0f, GlobalPosition.Z);
		Rig.Stride = Mathf.Clamp(new Vector2(Velocity.X, Velocity.Z).Length() / MoveSpeed, 0.0f, 1.0f);
	}

	public override void _Process(double delta)
	{
		UpdateBlink();
		UpdatePrompt();
	}

	// --- Entrada ---

	/// <summary>Dirección de movimiento en el mundo, relativa a la cámara (arriba en pantalla = alejarse).</summary>
	public Vector3 MoveInput()
	{
		Vector2 input = Input.GetVector("move_left", "move_right", "move_up", "move_down");
		if (input == Vector2.Zero)
			return Vector3.Zero;
		Camera3D cam = GetViewport().GetCamera3D();
		Basis b = cam?.GlobalBasis ?? Basis.Identity;
		Vector3 right = new Vector3(b.X.X, 0.0f, b.X.Z).Normalized();
		Vector3 forward = new Vector3(-b.Z.X, 0.0f, -b.Z.Z).Normalized();
		Vector3 dir = right * input.X - forward * input.Y;
		return dir.LimitLength(1.0f);
	}

	private void UpdateAim()
	{
		Camera3D cam = GetViewport().GetCamera3D();
		Vector2 stick = Input.GetVector("aim_left", "aim_right", "aim_up", "aim_down");
		Vector3 dir = Vector3.Zero;
		if (stick.Length() > 0.3f && cam != null)
		{
			_usingMouse = false;
			Basis b = cam.GlobalBasis;
			Vector3 right = new Vector3(b.X.X, 0.0f, b.X.Z).Normalized();
			Vector3 forward = new Vector3(-b.Z.X, 0.0f, -b.Z.Z).Normalized();
			dir = (right * stick.X - forward * stick.Y).Normalized();
			if (InputDevice.IsTouch)
				dir = AssistAim(dir);
		}
		else if (_usingMouse && !InputDevice.IsTouch && cam != null)
		{
			// Rayo del ratón contra el plano horizontal a la altura del cañón.
			Vector2 mouse = GetViewport().GetMousePosition();
			Vector3 origin = cam.ProjectRayOrigin(mouse);
			Vector3 normal = cam.ProjectRayNormal(mouse);
			if (Mathf.Abs(normal.Y) > 0.001f)
			{
				float t = (AimHeight - origin.Y) / normal.Y;
				Vector3 point = origin + normal * t;
				AimPoint = point;
				dir = new Vector3(point.X - GlobalPosition.X, 0.0f, point.Z - GlobalPosition.Z);
				if (dir.LengthSquared() < 0.5f)
					dir = Vector3.Zero;
				else
					dir = dir.Normalized();
			}
		}
		else
		{
			Vector3 move = MoveInput();
			if (move.LengthSquared() > 0.04f)
				dir = move.Normalized();
		}
		if (dir != Vector3.Zero)
			AimDirection = dir;
		if (!_usingMouse)
			AimPoint = GlobalPosition + AimDirection * 8.0f;
		Rig.AimYaw = Combat.YawOf(AimDirection);
	}

	// --- Movimiento (lo usan los estados) ---

	public void Steer(Vector3 desired, float delta, float accel)
	{
		Vector3 v = Velocity;
		v = v.MoveToward(desired, accel * delta);
		v.Y = 0.0f;
		Velocity = v;
	}

	/// <summary>Las piernas miran hacia donde caminan, pero nunca a más de 100° del torso:
	/// si el jugador retrocede disparando, el robot camina de espaldas.</summary>
	public void FaceLegs(Vector3 moveDir)
	{
		if (moveDir.LengthSquared() < 0.01f)
		{
			Rig.Heading = Rig.AimYaw;
			return;
		}
		float yaw = Combat.YawOf(moveDir);
		if (Mathf.Abs(Mathf.AngleDifference(yaw, Rig.AimYaw)) > Mathf.DegToRad(100))
			yaw += Mathf.Pi;
		Rig.Heading = yaw;
	}

	public bool WantsDash() => CanAct && DashCooldownLeft <= 0.0 && Input.IsActionJustPressed("dash");

	// --- Daño ---

	public void TakeHit(HitInfo hit)
	{
		if (!IsAlive || IsInvulnerable || !CanAct)
			return;
		LastHit = hit;
		Knockback = hit.Direction * hit.Knockback;
		InvulnerableLeft = HurtInvulnerability;
		Rig.Flash(new Color(1.0f, 0.25f, 0.2f), 0.2);
		Events.Shake(hit.Explosive ? 0.6f : 0.3f);
		Events.Sound("player_hit", GlobalPosition);
		if (OS.HasFeature("mobile"))
			Input.VibrateHandheld(hit.Explosive ? 120 : 60);
		Events.Bus.EmitSignal(Events.SignalName.DamageDealt, this, hit.Damage, hit.Point);
		GameState.Instance.Damage(hit.Damage); // Si llega a 0 se emite PlayerDied y pasamos a Muerto.
		if (GameState.Instance.Health > 0)
			Machine.Send("hit", hit);
	}

	private void OnDied() => Machine.Force<PlayerDead>();

	/// <summary>Vuelve al último punto de control (lo pide el menú de derrota a través del bus).</summary>
	public void Respawn()
	{
		GlobalPosition = GameState.Instance.CheckpointPosition;
		Velocity = Vector3.Zero;
		Knockback = Vector3.Zero;
		InvulnerableLeft = 2.0;
		Rig.Visible = true;
		Rig.SetGlow(1.0f);
		Pulse.Refill();
		ResetPhysicsInterpolation();
		Machine.Request<PlayerIdle>();
		Machine.Update(0.0);
	}

	private void UpdateBlink()
	{
		if (!IsAlive)
			return;
		bool blink = InvulnerableLeft > 0.0 && !Machine.Is<PlayerDash>() && (Time.GetTicksMsec() / 80) % 2 == 0;
		Rig.Visible = !blink;
	}

	// --- Interacción ---

	public void RegisterInteractable(Interactable target)
	{
		if (!_interactables.Contains(target))
			_interactables.Add(target);
	}

	public void UnregisterInteractable(Interactable target) => _interactables.Remove(target);

	public Interactable ClosestInteractable()
	{
		Interactable best = null;
		float bestDist = float.PositiveInfinity;
		foreach (Interactable target in _interactables)
		{
			if (!IsInstanceValid(target) || !target.Enabled)
				continue;
			float d = GlobalPosition.DistanceSquaredTo(target.GlobalPosition);
			if (d < bestDist)
			{
				bestDist = d;
				best = target;
			}
		}
		return best;
	}

	public void TryInteract()
	{
		if (CanAct && Input.IsActionJustPressed("interact"))
			ClosestInteractable()?.Interact(this);
	}

	private void UpdatePrompt()
	{
		Interactable target = CanAct && IsAlive ? ClosestInteractable() : null;
		string text = target?.Prompt ?? "";
		if (text == _prompt)
			return;
		_prompt = text;
		Events.Prompt(text);
	}
}
