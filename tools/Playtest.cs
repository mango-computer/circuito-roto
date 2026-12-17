using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Bot de pruebas con ventana: carga una escena, pulsa acciones de entrada como un jugador y guarda
/// capturas en res://shots. Uso:
/// ~/godot/godot.sh --path . --script res://tools/Playtest.cs -- arena
/// </summary>
public partial class Playtest : SceneTree
{
	private readonly Dictionary<string, Func<Task>> _scenarios = new();
	private Node _scene;

	public override void _Initialize()
	{
		_scenarios["arena"] = Arena;
		_scenarios["fx"] = Fx;
		_scenarios["combat"] = CombatBot;
		string[] args = OS.GetCmdlineUserArgs();
		string name = args.Length > 0 ? args[0] : "arena";
		_ = Run(name);
	}

	private async Task Run(string name)
	{
		await Frame();
		try
		{
			await _scenarios[name]();
		}
		catch (Exception e)
		{
			GD.PrintErr($"Playtest {name} falló: {e}");
		}
		Quit();
	}

	// --- Escenarios ---

	private async Task Arena()
	{
		await Load("res://level/arena.tscn");
		await Seconds(1.5);
		Shot("arena_inicio");
		var player = (Player)GetFirstNodeInGroup("player");
		Log($"jugador en {player.GlobalPosition}, estado {player.Machine.CurrentName}, flujo {GameFlow.Instance.CurrentState}");
		Press("move_right");
		Press("move_up");
		await Seconds(0.8);
		Log($"tras moverse: {player.GlobalPosition}, estado {player.Machine.CurrentName}");
		Shot("arena_caminando");
		Release("move_up");
		AimAt(player.GlobalPosition + new Vector3(10, 0, -10));
		Press("fire");
		await Seconds(0.5);
		Shot("arena_disparando");
		await Seconds(1.6);
		Log($"calor {player.Weapon.Heat:0}/{player.Weapon.MaxHeat:0}, arma {player.Weapon.Machine.CurrentName}");
		Shot("arena_sobrecalentado");
		Release("fire");
		Tap("dash");
		await Seconds(0.08);
		Log($"esquiva: estado {player.Machine.CurrentName}");
		Shot("arena_esquiva");
		Release("move_right");
		await Seconds(0.3);
		Tap("pulse");
		await Seconds(0.15);
		Shot("arena_pulso");
		Log($"pulso: {player.Pulse.Machine.CurrentName}, carga {player.Pulse.Charge:0.00}");
		Events.Explosion(player.GlobalPosition + new Vector3(-6, 0, -6), 1.0f, "ground");
		await Seconds(0.5);
		Shot("arena_explosion");
		player.TakeHit(new HitInfo { Damage = 200, Direction = Vector3.Right, Knockback = 5, Point = player.GlobalPosition });
		await Seconds(0.6);
		Log($"tras golpe mortal: jugador {player.Machine.CurrentName}, flujo {GameFlow.Instance.CurrentState}");
		Shot("arena_muerte");
		await Seconds(1.5);
		Log($"flujo {GameFlow.Instance.CurrentState}");
		GameFlow.Instance.Retry();
		await Seconds(0.5);
		Log($"reaparece: {player.Machine.CurrentName} en {player.GlobalPosition}, vida {GameState.Instance.Health}");
	}

	private async Task Fx()
	{
		await Load("res://level/arena.tscn");
		await Seconds(3.0);
		var player = (Player)GetFirstNodeInGroup("player");
		Vector3 p = player.GlobalPosition;
		Events.Explosion(p + new Vector3(-6, 0, -6), 1.0f, "ground");
		Events.Explosion(p + new Vector3(6, 4, -6), 1.0f, "air");
		for (int i = 0; i < 4; i++)
		{
			await Seconds(0.25);
			Shot($"fx_{i}");
		}
		var fx = CurrentScene.GetNode<Node3D>("FxDirector");
		foreach (Node n in fx.GetChildren())
			if (n is Node3D d && d.Visible && n is not GpuParticles3D)
				Log($"{n.Name} visible en {d.GlobalPosition} escala {d.Scale.X:0.0}");
	}

