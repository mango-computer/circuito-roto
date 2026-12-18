using System.Collections.Generic;
using Godot;

/// <summary>
/// Genera res://level/city.tscn: calles y edificios del MegaKit, colisionadores, objetos de juego,
/// enemigos, sistemas del nivel y la malla de navegación horneada. Uso:
/// ~/godot/godot.sh --headless --path . --script res://tools/CityBuilder.cs
///
/// Rejilla: cruces I(c, r) con c = 0..3 (eje X) y r = 0..2 (eje Z), separados P metros.
/// Manzanas B(c, r) entre cruces: c = 0..2, r = 0..1. Calles: H (a lo largo de X) y V (a lo largo de Z).
/// Volver a generar sobrescribe la escena: los cambios hechos a mano en city.tscn se pierden.
/// </summary>
public partial class CityBuilder : SceneTree
{
	private const float P = 48.66f;          // Separación entre cruces (cruce de 24,66 m + 4 tramos de 6 m).
	private const float Half = 12.33f;       // Medio cruce.
	private const float Kerb = 9.0f;         // Del centro de la calle al borde exterior de la acera.
	private const float Lift = 0.15f;        // Las piezas del kit tienen la calzada a -0,15: se suben para que quede a 0.
	private const string Kit = "res://assets/city/";
	private const string ScenePath = "res://level/city.tscn";
	private const string NavPath = "res://level/city_nav.res";

	// Tamaños de los edificios del kit (sin la escalera de la entrada): x mín/máx, fondo (z mín), alto.
	private static readonly Dictionary<string, (float X0, float X1, float Z0, float H)> Buildings = new()
	{
		["Building_Small_1"] = (-7.23f, 5.23f, -12.23f, 17.0f),
		["Building_Medium_2_001"] = (-7.53f, 7.53f, -12.49f, 25.0f),
		["Building_Large_2"] = (-9.32f, 11.32f, -16.32f, 28.0f),
	};

	private Node3D _root;
	private Node3D _streets;
	private Node3D _blocks;
	private Node3D _props;
	private Node3D _gameplay;
	private Node3D _enemies;
	private readonly NavigationMeshSourceGeometryData3D _navSource = new();
	private readonly Dictionary<string, PackedScene> _scenes = new();
	private int _counter;

	public override void _Initialize()
	{
		try
		{
			Build();
		}
		catch (System.Exception e)
		{
			GD.PushError($"CityBuilder: {e}");
		}
		Quit(); // Siempre: una excepción no debe dejar el proceso colgado.
	}

	private void Build()
	{
		_root = new Level { Name = "City", IntroObjective = "" };
		_streets = Group("Streets");
		_blocks = Group("Blocks");
		_props = Group("Props");
		_gameplay = Group("Gameplay");
		_enemies = Group("Enemies");

		Atmosphere();
		Ground();
		StreetGrid();
		OuterRing();
		Taller();
		Mercado();
		Oficinas();
		Industrial();
		Puerto();
		PlazaCentral();
		Gates();
		RadioZones();
		StreetEnemies();
		Systems();
		BakeNavigation();
		Save();
		_root.Free();
	}

	// --- Ayudas de construcción ---

	private Node3D Group(string name)
	{
		var node = new Node3D { Name = name };
		Add(_root, node);
		return node;
	}

	private T Add<T>(Node parent, T node) where T : Node
	{
		parent.AddChild(node);
		node.Owner = _root;
		return node;
	}

	private PackedScene Scene(string path)
	{
		if (!_scenes.TryGetValue(path, out PackedScene scene))
		{
			scene = GD.Load<PackedScene>(path);
			_scenes[path] = scene;
		}
		return scene;
	}

	/// <summary>Instancia una escena guardándola como instancia (no como copia) en city.tscn.</summary>
	private Node3D Instance(Node parent, string path, Vector3 pos, float yawDeg = 0.0f, string name = null)
	{
		var node = Scene(path).Instantiate<Node3D>(PackedScene.GenEditState.Instance);
		node.Name = name ?? $"{path.GetFile().GetBaseName()}_{_counter++}";
		node.Position = pos;
		node.RotationDegrees = new Vector3(0, yawDeg, 0);
		return Add(parent, node);
	}

	private Node3D KitPiece(Node parent, string piece, Vector3 pos, float yawDeg = 0.0f) =>
		Instance(parent, Kit + piece + ".gltf", pos + Vector3.Up * Lift, yawDeg);

	/// <summary>Obstáculo para la navegación (caja en coordenadas del mundo).</summary>
	private void NavBox(Vector3 center, Vector3 size, float yawDeg = 0.0f)
	{
		var box = new BoxMesh { Size = size };
		_navSource.AddMesh(box, new Transform3D(Basis.FromEuler(new Vector3(0, Mathf.DegToRad(yawDeg), 0)), center));
	}

	/// <summary>Cuerpo estático con una caja, que también cuenta para la navegación.</summary>
	private StaticBody3D SolidBox(Node parent, string name, Vector3 center, Vector3 size, float yawDeg = 0.0f)
	{
		var body = Add(parent, new StaticBody3D { Name = name, Position = center, RotationDegrees = new Vector3(0, yawDeg, 0), CollisionLayer = Layers.World, CollisionMask = 0 });
		Add(body, new CollisionShape3D { Name = "Shape", Shape = new BoxShape3D { Size = size } });
		NavBox(center, size, yawDeg);
		return body;
	}

	private static Vector3 Cross(int c, int r) => new(c * P, 0, r * P);

