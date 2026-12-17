using System;
using System.Collections.Generic;
using Godot;

/// <summary>Tipo de material de MagicaVoxel que nos interesa para el render.</summary>
public enum VoxMaterialKind { Plastic, Metal, Emissive }

/// <summary>Un vóxel: coordenadas de MagicaVoxel (z hacia arriba) e índice de color (1-255).</summary>
public readonly record struct Voxel(byte X, byte Y, byte Z, byte Color);

/// <summary>
/// Lector de archivos .vox de MagicaVoxel (versión 150 y posteriores): tamaño, vóxeles, paleta y
/// tipo de material de cada color. Solo lee el primer modelo, que es lo que traen los robots.
/// Formato: https://github.com/ephtracy/voxel-model/blob/master/MagicaVoxel-file-format-vox.txt
/// </summary>
public sealed class VoxModel
{
	public int SizeX { get; private set; }
	public int SizeY { get; private set; }
	public int SizeZ { get; private set; }
	public List<Voxel> Voxels { get; } = new();
	public Color[] Palette { get; } = new Color[256];
	public VoxMaterialKind[] Materials { get; } = new VoxMaterialKind[256];

	public Color ColorOf(byte index) => Palette[index];

	public static VoxModel Load(string path)
	{
		byte[] data = FileAccess.GetFileAsBytes(path);
		if (data.Length < 8 || data[0] != 'V' || data[1] != 'O' || data[2] != 'X' || data[3] != ' ')
			throw new FormatException($"{path} no es un archivo .vox");
		var model = new VoxModel();
		for (int i = 0; i < 256; i++)
			model.Palette[i] = Colors.Gray;
		int mainSize = BitConverter.ToInt32(data, 12) + BitConverter.ToInt32(data, 16);
		model.ReadChunks(data, 20, 20 + mainSize);
		return model;
	}

	private void ReadChunks(byte[] d, int offset, int end)
	{
		bool gotModel = false;
		while (offset + 12 <= end)
		{
			string id = System.Text.Encoding.ASCII.GetString(d, offset, 4);
			int content = BitConverter.ToInt32(d, offset + 4);
			int children = BitConverter.ToInt32(d, offset + 8);
			int p = offset + 12;
			switch (id)
			{
				case "SIZE" when !gotModel:
					SizeX = BitConverter.ToInt32(d, p);
					SizeY = BitConverter.ToInt32(d, p + 4);
					SizeZ = BitConverter.ToInt32(d, p + 8);
					break;
				case "XYZI" when !gotModel:
					int count = BitConverter.ToInt32(d, p);
					for (int i = 0; i < count; i++)
					{
						int q = p + 4 + i * 4;
						Voxels.Add(new Voxel(d[q], d[q + 1], d[q + 2], d[q + 3]));
					}
					gotModel = true;
					break;
				case "RGBA":
					// El color i del archivo corresponde al índice i + 1 de los vóxeles.
					for (int i = 0; i < 255; i++)
					{
						int q = p + i * 4;
						Palette[i + 1] = Color.Color8(d[q], d[q + 1], d[q + 2], d[q + 3]);
					}
					break;
				case "MATL":
					int matId = BitConverter.ToInt32(d, p);
					Dictionary<string, string> attrs = ReadDict(d, p + 4);
					if (matId is > 0 and < 256 && attrs.TryGetValue("_type", out string type))
						Materials[matId] = type switch
						{
							"_emit" => VoxMaterialKind.Emissive,
							"_metal" => VoxMaterialKind.Metal,
							_ => VoxMaterialKind.Plastic,
						};
					break;
			}
			offset += 12 + content + children;
		}
	}

	private static Dictionary<string, string> ReadDict(byte[] d, int p)
	{
		var result = new Dictionary<string, string>();
		int count = BitConverter.ToInt32(d, p);
		p += 4;
		for (int i = 0; i < count; i++)
		{
			int keyLen = BitConverter.ToInt32(d, p);
			string key = System.Text.Encoding.ASCII.GetString(d, p + 4, keyLen);
			p += 4 + keyLen;
			int valLen = BitConverter.ToInt32(d, p);
			string val = System.Text.Encoding.ASCII.GetString(d, p + 4, valLen);
			p += 4 + valLen;
			result[key] = val;
		}
		return result;
	}
}
