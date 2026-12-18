using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>Objetos del mundo y combate: barreras, repetidores, barriles, enemigos, chatarra y jefe.</summary>
public class WorldTests
{
	private static Node3D Ground(TestContext t)
	{
		var ground = new StaticBody3D { CollisionLayer = Layers.World };
		ground.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(200, 1, 200) }, Position = Vector3.Down * 0.5f });
		t.Scratch.AddChild(ground);
		return ground;
	}

	private static Player SpawnPlayer(TestContext t, Vector3 at)
	{
		var player = GD.Load<PackedScene>("res://player/player.tscn").Instantiate<Player>();
		player.Position = at;
		t.Scratch.AddChild(player);
		return player;
	}

	[GodotTest]
	public static async Task BarrierOpensOnItsChannel(TestContext t)
	{
		GameState.Instance.NewGame();
		var barrier = new Barrier { Channel = "prueba_canal", Width = 6 };
		t.Scratch.AddChild(barrier);
		await t.ProcessFrames(2);
		t.Check(!barrier.IsOpen, "empieza cerrada");
		Events.Trigger("otro_canal");
		await t.Seconds(0.2);
		t.Check(!barrier.IsOpen, "otro canal no la abre");
		Events.Trigger("prueba_canal");
		await t.Seconds(1.1);
		t.Check(barrier.IsOpen, "su canal la abre");
		t.Check(GameState.Instance.StoryFlag("gate_prueba_canal"), "queda anotado en la historia");
	}

	[GodotTest]
	public static async Task ArenaWallClosesAndReopens(TestContext t)
	{
		var wall = new Barrier { StartsOpen = true, CloseChannel = "cerrar_prueba", Channel = "abrir_prueba", Width = 6 };
		t.Scratch.AddChild(wall);
		await t.ProcessFrames(2);
		t.Check(wall.IsOpen, "la de la arena empieza abierta");
		Events.Trigger("cerrar_prueba");
		await t.Seconds(0.7);
		t.Check(!wall.IsOpen, "se cierra con su canal");
		Events.Trigger("abrir_prueba");
		await t.Seconds(1.1);
		t.Check(wall.IsOpen, "y se vuelve a abrir");
	}

	[GodotTest]
	public static async Task RelayUploadsWhilePlayerStaysAndOpensChannel(TestContext t)
	{
		GameState.Instance.NewGame();
		Ground(t);
		string fired = "";
		void OnTrigger(string c) => fired += c + ";";
		Events.Bus.TriggerFired += OnTrigger;
		ulong saveBefore = FileAccess.FileExists(SaveGame.DefaultPath) ? FileAccess.GetModifiedTime(SaveGame.DefaultPath) : 0;
		var relay = new Relay { RelayId = "prueba", UploadTime = 0.6f, Waves = "0:recon*1", Radius = 8 };
		t.Scratch.AddChild(relay);
		Player player = SpawnPlayer(t, new Vector3(30, 0, 0));
		await t.PhysicsFrames(3);
		relay.Machine.Send("activate");
		t.Check(relay.Machine.CurrentName.Contains("Uploading"), "al activarlo empieza a subir la señal");
		await t.Seconds(0.8);
		t.Check(relay.Progress < 0.05f, "con el jugador lejos la señal no avanza");
		t.Check(t.Tree.GetNodesInGroup("squad_relay_prueba").Count >= 1, "la primera oleada aparece");
		player.GlobalPosition = new Vector3(3, 0, 0);
		await t.Seconds(1.0);
		Events.Bus.TriggerFired -= OnTrigger;
		t.Check(relay.Machine.CurrentName.Contains("Online"), "termina en línea con el jugador dentro");
		t.Check(GameState.Instance.IsRelayOnline("prueba"), "GameState lo registra");
		t.Check(fired.Contains("relay_prueba"), "dispara su canal");
		ulong saveAfter = FileAccess.FileExists(SaveGame.DefaultPath) ? FileAccess.GetModifiedTime(SaveGame.DefaultPath) : 0;
		t.Equal(saveBefore, saveAfter, "las pruebas no escriben el autoguardado del jugador");
		await t.ProcessFrames(3);
		t.Check(t.Tree.GetNodesInGroup("squad_relay_prueba").Cast<Node>().All(n => n is Enemy e && !e.IsAlive || n.IsQueuedForDeletion()), "el pulso final destruye su oleada");
	}

	[GodotTest]
	public static async Task BarrelsChainReact(TestContext t)
	{
		var a = new ExplosiveBarrel { Position = new Vector3(0, 0, 0) };
		var b = new ExplosiveBarrel { Position = new Vector3(3, 0, 0) };
		var far = new ExplosiveBarrel { Position = new Vector3(30, 0, 0) };
		t.Scratch.AddChild(a);
		t.Scratch.AddChild(b);
		t.Scratch.AddChild(far);
		await t.PhysicsFrames(3);
		a.TakeHit(new HitInfo { Damage = 50, Direction = Vector3.Right, Point = a.GlobalPosition });
		await t.Seconds(0.4);
		t.Check(!GodotObject.IsInstanceValid(a) || a.IsQueuedForDeletion(), "el barril golpeado explota");
		t.Check(!GodotObject.IsInstanceValid(b) || b.IsQueuedForDeletion(), "el vecino explota en cadena");
		t.Check(GodotObject.IsInstanceValid(far) && far.IsAlive, "el lejano sigue entero");
	}

	[GodotTest]
	public static async Task EnemyDiesAndDropsScrap(TestContext t)
	{
		GameState.Instance.NewGame();
		Ground(t);
		var recon = GD.Load<PackedScene>("res://enemies/recon.tscn").Instantiate<Enemy>();
		recon.Position = new Vector3(5, 0, 5);
		t.Scratch.AddChild(recon);
		int killed = 0;
		void OnKilled(Node3D e, string kind, Vector3 at) => killed++;
		Events.Bus.EnemyKilled += OnKilled;
		await t.PhysicsFrames(3);
		recon.TakeHit(new HitInfo { Damage = 10, Direction = Vector3.Right, Point = recon.GlobalPosition, FromPlayer = true });
		t.Check(recon.IsAlive && recon.Awareness >= 1.0f, "un golpe no lo mata pero lo pone en alerta");
		recon.TakeHit(new HitInfo { Damage = 999, Direction = Vector3.Right, Point = recon.GlobalPosition, FromPlayer = true });
		await t.ProcessFrames(3);
		Events.Bus.EnemyKilled -= OnKilled;
		t.Check(!recon.IsAlive, "muere");
		t.Equal(1, killed, "se anuncia EnemyKilled una vez");
		t.Check(t.Tree.GetNodesInGroup("pickups").Count > 0, "suelta chatarra");
		t.Equal(1, GameState.Instance.Kills, "cuenta la baja");
	}

	[GodotTest]
	public static async Task PulseStunsNearbyEnemies(TestContext t)
	{
		GameState.Instance.NewGame();
		Ground(t);
		Player player = SpawnPlayer(t, Vector3.Zero);
		var fighter = GD.Load<PackedScene>("res://enemies/fighter.tscn").Instantiate<Enemy>();
		fighter.Position = new Vector3(5, 0, 0);
		t.Scratch.AddChild(fighter);
		await t.PhysicsFrames(5);
		player.Pulse.Requested = true;
		player.Pulse.Machine.Update(0.016);
		await t.PhysicsFrames(2);
		t.Equal("EnemyStunned", fighter.Machine.CurrentName, "el pulso aturde al luchador");
		t.Check(player.Pulse.Charge < 0.1f, "el pulso se descarga");
	}

	[GodotTest]
	public static async Task WeaponOverheatsAndVents(TestContext t)
	{
		GameState.Instance.NewGame();
		Ground(t);
		Player player = SpawnPlayer(t, Vector3.Zero);
		await t.PhysicsFrames(3);
		Input.ActionPress("fire");
		await t.Seconds(2.6);
		t.Check(player.Weapon.IsVenting, "disparando sin parar acaba purgando");
		Input.ActionRelease("fire");
		await t.Seconds(1.8);
		t.Check(!player.Weapon.IsVenting, "tras purgar vuelve a estar lista");
	}

	[GodotTest]
	public static async Task RadioZoneSpeaksOnceWithoutStoppingPlay(TestContext t)
	{
		GameState.Instance.NewGame();
		Ground(t);
		var zone = new ZoneTrigger { Radio = "chispa|Hola desde la radio", Size = new Vector3(6, 6, 6), Position = new Vector3(20, 0, 0) };
		t.Scratch.AddChild(zone);
		Player player = SpawnPlayer(t, Vector3.Zero);
		int heard = 0;
		string text = "";
		void OnRadio(string who, string what)
		{
			heard++;
			text = what;
		}
		Events.Bus.Radio += OnRadio;
		await t.PhysicsFrames(3);
		player.GlobalPosition = new Vector3(20, 0, 0);
		await t.PhysicsFrames(4);
		player.GlobalPosition = Vector3.Zero;
		await t.PhysicsFrames(4);
		player.GlobalPosition = new Vector3(20, 0, 0);
		await t.PhysicsFrames(4);
		Events.Bus.Radio -= OnRadio;
		t.Equal(1, heard, "la radio habla una sola vez");
		t.Equal("Hola desde la radio", text, "con su texto");
		t.Equal("PlayingState", GameFlow.Instance.CurrentState, "y no detiene la partida");
	}

	[GodotTest]
	public static async Task ZoneDialogueWaitsForOpenConversation(TestContext t)
	{
		GameState.Instance.NewGame();
		Ground(t);
		var zone = new ZoneTrigger { Dialogue = "vigia", Size = new Vector3(6, 6, 6), Position = new Vector3(20, 0, 0) };
		t.Scratch.AddChild(zone);
		Player player = SpawnPlayer(t, Vector3.Zero);
		await t.PhysicsFrames(3);
		DialogueManager.Instance.Start("relay1_done");
		player.GlobalPosition = new Vector3(20, 0, 0);
		await t.PhysicsFrames(4);
		t.Equal("relay1_done", DialogueManager.Instance.CurrentId, "sigue la conversación abierta");
		DialogueManager.Instance.Finish();
		await t.ProcessFrames(3);
		t.Check(DialogueManager.Instance.Active && DialogueManager.Instance.CurrentId == "vigia", "la de la zona se abre al terminar la otra");
		DialogueManager.Instance.Finish();
	}

	/// <summary>Una explosión suena una vez y se apaga (el pack las traía en bucle).</summary>
	[GodotTest]
	public static async Task ExplosionsPlayOnceAndStop(TestContext t)
	{
		var fx = new FxDirector();
		t.Scratch.AddChild(fx);
		await t.ProcessFrames(2);
		Events.Explosion(new Vector3(5, 0, 5), 1.0f, "ground");
		await t.Seconds(0.3);
		bool anyPlaying = false;
		foreach (Node n in fx.FindChildren("*", "AnimationPlayer", true, false))
			anyPlaying |= ((AnimationPlayer)n).IsPlaying();
		t.Check(anyPlaying, "la explosión se está reproduciendo");
		await t.Seconds(4.0);
		int playing = 0;
		foreach (Node n in fx.FindChildren("*", "AnimationPlayer", true, false))
			if (((AnimationPlayer)n).IsPlaying())
				playing++;
		t.Equal(0, playing, "a los 4 s ninguna explosión del grupo sigue sonando");
		t.Equal(true, (bool)fx.GetChild(0).Get("one_shot"), "las explosiones del grupo son de un solo uso");
	}

	// Sin ventana, Input.ParseInputEvent no llega a la interfaz: los toques se entregan al viewport.
	private static void Push(TestContext t, InputEvent e) => t.Tree.Root.PushInput(e);

	/// <summary>Los sticks táctiles pulsan las acciones de movimiento y disparo (dos dedos a la vez).</summary>
	[GodotTest]
	public static async Task TouchSticksDriveActions(TestContext t)
	{
		InputDevice.Force(InputKind.Touch);
		// Sin ventana la vista raíz mide 64x64: se le da un tamaño de pantalla para colocar los sticks.
		Vector2I oldSize = t.Tree.Root.Size;
		t.Tree.Root.Size = new Vector2I(1280, 720);
		var touch = new TouchControls();
		t.Scratch.AddChild(touch);
		await t.ProcessFrames(2);
		t.Check(touch.Visible, "en modo táctil y jugando se ven los controles");
		Vector2 size = t.Tree.Root.GetVisibleRect().Size;
		Vector2 a = new(size.X * 0.15f, size.Y * 0.75f), b = new(size.X * 0.8f, size.Y * 0.82f);
		Push(t, new InputEventScreenTouch { Index = 0, Position = a, Pressed = true });
		Push(t, new InputEventScreenTouch { Index = 1, Position = b, Pressed = true });
		await t.ProcessFrames(1);
		Push(t, new InputEventScreenDrag { Index = 0, Position = a + new Vector2(80, 0) });
		Push(t, new InputEventScreenDrag { Index = 1, Position = b + new Vector2(0, -80) });
		await t.ProcessFrames(3);
		t.Check(Input.GetVector("move_left", "move_right", "move_up", "move_down").X > 0.5f, "el dedo 0 mueve a la derecha");
		t.Check(Input.GetVector("aim_left", "aim_right", "aim_up", "aim_down").Y < -0.5f, "el dedo 1 apunta hacia arriba");
		t.Check(Input.IsActionPressed("fire"), "apuntar con el stick derecho dispara");
		Push(t, new InputEventScreenTouch { Index = 0, Position = a, Pressed = false });
		Push(t, new InputEventScreenTouch { Index = 1, Position = b, Pressed = false });
		await t.ProcessFrames(3);
		t.Check(!Input.IsActionPressed("fire") && Input.GetVector("move_left", "move_right", "move_up", "move_down") == Vector2.Zero, "al soltar se suelta todo");
		InputDevice.Force(InputKind.KeyboardMouse);
		await t.ProcessFrames(1);
		t.Check(!touch.Visible, "con teclado y ratón se ocultan (modo automático)");
		t.Tree.Root.Size = oldSize;
	}

	[GodotTest]
	public static async Task GolemChangesPhaseAndIsDefeated(TestContext t)
	{
		GameState.Instance.NewGame();
		Ground(t);
		SpawnPlayer(t, new Vector3(0, 0, 20));
		var golem = GD.Load<PackedScene>("res://enemies/golem.tscn").Instantiate<Golem>();
		t.Scratch.AddChild(golem);
		await t.PhysicsFrames(3);
		golem.TakeHit(new HitInfo { Damage = 100, Direction = Vector3.Forward, Point = golem.GlobalPosition, FromPlayer = true });
		t.Equal(golem.Health.Max, golem.Health.Current, "dormido no recibe daño");
		golem.StartFight(true);
		await t.PhysicsFrames(2);
		t.Equal(golem.WeakHealth, golem.Health.Max, "conocer el núcleo lo debilita");
		golem.TakeHit(new HitInfo { Damage = golem.WeakHealth * 2 / 5, Direction = Vector3.Forward, Point = golem.GlobalPosition, FromPlayer = true });
		await t.PhysicsFrames(2);
		t.Equal(2, golem.Phase, "por debajo del 66 % pasa a la fase 2");
		t.Equal("Overload", golem.Machine.CurrentName, "el cambio de fase pasa por Sobrecarga");
		bool defeated = false;
		void OnDefeated() => defeated = true;
		Events.Bus.BossDefeated += OnDefeated;
		golem.TakeHit(new HitInfo { Damage = 99999, Direction = Vector3.Forward, Point = golem.GlobalPosition, FromPlayer = true });
		await t.PhysicsFrames(2);
		Events.Bus.BossDefeated -= OnDefeated;
		t.Equal("Defeated", golem.Machine.CurrentName, "a cero queda derrotado (no explota)");
		t.Check(defeated, "se anuncia BossDefeated");
	}
}