	private static Vector3 BlockCenter(int c, int r) => new((c + 0.5f) * P, 0, (r + 0.5f) * P);

	private const float BlockSize = P - 2.0f * Kerb; // Interior de una manzana (30,66 m).

	// --- Ambiente ---

	private void Atmosphere()
	{
		var sky = new ProceduralSkyMaterial
		{
			SkyTopColor = new Color(0.22f, 0.27f, 0.45f),
			SkyHorizonColor = new Color(0.95f, 0.58f, 0.38f),
			GroundHorizonColor = new Color(0.55f, 0.4f, 0.35f),
			GroundBottomColor = new Color(0.12f, 0.1f, 0.12f),
			SunAngleMax = 20.0f,
		};
		var env = new Environment
		{
			BackgroundMode = Environment.BGMode.Sky,
			Sky = new Sky { SkyMaterial = sky },
			AmbientLightSource = Environment.AmbientSource.Sky,
			AmbientLightEnergy = 1.0f,
			TonemapMode = Environment.ToneMapper.Agx,
			TonemapExposure = 1.15f,
			GlowEnabled = true,
			GlowBlendMode = Environment.GlowBlendModeEnum.Additive,
			GlowBloom = 0.15f,
			GlowIntensity = 0.9f,
			// Niebla por profundidad: lo cercano a la cámara queda limpio y el fondo se funde con el cielo.
			FogEnabled = true,
			FogMode = Environment.FogModeEnum.Depth,
			FogDepthBegin = 130.0f,
			FogDepthEnd = 260.0f,
			FogLightColor = new Color(0.62f, 0.5f, 0.52f),
			FogSkyAffect = 0.0f,
			// El SSAO lo enciende Settings.ApplyQuality solo en Forward+ con calidad alta (Mobile no lo tiene).
			SsaoEnabled = false,
			SsaoIntensity = 1.6f,
		};
		Add(_root, new WorldEnvironment { Name = "WorldEnvironment", Environment = env });
		// Sol bajo de atardecer desde el suroeste: sombras largas que dibujan las calles.
		Add(_root, new DirectionalLight3D
		{
			Name = "Sun",
			RotationDegrees = new Vector3(-32, -120, 0),
			LightColor = new Color(1.0f, 0.84f, 0.68f),
			LightEnergy = 1.6f,
			ShadowEnabled = true,
			DirectionalShadowMaxDistance = 140.0f,
		});
	}

	private void Ground()
	{
		var mat = new StandardMaterial3D
		{
			AlbedoTexture = GD.Load<Texture2D>(Kit + "T_Concrete_Asphalt_BaseColor.png"),
			AlbedoColor = new Color(0.55f, 0.55f, 0.58f),
			Uv1Scale = new Vector3(80, 80, 80),
			Roughness = 0.9f,
		};
		var ground = Add(_root, new StaticBody3D { Name = "Ground", CollisionLayer = Layers.World, CollisionMask = 0 });
		Add(ground, new CollisionShape3D { Name = "Shape", Shape = new BoxShape3D { Size = new Vector3(600, 1, 600) }, Position = new Vector3(1.5f * P, -0.5f, P) });
		Add(ground, new MeshInstance3D { Name = "Mesh", Mesh = new PlaneMesh { Size = new Vector2(600, 600), Material = mat }, Position = new Vector3(1.5f * P, -0.02f, P) });
		// Suelo de la navegación: solo el área jugable.
		var floor = new PlaneMesh { Size = new Vector2(3 * P + 40, 2 * P + 40) };
		_navSource.AddMesh(floor, new Transform3D(Basis.Identity, new Vector3(1.5f * P, 0, P)));
	}

	// --- Calles ---

	private void StreetGrid()
	{
		for (int c = 0; c <= 3; c++)
		{
			for (int r = 0; r <= 2; r++)
			{
				KitPiece(_streets, "Street_4WayIntersection", Cross(c, r));
				var light = Add(_props, new StreetLight { Name = $"Farola_{c}_{r}" });
				light.Position = Cross(c, r) + new Vector3(Half - 1.0f, 0.15f, Half - 1.0f);
				light.RotationDegrees = new Vector3(0, 45, 0);
			}
		}
		for (int r = 0; r <= 2; r++)
			for (int c = 0; c < 3; c++)
				StreetSpan(Cross(c, r), Cross(c + 1, r), 0.0f);
		for (int c = 0; c <= 3; c++)
			for (int r = 0; r < 2; r++)
				StreetSpan(Cross(c, r), Cross(c, r + 1), 90.0f);
	}

	/// <summary>Cuatro tramos de 6 m entre dos cruces.</summary>
	private void StreetSpan(Vector3 a, Vector3 b, float yaw)
	{
		Vector3 dir = (b - a).Normalized();
		for (int i = 0; i < 4; i++)
			KitPiece(_streets, "Street_4Lane", a + dir * (Half + 3.0f + i * 6.0f), yaw);
	}

