using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Paso de coordenadas de MagicaVoxel a celdas de Godot: z pasa a ser la altura, el frente queda
/// en -Z y no hay espejo. <see cref="Turns"/> gira el modelo en cuartos de vuelta (sentido antihorario
/// visto desde arriba) para los robots que se modelaron mirando a otro lado.
/// </summary>
public readonly struct VoxAxes
{
	public int Turns { get; }
	public int Width { get; }
	public int Depth { get; }
	private readonly int _sizeX;
	private readonly int _sizeY;

	public VoxAxes(VoxModel model, int turns)
	{
		Turns = ((turns % 4) + 4) % 4;
		_sizeX = model.SizeX;
		_sizeY = model.SizeY;
		bool odd = Turns % 2 == 1;
		Width = odd ? model.SizeY : model.SizeX;
		Depth = odd ? model.SizeX : model.SizeY;
	}

	public Vector3I Cell(Voxel v)
	{
		// Estos robots miran a +y en MagicaVoxel.
		var c = new Vector3I(v.X, v.Z, _sizeY - 1 - v.Y);
		int w = _sizeX;
		for (int i = 0; i < Turns; i++)
		{
			c = new Vector3I(c.Z, c.Y, w - 1 - c.X); // +90°: lo que miraba a +X pasa a mirar a -Z.
			w = w == _sizeX ? _sizeY : _sizeX;
		}
		return c;
	}
}

/// <summary>
/// Convierte vóxeles en una ArrayMesh: solo genera las caras que no tocan otro vóxel de la misma pieza.
/// Una superficie por tipo de material (plástico, metal, emisivo), cada una con su material compartido.
/// Los ejes se convierten con <see cref="VoxAxes"/> (Godot: y arriba, el robot mira a -Z).
/// </summary>
public static class VoxMesher
{
	private static readonly Vector3I[] Normals =
	{
		Vector3I.Right, Vector3I.Left, Vector3I.Up, Vector3I.Down, Vector3I.Back, Vector3I.Forward,
	};

	private static Material[] _materials;
	private static Dictionary<Material, Material> _stencilVariants;

	/// <summary>Los tres materiales compartidos por todos los robots (orden de VoxMaterialKind).</summary>
	public static Material[] SharedMaterials => _materials ??= MakeSet("res://voxel/voxel.gdshader");

	/// <summary>Variante de un material compartido que marca el búfer de plantilla (para la silueta del jugador).</summary>
	public static Material StencilVariant(Material shared)
	{
		if (_stencilVariants == null)
		{
			_stencilVariants = new Dictionary<Material, Material>();
			Material[] stencil = MakeSet("res://voxel/voxel_stencil.gdshader");
			for (int i = 0; i < stencil.Length; i++)
				_stencilVariants[SharedMaterials[i]] = stencil[i];
		}
		return _stencilVariants.TryGetValue(shared, out Material m) ? m : shared;
	}

	private static Material[] MakeSet(string shader) => new[]
	{
		MakeMaterial(shader, 0.0f, 0.8f, 0.0f),
		MakeMaterial(shader, 0.65f, 0.35f, 0.0f),
		MakeMaterial(shader, 0.0f, 0.5f, 4.0f),
	};

