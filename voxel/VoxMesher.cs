using System;
using System.Collections.Generic;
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

	// Esquinas de cada cara en el cubo unidad, ya ordenadas para que Godot las vea de frente.
	private static readonly Vector3[][] Corners = BuildCorners();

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

		foreach ((Vector3I cell, Voxel v) in cells)
		{
			int k = (int)model.Materials[v.Color];
			Color color = model.ColorOf(v.Color).SrgbToLinear();
			for (int f = 0; f < 6; f++)
			{
				if (cells.ContainsKey(cell + Normals[f]))
					continue;
				int start = verts[k].Count;
				foreach (Vector3 corner in Corners[f])
				{
					verts[k].Add((new Vector3(cell.X, cell.Y, cell.Z) + corner - origin) * voxelSize);
					norms[k].Add(Normals[f]);
					colors[k].Add(color);
				}
				indices[k].AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
			}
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

	private static Vector3[][] BuildCorners()
	{
		var result = new Vector3[6][];
		for (int f = 0; f < 6; f++)
		{
			Vector3 n = Normals[f];
			// Dos ejes del plano de la cara y el lado del cubo donde está.
			Vector3 u = Mathf.Abs(n.X) > 0 ? Vector3.Up : Vector3.Right;
			Vector3 w = n.Cross(u);
			Vector3 center = new Vector3(0.5f, 0.5f, 0.5f) + n * 0.5f;
			Vector3[] quad =
			{
				center - u * 0.5f - w * 0.5f,
				center + u * 0.5f - w * 0.5f,
				center + u * 0.5f + w * 0.5f,
				center - u * 0.5f + w * 0.5f,
			};
			// Godot toma como cara frontal la que se ve en sentido horario: el producto
			// vectorial del triángulo debe apuntar hacia dentro del cubo.
			if ((quad[1] - quad[0]).Cross(quad[2] - quad[0]).Dot(n) > 0)
				Array.Reverse(quad);
			result[f] = quad;
		}
		return result;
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