	/// <summary>Brazos exteriores cerrados con barricadas y una fila de edificios que enmarca la ciudad.</summary>
	private void OuterRing()
	{
		var ring = Group("Outskirts");
		// Brazos que salen de la ciudad: un tramo y una barricada fija.
		for (int c = 0; c <= 3; c++)
		{
			DeadEnd(ring, Cross(c, 0), Vector3.Forward);
			DeadEnd(ring, Cross(c, 2), Vector3.Back);
		}
		for (int r = 0; r <= 2; r++)
		{
			DeadEnd(ring, Cross(0, r), Vector3.Left);
			if (r < 1)
				DeadEnd(ring, Cross(3, r), Vector3.Right);
		}
		// Edificios de fondo con la fachada hacia las calles exteriores y el cuerpo hacia fuera de la
		// ciudad (el giro lleva +Z local a la dirección de la fachada). El lado este del puerto es agua.
		string[] kinds = { "Building_Medium_2_001", "Building_Large_2", "Building_Small_1" };
		int k = 0;
		for (int c = 0; c < 3; c++)
		{
			float x = (c + 0.5f) * P;
			PlaceBuilding(ring, kinds[k++ % 3], new Vector3(x - 9, 0, -Kerb), 0.0f);
			PlaceBuilding(ring, kinds[k++ % 3], new Vector3(x + 10, 0, -Kerb), 0.0f);
			PlaceBuilding(ring, kinds[k++ % 3], new Vector3(x - 9, 0, 2 * P + Kerb), 180.0f);
			PlaceBuilding(ring, kinds[k++ % 3], new Vector3(x + 10, 0, 2 * P + Kerb), 180.0f);
		}
		for (int r = 0; r < 2; r++)
		{
			float z = (r + 0.5f) * P;
			PlaceBuilding(ring, kinds[k++ % 3], new Vector3(-Kerb, 0, z - 9), 90.0f);
			PlaceBuilding(ring, kinds[k++ % 3], new Vector3(-Kerb, 0, z + 10), 90.0f);
		}
		PlaceBuilding(ring, "Building_Large_2", new Vector3(3 * P + Kerb, 0, 0.5f * P - 9), -90.0f);
		PlaceBuilding(ring, "Building_Small_1", new Vector3(3 * P + Kerb, 0, 0.5f * P + 10), -90.0f);
		// Agua del puerto al este de la calle V(3,1).
		var water = Add(ring, new MeshInstance3D
		{
			Name = "Agua",
			Mesh = new PlaneMesh { Size = new Vector2(80, 2 * P + 60), SubdivideWidth = 40, SubdivideDepth = 60 },
			MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://world/water.gdshader") },
			Position = new Vector3(3 * P + Kerb + 40, -0.6f, 1.5f * P),
		});
		water.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		// Muelle: borde de hormigón que impide caer al agua.
		SolidBox(ring, "Muelle", new Vector3(3 * P + Kerb + 0.6f, 0.4f, 1.25f * P), new Vector3(1.2f, 0.8f, 1.5f * P + 30));
		Add(ring, new MeshInstance3D
		{
			Name = "MuelleBorde",
			Mesh = new BoxMesh { Size = new Vector3(1.2f, 0.8f, 1.5f * P + 30) },
			MaterialOverride = new StandardMaterial3D { AlbedoTexture = GD.Load<Texture2D>(Kit + "T_Concrete_BaseColor.png"), AlbedoColor = new Color(0.6f, 0.58f, 0.55f), Uv1Scale = new Vector3(1, 1, 30) },
			Position = new Vector3(3 * P + Kerb + 0.6f, 0.4f, 1.25f * P),
		});
		// Muros invisibles alrededor del área jugable.
		float x0 = -Half - 6.5f, x1 = 3 * P + Kerb + 1.2f, z0 = -Half - 6.5f, z1 = 2 * P + Half + 6.5f;
		InvisibleWall(ring, new Vector3((x0 + x1) / 2, 4, z0), new Vector3(x1 - x0, 8, 1));
		InvisibleWall(ring, new Vector3((x0 + x1) / 2, 4, z1), new Vector3(x1 - x0, 8, 1));
		InvisibleWall(ring, new Vector3(x0, 4, (z0 + z1) / 2), new Vector3(1, 8, z1 - z0));
		InvisibleWall(ring, new Vector3(x1, 4, (z0 + z1) / 2), new Vector3(1, 8, z1 - z0));
	}

	private void DeadEnd(Node parent, Vector3 cross, Vector3 dir)
	{
		float yaw = Mathf.Abs(dir.X) > 0 ? 0.0f : 90.0f;
		KitPiece(_streets, "Street_4Lane", cross + dir * (Half + 3.0f), yaw);
		var b = Add(parent, new Barricade { Name = $"Cierre_{_counter++}", Width = 18.0f });
		b.Position = cross + dir * (Half + 5.0f);
		b.RotationDegrees = new Vector3(0, Mathf.Abs(dir.X) > 0 ? 90.0f : 0.0f, 0);
		NavBox(b.Position + Vector3.Up * 1.2f, new Vector3(18.0f, 2.4f, 1.6f), b.RotationDegrees.Y);
	}

	private void InvisibleWall(Node parent, Vector3 center, Vector3 size)
	{
		var body = Add(parent, new StaticBody3D { Name = $"Limite_{_counter++}", Position = center, CollisionLayer = Layers.World, CollisionMask = 0 });
		Add(body, new CollisionShape3D { Name = "Shape", Shape = new BoxShape3D { Size = size } });
	}