	/// <summary>
	/// Genera la malla de los vóxeles que pasan el filtro. <paramref name="origin"/> (en celdas de Godot)
	/// queda en el punto (0,0,0) de la malla; <paramref name="voxelSize"/> son los metros por vóxel.
	/// </summary>
	public static ArrayMesh Build(VoxModel model, VoxAxes axes, Func<Voxel, bool> filter, Vector3 origin, float voxelSize)
	{
		var cells = new Dictionary<Vector3I, Voxel>();
		foreach (Voxel v in model.Voxels)
			if (filter(v))
				cells[axes.Cell(v)] = v;

		int kinds = Enum.GetValues<VoxMaterialKind>().Length;
		var verts = new List<Vector3>[kinds];
		var norms = new List<Vector3>[kinds];
		var colors = new List<Color>[kinds];
		var indices = new List<int>[kinds];
		for (int k = 0; k < kinds; k++)
		{
			verts[k] = new List<Vector3>();
			norms[k] = new List<Vector3>();
			colors[k] = new List<Color>();
			indices[k] = new List<int>();
		}

		foreach ((Vector3[] quad, Vector3I normal, byte paletteIndex) in GreedyFaces(cells))
		{
			int k = (int)model.Materials[paletteIndex];
			Color color = model.ColorOf(paletteIndex).SrgbToLinear();
			int start = verts[k].Count;
			foreach (Vector3 corner in quad)
			{
				verts[k].Add((corner - origin) * voxelSize);
				norms[k].Add(normal);
				colors[k].Add(color);
			}
			indices[k].AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
		}

		var mesh = new ArrayMesh();
		for (int k = 0; k < kinds; k++)
		{
			if (verts[k].Count == 0)
				continue;
			var arrays = new Godot.Collections.Array();
			arrays.Resize((int)Mesh.ArrayType.Max);
			arrays[(int)Mesh.ArrayType.Vertex] = verts[k].ToArray();
			arrays[(int)Mesh.ArrayType.Normal] = norms[k].ToArray();
			arrays[(int)Mesh.ArrayType.Color] = colors[k].ToArray();
			arrays[(int)Mesh.ArrayType.Index] = indices[k].ToArray();
			mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
			mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, SharedMaterials[k]);
		}
		return mesh;
	}

	/// <summary>
	/// Caras visibles fusionadas en rectángulos ("greedy meshing"): en cada capa de cada dirección, las
	/// caras vecinas del mismo color se unen en un solo cuadrilátero. Mismo aspecto (el color es plano
	/// por cara) con muchos menos triángulos, que es lo que más cuesta en las GPU de móvil.
	/// </summary>
	public static IEnumerable<(Vector3[] Quad, Vector3I Normal, byte Color)> GreedyFaces(Dictionary<Vector3I, Voxel> cells)
	{
		if (cells.Count == 0)
			yield break;
		Vector3I min = cells.Keys.First(), max = min;
		foreach (Vector3I c in cells.Keys)
		{
			min = new Vector3I(Math.Min(min.X, c.X), Math.Min(min.Y, c.Y), Math.Min(min.Z, c.Z));
			max = new Vector3I(Math.Max(max.X, c.X), Math.Max(max.Y, c.Y), Math.Max(max.Z, c.Z));
		}
		for (int f = 0; f < 6; f++)
		{
			Vector3I n = Normals[f];
			int d = n.X != 0 ? 0 : n.Y != 0 ? 1 : 2; // Eje de la normal.
			int u = (d + 1) % 3, w = (d + 2) % 3;    // Ejes del plano de la cara.
			int sizeU = max[u] - min[u] + 1, sizeW = max[w] - min[w] + 1;
			var mask = new int[sizeU, sizeW]; // Índice de paleta + 1 de cada cara visible; 0 = sin cara.
			for (int layer = min[d]; layer <= max[d]; layer++)
			{
				for (int a = 0; a < sizeU; a++)
				{
					for (int b = 0; b < sizeW; b++)
					{
						var p = new Vector3I();
						p[d] = layer;
						p[u] = min[u] + a;
						p[w] = min[w] + b;
						mask[a, b] = cells.TryGetValue(p, out Voxel v) && !cells.ContainsKey(p + n) ? v.Color + 1 : 0;
					}
				}
				for (int a = 0; a < sizeU; a++)
				{
					for (int b = 0; b < sizeW; b++)
					{
						int key = mask[a, b];
						if (key == 0)
							continue;
						int width = 1;
						while (a + width < sizeU && mask[a + width, b] == key)
							width++;
						int height = 1;
						while (b + height < sizeW && RowMatches(mask, a, width, b + height, key))
							height++;
						for (int i = 0; i < width; i++)
							for (int j = 0; j < height; j++)
								mask[a + i, b + j] = 0;
						yield return (Quad(d, u, w, layer + (n[d] > 0 ? 1 : 0), min[u] + a, min[w] + b, width, height, n), n, (byte)(key - 1));
					}
				}
			}
		}
	}

	private static bool RowMatches(int[,] mask, int a, int width, int b, int key)
	{
		for (int i = 0; i < width; i++)
			if (mask[a + i, b] != key)
				return false;
		return true;
	}

	/// <summary>Cuadrilátero en el plano <paramref name="plane"/> del eje d, ordenado para que Godot lo vea de frente.</summary>
	private static Vector3[] Quad(int d, int u, int w, int plane, int a, int b, int width, int height, Vector3I n)
	{
		Vector3 Point(int du, int dw)
		{
			var p = new Vector3();
			p[d] = plane;
			p[u] = a + du;
			p[w] = b + dw;
			return p;
		}
		Vector3[] quad = { Point(0, 0), Point(width, 0), Point(width, height), Point(0, height) };
		// Godot toma como cara frontal la que se ve en sentido horario: el producto
		// vectorial del triángulo debe apuntar hacia dentro del volumen.
		if ((quad[1] - quad[0]).Cross(quad[2] - quad[0]).Dot(new Vector3(n.X, n.Y, n.Z)) > 0)
			Array.Reverse(quad);
		return quad;
	}

	private static Material MakeMaterial(string shader, float metallic, float roughness, float emission)
	{
		var mat = new ShaderMaterial { Shader = GD.Load<Shader>(shader) };
		mat.SetShaderParameter("metallic_amount", metallic);
		mat.SetShaderParameter("roughness_amount", roughness);
		mat.SetShaderParameter("emission_energy", emission);
		return mat;
	}
}
