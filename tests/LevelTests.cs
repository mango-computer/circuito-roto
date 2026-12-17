using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// La ciudad: que carga con todo lo necesario, que la ruta se puede completar (cada barrera tiene
/// quien dispare su canal y se llega al jefe con lo que se consigue por el camino) y el ritmo.
/// </summary>
public class LevelTests
{
	private const string City = "res://level/city.tscn";

	[GodotTest]
	public static void CityHasEverything(TestContext t)
	{
		var scene = GD.Load<PackedScene>(City).Instantiate<Node>();
		var relays = scene.FindChildren("*", "Node3D", true, false).OfType<Relay>().Select(r => r.RelayId).ToHashSet();
		t.Check(relays.SetEquals(GameState.RelayIds), $"los tres repetidores ({string.Join(",", relays)})");
		t.Check(scene.GetNodeOrNull("Player") != null, "hay jugador");
		t.Check(scene.FindChildren("*", "", true, false).OfType<Golem>().Count() == 1, "hay un jefe");
		var nav = scene.GetNode<NavigationRegion3D>("Navigation");
		t.Check(nav.NavigationMesh != null && nav.NavigationMesh.GetPolygonCount() > 100, "malla de navegación horneada");
		foreach (string system in new[] { "CameraRig", "FxDirector", "FeelDirector", "AudioDirector", "StoryDirector", "Hud", "Menus" })
			t.Check(scene.GetNodeOrNull(system) != null, $"sistema {system}");
		scene.Free();
	}

	/// <summary>Cada canal que cierra el paso (barreras, sellos, arena) lo emite algo de la escena.</summary>
	[GodotTest]
	public static void EveryGateHasATrigger(TestContext t)
	{
		var scene = GD.Load<PackedScene>(City).Instantiate<Node>();
		var all = scene.FindChildren("*", "", true, false);
		var emitted = new HashSet<string> { "relays_all", "boss_defeated" }; // Los emiten el último repetidor y el jefe.
		foreach (Relay r in all.OfType<Relay>())
			emitted.Add("relay_" + r.RelayId);
		foreach (Barricade b in all.OfType<Barricade>().Where(b => b.Destructible && b.Channel != ""))
			emitted.Add(b.Channel);
		foreach (ZoneTrigger z in all.OfType<ZoneTrigger>().Where(z => z.Channel != ""))
			emitted.Add(z.Channel);
		foreach (Barrier b in all.OfType<Barrier>())
		{
			if (!b.StartsOpen)
				t.Check(emitted.Contains(b.Channel), $"{b.Name}: alguien emite «{b.Channel}»");
			if (b.CloseChannel != "")
				t.Check(emitted.Contains(b.CloseChannel), $"{b.Name}: alguien emite «{b.CloseChannel}»");
		}
		scene.Free();
	}

	// Grafo de zonas de la ruta (como en la skill level-design): salidas con lo que necesitan y lo que da cada zona.
	private static readonly Dictionary<string, (string[] Exits, string Grants)> Zones = new()
	{
		["taller"] = (new[] { "calle_salida|tutorial" }, "tutorial"),
		["calle_salida"] = (new[] { "taller", "mercado", "calle_sur" }, null),
		["calle_sur"] = (new[] { "calle_salida", "sudeste|relay_industrial" }, null),
		["mercado"] = (new[] { "calle_salida", "avenida|relay_mercado" }, "relay_mercado"),
		["avenida"] = (new[] { "mercado", "industrial" }, null),
		["industrial"] = (new[] { "avenida", "sudeste|relay_industrial" }, "relay_industrial"),
		["sudeste"] = (new[] { "industrial", "puerto", "plaza|relays_all" }, null),
		["puerto"] = (new[] { "sudeste" }, "relay_puerto"),
		["plaza"] = (new[] { "sudeste" }, null),
	};

	private static bool Reachable(string start, string goal)
	{
		var pending = new Stack<(string Zone, HashSet<string> Keys)>();
		pending.Push((start, new HashSet<string>()));
		var visited = new HashSet<string>();
		while (pending.Count > 0)
		{
			(string zone, HashSet<string> held) = pending.Pop();
			var keys = new HashSet<string>(held);
			(string[] exits, string grants) = Zones[zone];
			if (grants != null)
				keys.Add(grants);
			if (keys.Contains("relay_mercado") && keys.Contains("relay_industrial") && keys.Contains("relay_puerto"))
				keys.Add("relays_all");
			string id = zone + "|" + string.Join(",", keys.OrderBy(k => k));
			if (!visited.Add(id))
				continue;
			if (zone == goal)
				return true;
			foreach (string exit in exits)
			{
				string[] parts = exit.Split('|');
				if (parts.Length == 1 || keys.Contains(parts[1]))
					pending.Push((parts[0], keys));
			}
		}
		return false;
	}

	[GodotTest]
	public static void RouteReachesBossAndNeverTraps(TestContext t)
	{
		t.Check(Reachable("taller", "plaza"), "del taller se llega a la plaza del jefe");
		foreach (string zone in Zones.Keys)
			t.Check(Reachable(zone, "plaza") || zone == "taller", $"desde {zone} se puede terminar");
	}