	/// <summary>
	/// Coloca un edificio del kit con su fachada (z local ≈ 0,3) sobre <paramref name="front"/> y
	/// mirando hacia fuera según el giro (0 = mira a +Z). Añade su caja de colisión.
	/// </summary>
	private void PlaceBuilding(Node parent, string kind, Vector3 front, float yaw)
	{
		(float x0, float x1, float z0, float h) = Buildings[kind];
		var basis = Basis.FromEuler(new Vector3(0, Mathf.DegToRad(yaw), 0));
		// El origen del modelo queda en el centro de la fachada desplazado por su asimetría en X.
		Vector3 origin = front - basis * new Vector3((x0 + x1) / 2.0f, 0, 0.3f);
		Node3D model = Instance(parent, Kit + kind + ".gltf", origin + Vector3.Up * Lift, yaw);
		Vector3 localCenter = new((x0 + x1) / 2.0f, h / 2.0f, (z0 + 0.3f) / 2.0f);
		Vector3 size = new(x1 - x0, h, 0.3f - z0);
		var body = Add(model, new StaticBody3D { Name = "Colision", CollisionLayer = Layers.World, CollisionMask = 0 });
		Add(body, new CollisionShape3D { Name = "Shape", Shape = new BoxShape3D { Size = size }, Position = localCenter });
		Add(model, new BuildingFader { Name = "Fader" });
		NavBox(origin + basis * localCenter, size, yaw);
	}

	// --- Manzanas ---

	private void BlockFloor(Node parent, int c, int r, string texture, Color tint, float tile = 4.0f)
	{
		var mat = new StandardMaterial3D
		{
			AlbedoTexture = GD.Load<Texture2D>(Kit + texture),
			AlbedoColor = tint,
			Uv1Scale = new Vector3(BlockSize / tile, BlockSize / tile, 1),
			Roughness = 0.85f,
		};
		Add(parent, new MeshInstance3D
		{
			Name = "Suelo",
			Mesh = new PlaneMesh { Size = new Vector2(BlockSize + 0.5f, BlockSize + 0.5f), Material = mat },
			Position = BlockCenter(c, r) + Vector3.Up * 0.14f,
		});
	}

	/// <summary>Muro de bloques de hormigón a lo largo de un lado de una manzana, con un hueco opcional.</summary>
	private void Wall(Node parent, Vector3 from, Vector3 to, float gapCenter = -1.0f, float gapWidth = 0.0f)
	{
		Vector3 dir = (to - from).Normalized();
		float length = from.DistanceTo(to);
		float yaw = Mathf.RadToDeg(Mathf.Atan2(-dir.Z, dir.X));
		void Segment(float a, float b)
		{
			if (b - a < 1.0f)
				return;
			var w = Add(parent, new Barricade { Name = $"Muro_{_counter++}", Width = b - a });
			w.Position = from + dir * ((a + b) / 2.0f) + Vector3.Up * Lift;
			w.RotationDegrees = new Vector3(0, yaw, 0);
			NavBox(w.Position + Vector3.Up * 1.2f, new Vector3(b - a, 2.4f, 1.6f), yaw);
		}
		if (gapCenter < 0)
		{
			Segment(0, length);
			return;
		}
		Segment(0, gapCenter - gapWidth / 2.0f);
		Segment(gapCenter + gapWidth / 2.0f, length);
	}

	private Vector3 Corner(int c, int r, float sx, float sz) =>
		BlockCenter(c, r) + new Vector3(sx * BlockSize / 2.0f, 0, sz * BlockSize / 2.0f);

	private void ZoneTriggerAt(Node parent, string name, Vector3 center, Vector3 size, string zone, string objective = "", string channel = "", string dialogue = "", string radio = "")
	{
		var z = Add(parent, new ZoneTrigger { Name = name, ZoneName = zone, Objective = objective, Channel = channel, Dialogue = dialogue, Size = size, Radio = radio });
		z.Position = center;
	}

	/// <summary>Comentarios de radio de Chispa al pasar por las calles (no detienen la partida).</summary>
	private void RadioZones()
	{
		var g = Group("Radio");
		ZoneTriggerAt(g, "RadioCalleSalida", Cross(0, 1) + new Vector3(Half + 12, 0, 0), new Vector3(24, 6, 18), "",
			radio: "chispa|¡Cuidado, exploradores! Cuando se agachan y brillan en naranja, van a embestir: esquiva con Espacio.");
		ZoneTriggerAt(g, "RadioMercado", Cross(0, 0) + new Vector3(0, 0, Half + 12), new Vector3(18, 6, 24), "",
			radio: "chispa|Cargo tiene su puesto en el Mercado, junto a la entrada oeste. Dile que vas de mi parte.");
		ZoneTriggerAt(g, "RadioAvenida", Cross(1, 0) + new Vector3(Half + 8, 0, 0), new Vector3(16, 6, 18), "",
			radio: "chispa|Ese luchador lleva escudo frontal. Rodéalo, espera a que falle el golpe o apágalo con el pulso.");
		ZoneTriggerAt(g, "RadioIndustrial", Cross(2, 0) + new Vector3(Half + 8, 0, 0), new Vector3(16, 6, 18), "",
			radio: "chispa|¡Tanques! Si ves un círculo rojo en el suelo, sal de él. Y los obuses se pueden derribar a tiros.");
		ZoneTriggerAt(g, "RadioPuerto", Cross(3, 1) + new Vector3(0, 0, -Half - 6), new Vector3(18, 6, 12), "",
			radio: "chispa|El Vigía está entre los contenedores del muelle. No parece hostil... échale un vistazo.");
		ZoneTriggerAt(g, "RadioCalleSur", Cross(0, 2) + new Vector3(Half + 8, 0, 0), new Vector3(16, 6, 18), "",
			radio: "chispa|Por aquí hay chatarra suelta... y algún guardián. Ojo, que gira despacio: rodéalo.");
	}