	/// <summary>Un bot que pelea solo: apunta al enemigo más cercano, mantiene la distancia,
	/// esquiva las embestidas y usa el pulso cuando le rodean. Sirve para ver la IA y equilibrar.</summary>
	private async Task CombatBot()
	{
		await Load(OS.GetCmdlineUserArgs().Length > 1 ? OS.GetCmdlineUserArgs()[1] : "res://level/arena.tscn");
		await Seconds(1.2);
		Tap("debug_states");
		var player = (Player)GetFirstNodeInGroup("player");
		int deaths = 0;
		double t = 0.0;
		var rng = new RandomNumberGenerator { Seed = 7 };
		float side = 1.0f;
		double nextShot = 2.0, nextLog = 0.0;
		var stateLog = new Dictionary<string, string>();
		while (t < 60.0)
		{
			await Seconds(0.1);
			t += 0.1;
			if (!player.IsAlive)
			{
				deaths++;
				Release("fire");
				await Seconds(2.0);
				Log($"t={t:0.0} muerte #{deaths}; reintento");
				GameFlow.Instance.Retry();
				await Seconds(0.5);
				continue;
			}
			var enemies = new List<Enemy>();
			foreach (Node n in GetNodesInGroup("enemies"))
				if (n is Enemy e && e.IsAlive)
					enemies.Add(e);
			foreach (Enemy e in enemies)
			{
				string st = e.Machine.CurrentName;
				if (!stateLog.TryGetValue(e.Name, out string prev) || prev != st)
				{
					stateLog[e.Name] = st;
					Log($"t={t:0.0} {e.Name}: {prev ?? "-"} -> {st}");
				}
			}
			if (enemies.Count == 0)
			{
				Log($"t={t:0.0} todos destruidos. Muertes del jugador: {deaths}. Chatarra {GameState.Instance.Scrap}");
				break;
			}
			enemies.Sort((a, b) => a.GlobalPosition.DistanceTo(player.GlobalPosition).CompareTo(b.GlobalPosition.DistanceTo(player.GlobalPosition)));
			Enemy target = enemies[0];
			float dist = target.GlobalPosition.DistanceTo(player.GlobalPosition);
			AimAt(target.GlobalPosition);
			if (player.Weapon.IsVenting || dist > 30.0f)
				Release("fire");
			else
				Press("fire");
			// Movimiento: lateral alrededor del objetivo, alejándose si está muy cerca.
			if (rng.Randf() < 0.03f)
				side = -side;
			Vector3 to = (target.GlobalPosition - player.GlobalPosition).Normalized();
			Vector3 move = to.Cross(Vector3.Up) * side + (dist < 9.0f ? -to : dist > 16.0f ? to : Vector3.Zero);
			SetMove(move);
			bool lunging = false;
			int close = 0;
			foreach (Enemy e in enemies)
			{
				float d = e.GlobalPosition.DistanceTo(player.GlobalPosition);
				if (d < 11.0f)
					close++;
				if (e.Machine.CurrentName == "LungeState" && d < 12.0f)
					lunging = true;
			}
			if (lunging && player.DashCooldownLeft <= 0.0)
				Tap("dash");
			if (close >= 2 && player.Pulse.Charge >= 1.0f)
				Tap("pulse");
			if (t >= nextShot)
			{
				Shot($"combate_{(int)t:00}");
				nextShot += 6.0;
			}
			if (t >= nextLog)
			{
				nextLog += 3.0;
				Log($"t={t:0.0} vida {GameState.Instance.Health} calor {player.Weapon.Heat:0} enemigos {enemies.Count} más cerca {target.Name} a {dist:0.0} m ({target.Machine.CurrentName})");
			}
		}
		Release("fire");
		SetMove(Vector3.Zero);
		Log($"fin: t={t:0.0}, muertes {deaths}, bajas {GameState.Instance.Kills}");
	}

	/// <summary>Convierte una dirección del mundo en pulsaciones de las cuatro teclas de movimiento.</summary>
	private void SetMove(Vector3 world)
	{
		Camera3D cam = Root.GetViewport().GetCamera3D();
		Basis b = cam.GlobalBasis;
		Vector3 right = new Vector3(b.X.X, 0, b.X.Z).Normalized();
		Vector3 forward = new Vector3(-b.Z.X, 0, -b.Z.Z).Normalized();
		float x = world.Dot(right);
		float y = world.Dot(forward);
		SetAxis("move_right", "move_left", x);
		SetAxis("move_up", "move_down", y);
	}

	private static void SetAxis(string positive, string negative, float value)
	{
		Input.ActionRelease(positive);
		Input.ActionRelease(negative);
		if (value > 0.3f)
			Input.ActionPress(positive, Mathf.Min(value, 1.0f));
		else if (value < -0.3f)
			Input.ActionPress(negative, Mathf.Min(-value, 1.0f));
	}

	// --- Ayudas ---

	private async Task Load(string path)
	{
		ChangeSceneToFile(path);
		await Frame();
		await Frame();
		_scene = CurrentScene;
	}

	private static void Log(string text) => GD.Print("[playtest] " + text);

	private static void Press(string action) => Input.ActionPress(action);

	private static void Release(string action) => Input.ActionRelease(action);

	private void Tap(string action)
	{
		Input.ActionPress(action);
		CreateTimer(0.05).Timeout += () => Input.ActionRelease(action);
	}

	/// <summary>Mueve el ratón (virtualmente) sobre un punto del mundo.</summary>
	private void AimAt(Vector3 world)
	{
		Camera3D cam = Root.GetViewport().GetCamera3D();
		Vector2 screen = cam.UnprojectPosition(world + Vector3.Up * 2.6f);
		Root.WarpMouse(screen);
		Input.ParseInputEvent(new InputEventMouseMotion { Position = screen, GlobalPosition = screen });
	}

	private async Task Frame() => await ToSignal(this, SceneTree.SignalName.ProcessFrame);

	private async Task Seconds(double s) => await ToSignal(CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

	private void Shot(string file)
	{
		DirAccess.MakeDirRecursiveAbsolute("res://shots");
		Root.GetTexture().GetImage().SavePng($"res://shots/{file}.png");
	}
}
