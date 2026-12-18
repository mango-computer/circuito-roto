using System;
using System.Collections.Generic;
using Godot;

/// <summary>Definición de un robot en data/robots.json.</summary>
public sealed class RobotDef
{
	public string File { get; set; }
	public float Voxel { get; set; } = 0.075f;
	public string Rig { get; set; } = "none";
	public int Hip { get; set; }
	public float Span { get; set; } = 999.0f;
	/// <summary>Cuartos de vuelta para que el robot mire a -Z (algunos se modelaron de lado o de espaldas).</summary>
	public int Turns { get; set; }
}

/// <summary>Una pieza del robot ya mallada: dónde va su pivote (en metros, espacio del robot) y su malla.</summary>
public sealed record RobotPart(string Name, ArrayMesh Mesh, Vector3 Pivot);

/// <summary>Todas las piezas de un robot y sus medidas.</summary>
public sealed class RobotMeshes
{
	public RobotDef Def { get; init; }
	public VoxModel Model { get; init; }
	public VoxAxes Axes { get; init; }
	public RobotPart Torso { get; init; }
	public List<RobotPart> Legs { get; } = new();
	public float Height { get; init; }
	public float Radius { get; init; }
	public float HipHeight { get; init; }
	/// <summary>Centro del modelo en celdas de Godot; las mallas se colocan respecto a él.</summary>
	public Vector3 Origin { get; init; }
}

/// <summary>
/// Carga los robots de vóxeles una sola vez y reparte sus mallas. Separa piernas y torso por la
/// altura de la cadera para que el torso pueda apuntar mientras las piernas caminan.
/// </summary>
public static class RobotLibrary
{
	private const string DefsPath = "res://data/robots.json";
	private const string ModelsDir = "res://assets/robots/";

	private static Dictionary<string, RobotDef> _defs;
	private static readonly Dictionary<string, RobotMeshes> Cache = new();

	public static IReadOnlyDictionary<string, RobotDef> Defs =>
		_defs ??= JsonData.Load<Dictionary<string, RobotDef>>(DefsPath) ?? new Dictionary<string, RobotDef>();

	public static RobotMeshes Get(string id)
	{
		if (Cache.TryGetValue(id, out RobotMeshes cached))
			return cached;
		if (!Defs.TryGetValue(id, out RobotDef def))
			throw new ArgumentException($"Robot desconocido: {id}");
		RobotMeshes built = PerfProbe.Measure($"mallas del robot {id}", () => Build(def));
		Cache[id] = built;
		return built;
	}

	private static RobotMeshes Build(RobotDef def)
	{
		VoxModel model = VoxModel.Load(ModelsDir + def.File);
		float s = def.Voxel;
		var axes = new VoxAxes(model, def.Turns);
		// Centro en planta y suelo en y = 0 (celdas de Godot).
		var origin = new Vector3(axes.Width / 2.0f, 0.0f, axes.Depth / 2.0f);
		Vector3I Cell(Voxel v) => axes.Cell(v);
		bool IsLeg(Voxel v)
		{
			if (def.Rig == "none" || v.Z >= def.Hip)
				return false;
			Vector3I c = Cell(v);
			return Mathf.Abs(c.X + 0.5f - origin.X) <= def.Span;
		}

		var hipPivot = new Vector3(0.0f, def.Hip, 0.0f);
		var result = new RobotMeshes
		{
			Def = def,
			Model = model,
			Axes = axes,
			Origin = origin,
			Height = model.SizeZ * s,
			Radius = Mathf.Max(model.SizeX, model.SizeY) * 0.5f * s,
			HipHeight = def.Rig == "none" ? 0.0f : def.Hip * s,
			Torso = new RobotPart("Torso", VoxMesher.Build(model, axes, v => !IsLeg(v), origin + hipPivot, s), hipPivot * s),
		};

		// Cada pierna (o pata) es una pieza con el pivote en la cadera, encima de su centro.
		// Biped: izquierda (-X) y derecha. Quad: delante (-Z) y detrás, izquierda y derecha.
		Func<Vector3I, int> groupOf = def.Rig switch
		{
			"biped" => c => c.X + 0.5f < origin.X ? 0 : 1,
			"quad" => c => (c.X + 0.5f < origin.X ? 0 : 1) + (c.Z + 0.5f < origin.Z ? 0 : 2),
			_ => null,
		};
		if (groupOf == null)
			return result;
		string[] names = def.Rig == "biped" ? new[] { "LegL", "LegR" } : new[] { "LegFL", "LegFR", "LegBL", "LegBR" };
		for (int g = 0; g < names.Length; g++)
		{
			int group = g;
			Vector3 sum = Vector3.Zero;
			int count = 0;
			foreach (Voxel v in model.Voxels)
			{
				if (IsLeg(v) && groupOf(Cell(v)) == group)
				{
					sum += Cell(v);
					count++;
				}
			}
			if (count == 0)
				continue;
			Vector3 centroid = sum / count + new Vector3(0.5f, 0.0f, 0.5f);
			var pivot = new Vector3(centroid.X, def.Hip, centroid.Z);
			ArrayMesh mesh = VoxMesher.Build(model, axes, v => IsLeg(v) && groupOf(Cell(v)) == group, pivot, s);
			result.Legs.Add(new RobotPart(names[g], mesh, (pivot - origin) * s));
		}
		return result;
	}
}