	private void Taller()
	{
		var b = Add(_blocks, new Node3D { Name = "Taller" });
		BlockFloor(b, 0, 1, "T_Concrete_BaseColor.png", new Color(0.7f, 0.68f, 0.65f));
		// Recinto cerrado: la salida está en el lado norte y la tapa una barricada que solo cede a explosiones.
		Wall(b, Corner(0, 1, -1, -1), Corner(0, 1, 1, -1), BlockSize / 2.0f, 10.0f);
		Wall(b, Corner(0, 1, -1, 1), Corner(0, 1, 1, 1));
		Wall(b, Corner(0, 1, -1, -1), Corner(0, 1, -1, 1));
		Wall(b, Corner(0, 1, 1, -1), Corner(0, 1, 1, 1));
		var gate = Add(b, new Barricade { Name = "BarricadaTutorial", Width = 10.0f, Destructible = true, MaxHealth = 12, Channel = "tutorial" });
		gate.Position = Corner(0, 1, 0, -1) + Vector3.Up * Lift;
		gate.AddToGroup("tutorial_barricade", true);
		var barrel = Add(b, new ExplosiveBarrel { Name = "BarrilTutorial", Hint = "¡Dispárame!" });
		barrel.Position = Corner(0, 1, 0, -1) + new Vector3(3.5f, Lift, 2.5f);
		var barrel2 = Add(b, new ExplosiveBarrel { Name = "BarrilPrueba" });
		barrel2.Position = BlockCenter(0, 1) + new Vector3(-8, Lift, -6);
		// Taller al fondo, con la fachada hacia el patio.
		PlaceBuilding(b, "Building_Small_1", Corner(0, 1, -0.35f, 1) + new Vector3(0, 0, -12.6f), 180.0f);
		foreach (Vector3 offset in new[] { new Vector3(8, 0, 8), new Vector3(11, 0, 4), new Vector3(10, 0, 10) })
			Add(b, new Crate { Name = $"Caja_{_counter++}", Size = new Vector3(2.0f, 1.6f, 2.0f), Tint = new Color(0.45f, 0.4f, 0.3f), Position = BlockCenter(0, 1) + offset + Vector3.Up * Lift });
		var chispa = Add(_gameplay, new Npc { Name = "Chispa", RobotId = "chispa", Dialogue = "intro", Prompt = "Hablar con Chispa", DisplayName = "Chispa" });
		chispa.Position = BlockCenter(0, 1) + new Vector3(2, Lift, -4);
		chispa.RotationDegrees = new Vector3(0, 30, 0);
		var station = Add(_gameplay, new ChargeStation { Name = "EstacionTaller", StationName = "Estación del taller" });
		station.Position = BlockCenter(0, 1) + new Vector3(6, Lift, 6);
		ZoneTriggerAt(_gameplay, "ZonaTaller", BlockCenter(0, 1), new Vector3(BlockSize, 6, BlockSize), "El Taller");
	}

	private void Mercado()
	{
		var b = Add(_blocks, new Node3D { Name = "Mercado" });
		BlockFloor(b, 0, 0, "T_MarbleFloor_BaseColor.png", new Color(0.85f, 0.82f, 0.78f), 2.0f);
		// Fachada de comercios en el lado sur (hacia la calle de salida del taller).
		PlaceBuilding(b, "Building_Small_1", Corner(0, 0, -0.42f, 1), 0.0f);
		PlaceBuilding(b, "Building_Small_1", Corner(0, 0, 0.42f, 1), 0.0f);
		for (int i = 0; i < 4; i++)
		{
			float x = -10 + i * 6.5f;
			Add(b, new Crate { Name = $"Puesto_{i}", Size = new Vector3(2.6f, 1.2f, 1.6f), Tint = i % 2 == 0 ? new Color(0.2f, 0.45f, 0.6f) : new Color(0.65f, 0.35f, 0.2f), Position = BlockCenter(0, 0) + new Vector3(x, Lift, -11) });
		}
		foreach (Vector3 o in new[] { new Vector3(-12, 0, -2), new Vector3(12, 0, -2) })
			KitPiece(b, "Prop_Planter_Single", BlockCenter(0, 0) + o);
		var relay = Add(_gameplay, new Relay { Name = "RepetidorMercado", RelayId = "mercado", DisplayName = "Repetidor del Mercado", Waves = "0:recon*2;12:spider*1;22:recon*2", UploadTime = 28.0f });
		relay.Position = BlockCenter(0, 0) + new Vector3(0, Lift, -3);
		var cargo = Add(_gameplay, new Npc { Name = "Cargo", RobotId = "cargo", Dialogue = "cargo", Prompt = "Comerciar con Cargo", DisplayName = "Cargo" });
		cargo.Position = BlockCenter(0, 0) + new Vector3(-11.5f, Lift, -8);
		cargo.RotationDegrees = new Vector3(0, -60, 0);
		var station = Add(_gameplay, new ChargeStation { Name = "EstacionMercado", StationName = "Estación del Mercado" });
		station.Position = BlockCenter(0, 0) + new Vector3(-11, Lift, -2);
		ZoneTriggerAt(_gameplay, "ZonaMercado", BlockCenter(0, 0), new Vector3(BlockSize, 6, BlockSize), "El Mercado");
		Enemy(_enemies, "guardian", BlockCenter(0, 0) + new Vector3(8, 0, -9), 200);
		Enemy(_enemies, "recon", BlockCenter(0, 0) + new Vector3(6, 0, 0), 150);
		Enemy(_enemies, "recon", BlockCenter(0, 0) + new Vector3(-5, 0, -1), 210);
	}