	[GodotTest]
	public static void PacingAlternates(TestContext t)
	{
		(string Room, string Type, float Intensity)[] beats =
		{
			("taller", "teach", 0.1f), ("calle_salida", "combat", 0.4f), ("mercado_tienda", "rest", 0.2f),
			("mercado_repetidor", "combat", 0.6f), ("avenida", "combat", 0.5f), ("industrial", "combat", 0.8f),
			("radio_chispa", "rest", 0.2f), ("puerto", "combat", 0.8f), ("estacion_plaza", "rest", 0.2f), ("jefe", "climax", 1.0f),
		};
		t.Equal("teach", beats[0].Type, "empieza enseñando");
		int run = 0;
		for (int i = 0; i < beats.Length; i++)
		{
			run = beats[i].Intensity >= 0.7f ? run + 1 : 0;
			t.Check(run <= 2, $"{beats[i].Room}: no más de dos picos seguidos");
			if (beats[i].Type == "climax")
				t.Equal("rest", beats[i - 1].Type, "descanso justo antes del jefe");
		}
	}

	/// <summary>Nadie aparece dentro de un edificio, muro o contenedor (pasó con el jugador y Chispa).</summary>
	[GodotTest]
	public static async Task SpawnPointsAreClear(TestContext t)
	{
		GameState.Instance.NewGame();
		var scene = GD.Load<PackedScene>(City).Instantiate<Node>();
		t.Scratch.AddChild(scene);
		await t.PhysicsFrames(3);
		DialogueManager.Instance.Finish();
		var space = ((Node3D)scene.GetNode("Player")).GetWorld3D().DirectSpaceState;
		var checks = new List<Node3D> { scene.GetNode<Node3D>("Player") };
		checks.AddRange(scene.FindChildren("*", "", true, false).OfType<Npc>());
		checks.AddRange(scene.FindChildren("*", "", true, false).OfType<ChargeStation>());
		checks.AddRange(scene.FindChildren("*", "", true, false).OfType<Enemy>());
		foreach (Node3D n in checks)
		{
			var exclude = new Godot.Collections.Array<Rid>();
			foreach (Node child in n.FindChildren("*", "CollisionObject3D", true, false))
				exclude.Add(((CollisionObject3D)child).GetRid());
			var query = new PhysicsShapeQueryParameters3D
			{
				Shape = new CylinderShape3D { Radius = 1.0f, Height = 3.0f },
				Transform = new Transform3D(Basis.Identity, n.GlobalPosition + Vector3.Up * 2.0f),
				CollisionMask = Layers.World,
				Exclude = exclude,
			};
			var hits = space.IntersectShape(query, 4);
			string what = hits.Count > 0 ? ((Node)hits[0]["collider"].AsGodotObject()).GetPath().ToString() : "";
			t.Check(hits.Count == 0, $"{n.Name} en {n.GlobalPosition} aparece dentro de {what}");
		}
	}

	/// <summary>El tutorial se puede completar: el barril revienta la barricada y se dispara "tutorial".</summary>
	[GodotTest]
	public static async Task TutorialBarrelBreaksBarricade(TestContext t)
	{
		GameState.Instance.NewGame();
		var scene = GD.Load<PackedScene>(City).Instantiate<Node>();
		t.Scratch.AddChild(scene);
		await t.PhysicsFrames(3);
		DialogueManager.Instance.Finish();
		bool fired = false;
		void OnTrigger(string c) => fired |= c == "tutorial";
		Events.Bus.TriggerFired += OnTrigger;
		var barrel = scene.GetNode<ExplosiveBarrel>("Blocks/Taller/BarrilTutorial");
		var barricade = scene.GetNode<Barricade>("Blocks/Taller/BarricadaTutorial");
		// Un disparo a la altura del cañón tiene que dar en el barril (no pasar por encima).
		var space = barrel.GetWorld3D().DirectSpaceState;
		Vector3 from = barrel.GlobalPosition + new Vector3(0, 2.5f, 8);
		var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, from + new Vector3(0, 0, -12), Layers.World | Layers.Destructibles));
		t.Check(hit.Count > 0 && hit["collider"].AsGodotObject() == barrel, "un disparo a 2,5 m de altura alcanza el barril");
		barrel.TakeHit(new HitInfo { Damage = 50, Direction = Vector3.Forward, Point = barrel.GlobalPosition, FromPlayer = true });
		await t.Seconds(0.5);
		Events.Bus.TriggerFired -= OnTrigger;
		t.Check(!GodotObject.IsInstanceValid(barricade) || barricade.IsQueuedForDeletion(), "la barricada se rompe");
		t.Check(fired, "se dispara el canal del tutorial");
		DialogueManager.Instance.Finish();
	}

	[GodotTest]
	public static async Task CityRunsWithoutErrors(TestContext t)
	{
		GameState.Instance.NewGame();
		var scene = GD.Load<PackedScene>(City).Instantiate<Node>();
		t.Scratch.AddChild(scene);
		await t.Seconds(1.5);
		var player = scene.GetNode<Player>("Player");
		t.Check(player.IsAlive, "el jugador está vivo al empezar");
		t.Check(t.Tree.GetNodesInGroup("enemies").Count >= 20, $"hay enemigos ({t.Tree.GetNodesInGroup("enemies").Count})");
		DialogueManager.Instance.Finish();
	}
}