	private void Oficinas()
	{
		var b = Add(_blocks, new Node3D { Name = "Oficinas" });
		BlockFloor(b, 1, 0, "T_Concrete_BaseColor.png", new Color(0.6f, 0.6f, 0.62f));
		PlaceBuilding(b, "Building_Large_2", Corner(1, 0, -0.1f, -1), 180.0f);
		PlaceBuilding(b, "Building_Medium_2_001", Corner(1, 0, 0.1f, 1), 0.0f);
	}

	private void Industrial()
	{
		var b = Add(_blocks, new Node3D { Name = "Industrial" });
		BlockFloor(b, 2, 0, "T_Dirt_BaseColor.png", new Color(0.75f, 0.7f, 0.62f), 6.0f);
		// Patio vallado con la entrada al norte.
		Wall(b, Corner(2, 0, -1, -1), Corner(2, 0, 1, -1), BlockSize / 2.0f, 12.0f);
		Wall(b, Corner(2, 0, -1, 1), Corner(2, 0, 1, 1));
		Wall(b, Corner(2, 0, -1, -1), Corner(2, 0, -1, 1));
		Wall(b, Corner(2, 0, 1, -1), Corner(2, 0, 1, 1));
		Color[] colors = { new(0.7f, 0.22f, 0.15f), new(0.18f, 0.35f, 0.6f), new(0.25f, 0.5f, 0.3f), new(0.8f, 0.55f, 0.15f) };
		Vector3[] spots = { new(-10, 0, 6), new(-10, 0, 10), new(10, 0, 7), new(-3, 0, 11), new(11, 0, -6) };
		for (int i = 0; i < spots.Length; i++)
		{
			var crate = Add(b, new Crate { Name = $"Contenedor_{i}", Tint = colors[i % colors.Length], Size = i % 2 == 0 ? new Vector3(6, 2.6f, 2.6f) : new Vector3(2.6f, 2.6f, 6) });
			crate.Position = BlockCenter(2, 0) + spots[i] + Vector3.Up * Lift;
			NavBox(crate.Position + Vector3.Up * 1.3f, crate.Size);
		}
		for (int i = 0; i < 3; i++)
		{
			var barrel = Add(b, new ExplosiveBarrel { Name = $"Barril_{i}" });
			barrel.Position = BlockCenter(2, 0) + new Vector3(-6 + i * 1.6f, Lift, -9);
		}
		var relay = Add(_gameplay, new Relay { Name = "RepetidorIndustrial", RelayId = "industrial", DisplayName = "Repetidor industrial", Waves = "0:recon*2;10:spider*2;20:tank*1;28:recon*2", UploadTime = 32.0f });
		relay.Position = BlockCenter(2, 0) + new Vector3(2, Lift, 0);
		var station = Add(_gameplay, new ChargeStation { Name = "EstacionIndustrial", StationName = "Estación industrial" });
		station.Position = Corner(2, 0, 0, -1) + new Vector3(-9, Lift, 4);
		ZoneTriggerAt(_gameplay, "ZonaIndustrial", BlockCenter(2, 0), new Vector3(BlockSize, 6, BlockSize), "Polígono Industrial");
		Enemy(_enemies, "tank", BlockCenter(2, 0) + new Vector3(4, 0, 9), 180);
		Enemy(_enemies, "guardian", BlockCenter(2, 0) + new Vector3(-11, 0, -2), 90);
		Enemy(_enemies, "guardian", BlockCenter(2, 0) + new Vector3(12, 0, 2), -90);
		Enemy(_enemies, "spider", BlockCenter(2, 0) + new Vector3(0, 0, 6), 180);
	}

	private void Puerto()
	{
		var b = Add(_blocks, new Node3D { Name = "Puerto" });
		BlockFloor(b, 2, 1, "T_Concrete_BaseColor.png", new Color(0.55f, 0.58f, 0.6f));
		Color[] colors = { new(0.18f, 0.35f, 0.6f), new(0.7f, 0.22f, 0.15f), new(0.8f, 0.55f, 0.15f), new(0.25f, 0.5f, 0.3f) };
		Vector3[] spots = { new(-10, 0, -9), new(-10, 0, -6), new(9, 0, 9), new(12, 0, -4), new(-11, 0, 10), new(3, 0, 12) };
		for (int i = 0; i < spots.Length; i++)
		{
			var crate = Add(b, new Crate { Name = $"Contenedor_{i}", Tint = colors[i % colors.Length], Size = i % 3 == 0 ? new Vector3(6, 2.6f, 2.6f) : new Vector3(2.6f, 2.6f, 6) });
			crate.Position = BlockCenter(2, 1) + spots[i] + Vector3.Up * Lift;
			NavBox(crate.Position + Vector3.Up * 1.3f, crate.Size);
		}
		// Contenedores apilados: un segundo piso para que el puerto tenga altura.
		Add(b, new Crate { Name = "ContenedorAlto", Tint = colors[2], Size = new Vector3(6, 2.6f, 2.6f), Position = BlockCenter(2, 1) + new Vector3(-10, 2.75f, -9) });
		var relay = Add(_gameplay, new Relay { Name = "RepetidorPuerto", RelayId = "puerto", DisplayName = "Repetidor del Puerto", Waves = "0:spider*1,recon*2;11:fighter*1,recon*1;21:tank*1,spider*1;30:recon*2", UploadTime = 34.0f });
		relay.Position = BlockCenter(2, 1) + new Vector3(0, Lift, 1);
		var vigia = Add(_gameplay, new Npc { Name = "Vigia", RobotId = "guardian", Dialogue = "vigia", Prompt = "Examinar al Vigía", DisplayName = "Vigía", Once = true, DoneFlag = "vigia_choice" });
		vigia.Position = BlockCenter(2, 1) + new Vector3(10, Lift, 4);
		vigia.RotationDegrees = new Vector3(0, -120, 0);
		var station = Add(_gameplay, new ChargeStation { Name = "EstacionPuerto", StationName = "Estación del Puerto" });
		station.Position = Cross(3, 1) + new Vector3(-6, 0, 6);
		ZoneTriggerAt(_gameplay, "ZonaPuerto", BlockCenter(2, 1), new Vector3(BlockSize + 6, 6, BlockSize + 6), "El Puerto");
		Enemy(_enemies, "fighter", BlockCenter(2, 1) + new Vector3(-4, 0, -10), 0);
		Enemy(_enemies, "guardian", BlockCenter(2, 1) + new Vector3(-6, 0, 6), 45);
		Enemy(_enemies, "spider", BlockCenter(2, 1) + new Vector3(6, 0, -8), 0);
	}

	private void PlazaCentral()
	{
		var b = Add(_blocks, new Node3D { Name = "PlazaCentral" });
		BlockFloor(b, 1, 1, "T_MarbleFloor_BaseColor.png", new Color(0.9f, 0.86f, 0.82f), 3.0f);
		Vector3 c = BlockCenter(1, 1);
		var arena = Add(_gameplay, new Node3D { Name = "ArenaJefe", Position = c });
		arena.AddToGroup("boss_arena", true);
		foreach (Vector3 o in new[] { new Vector3(-11, 0, -11), new Vector3(11, 0, -11), new Vector3(-11, 0, 11), new Vector3(11, 0, 11) })
			KitPiece(b, "Prop_Planter_Single", c + o);
		// Sellos de energía en los cuatro bordes de la plaza: caen con los tres repetidores.
		float hs = BlockSize / 2.0f + 0.5f;
		SealBarrier(b, "SelloNorte", c + new Vector3(0, 0, -hs), 0.0f, BlockSize);
		SealBarrier(b, "SelloSur", c + new Vector3(0, 0, hs), 0.0f, BlockSize);
		SealBarrier(b, "SelloOeste", c + new Vector3(-hs, 0, 0), 90.0f, BlockSize);
		SealBarrier(b, "SelloEste", c + new Vector3(hs, 0, 0), 90.0f, BlockSize);
		// Muros de la arena (a mitad de las calles que rodean la plaza): se encienden al empezar la pelea.
		float ha = P / 2.0f;
		foreach ((string name, Vector3 pos, float yaw) in new[] { ("ArenaN", new Vector3(0, 0, -ha), 0.0f), ("ArenaS", new Vector3(0, 0, ha), 0.0f), ("ArenaO", new Vector3(-ha, 0, 0), 90.0f), ("ArenaE", new Vector3(ha, 0, 0), 90.0f) })
		{
			var w = Add(b, new Barrier { Name = name, Width = P, Height = 6.0f, StartsOpen = true, CloseChannel = "boss_lock", Channel = "boss_defeated", Tint = new Color(1.0f, 0.2f, 0.4f) });
			w.Position = c + pos;
			w.RotationDegrees = new Vector3(0, yaw, 0);
		}
		Instance(_enemies, "res://enemies/golem.tscn", c + new Vector3(0, 0, -6), 0.0f, "Golem");
		ZoneTriggerAt(_gameplay, "EntradaArena", c, new Vector3(BlockSize - 6, 6, BlockSize - 6), "Plaza Central", channel: "boss_lock", dialogue: "boss_intro");
		var station = Add(_gameplay, new ChargeStation { Name = "EstacionPlaza", StationName = "Estación de la plaza" });
		station.Position = Cross(1, 1) + new Vector3(-5, 0, 6);
	}

	private void SealBarrier(Node parent, string name, Vector3 pos, float yaw, float width)
	{
		var s = Add(parent, new Barrier { Name = name, Width = width, Height = 7.0f, Channel = "relays_all", Tint = new Color(0.8f, 0.3f, 1.0f) });
		s.Position = pos + Vector3.Up * Lift;
		s.RotationDegrees = new Vector3(0, yaw, 0);
	}

	// --- Barreras de progresión ---

	private void Gates()
	{
		var g = Group("Gates");
		// G2: avenida norte, al este del cruce I(1,0). Se abre con el repetidor del Mercado.
		GateAcross(g, "BarreraAvenida", Cross(1, 0) + new Vector3(Half + 1.0f, 0, 0), 90.0f, "relay_mercado", "¡La barrera de la avenida norte ha caído!");
		// G3: los cuatro accesos al sudeste. Se abren con el repetidor industrial.
		GateAcross(g, "BarreraV20", Cross(2, 1) + new Vector3(0, 0, -Half - 1.0f), 0.0f, "relay_industrial", "¡Las barreras del sudeste han caído!");
		GateAcross(g, "BarreraV30", Cross(3, 1) + new Vector3(0, 0, -Half - 1.0f), 0.0f, "relay_industrial", "");
		GateAcross(g, "BarreraH11", Cross(1, 1) + new Vector3(Half + 1.0f, 0, 0), 90.0f, "relay_industrial", "");
		GateAcross(g, "BarreraH12", Cross(1, 2) + new Vector3(Half + 1.0f, 0, 0), 90.0f, "relay_industrial", "");
	}

	private void GateAcross(Node parent, string name, Vector3 pos, float yaw, string channel, string message)
	{
		var barrier = Add(parent, new Barrier { Name = name, Width = 2 * Kerb, Height = 5.0f, Channel = channel, OpenMessage = message });
		barrier.Position = pos;
		barrier.RotationDegrees = new Vector3(0, yaw, 0);
	}

	// --- Enemigos ---

	private Enemy Enemy(Node parent, string kind, Vector3 pos, float yaw, Vector3[] patrol = null)
	{
		var e = (Enemy)Instance(parent, $"res://enemies/{kind}.tscn", pos, yaw, $"{kind}_{_counter++}");
		if (patrol == null)
			return e;
		var path = Add(parent, new Node3D { Name = $"Ruta_{e.Name}" });
		for (int i = 0; i < patrol.Length; i++)
			Add(path, new Marker3D { Name = $"P{i}", Position = patrol[i] });
		e.PatrolPath = e.GetPathTo(path);
		return e;
	}

	private void StreetEnemies()
	{
		// Calle de salida del taller (H(0,1)): dos exploradores patrullando de cruce a cruce.
		Vector3 a = Cross(0, 1) + new Vector3(Half + 4, 0, -2), b = Cross(1, 1) + new Vector3(-Half - 4, 0, 2);
		Enemy(_enemies, "recon", a, 90, new[] { a, b });
		Enemy(_enemies, "recon", b, -90, new[] { b, a });
		// Calle oeste del Mercado (V(0,0)).
		Enemy(_enemies, "spider", Cross(0, 0) + new Vector3(0, 0, Half + 10), 0);
		// Avenida norte (H(1,0)), tras la barrera G2.
		Vector3 c = Cross(1, 0) + new Vector3(Half + 8, 0, 3), d = Cross(2, 0) + new Vector3(-Half - 4, 0, -3);
		Enemy(_enemies, "fighter", c + new Vector3(4, 0, 0), -90, new[] { c, d });
		Enemy(_enemies, "spider", d, -90);
		Enemy(_enemies, "spider", Cross(2, 0) + new Vector3(-Half - 10, 0, 4), -90);
		Enemy(_enemies, "recon", Cross(2, 0) + new Vector3(4, 0, -4), 180);
		Enemy(_enemies, "recon", Cross(2, 0) + new Vector3(-4, 0, 4), 180);
		// Camino al puerto (V(3,0) e I(3,1)).
		Enemy(_enemies, "spider", Cross(3, 0) + new Vector3(0, 0, Half + 12), 0);
		Enemy(_enemies, "fighter", Cross(3, 1), 0);
		Enemy(_enemies, "tank", Cross(2, 2) + new Vector3(4, 0, 0), -45);
		// Calle sur (H(0,2)): ruta opcional con chatarra.
		Enemy(_enemies, "recon", Cross(0, 2) + new Vector3(Half + 10, 0, 0), 90);
		Enemy(_enemies, "guardian", Cross(1, 2) + new Vector3(-Half - 3, 0, 3), -90);
	}

	// --- Sistemas del nivel ---

	private void Systems()
	{
		// En el patio del taller, fuera del edificio (que ocupa el cuadrante suroeste del recinto).
		Vector3 start = BlockCenter(0, 1) + new Vector3(6, 0, -1);
		Instance(_root, "res://player/player.tscn", start, 180.0f, "Player");
		var cam = Add(_root, new CameraRig { Name = "CameraRig" });
		cam.TargetPath = "../Player";
		Add(_root, new FxDirector { Name = "FxDirector" });
		Add(_root, new FeelDirector { Name = "FeelDirector" });
		Add(_root, new AudioDirector { Name = "AudioDirector" });
		Add(_root, new StoryDirector { Name = "StoryDirector" });
		Add(_root, new Hud { Name = "Hud" });
		Add(_root, new TouchControls { Name = "TouchControls" });
		if (ResourceLoader.Exists("res://ui/menus.tscn"))
		{
			var menus = Scene("res://ui/menus.tscn").Instantiate<Node>(PackedScene.GenEditState.Instance);
			menus.Name = "Menus";
			Add(_root, menus);
		}
	}

	private void BakeNavigation()
	{
		var mesh = new NavigationMesh
		{
			CellSize = 0.25f,
			CellHeight = 0.25f,
			AgentRadius = 1.5f,
			AgentHeight = 4.0f,
			AgentMaxClimb = 0.5f,
			RegionMinSize = 4.0f,
		};
		ulong t = Time.GetTicksMsec();
		NavigationServer3D.BakeFromSourceGeometryData(mesh, _navSource);
		GD.Print($"Navegación: {mesh.GetPolygonCount()} polígonos en {Time.GetTicksMsec() - t} ms");
		ResourceSaver.Save(mesh, NavPath);
		var region = Add(_root, new NavigationRegion3D { Name = "Navigation", NavigationMesh = GD.Load<NavigationMesh>(NavPath) });
	}

	private void Save()
	{
		var packed = new PackedScene();
		Error err = packed.Pack(_root);
		if (err != Error.Ok)
		{
			GD.PushError($"No se pudo empaquetar la ciudad: {err}");
			return;
		}
		err = ResourceSaver.Save(packed, ScenePath);
		GD.Print(err == Error.Ok ? $"Guardado {ScenePath} ({_counter} piezas numeradas)" : $"Error al guardar: {err}");
	}
}
