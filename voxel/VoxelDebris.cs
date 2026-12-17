using System.Collections.Generic;
using Godot;

/// <summary>
/// Restos de un robot destruido: cubos con los colores de sus vóxeles que salen despedidos, rebotan
/// en el suelo y se encogen. Todo en un MultiMesh (una sola llamada de dibujo) y sin cuerpos físicos.
/// </summary>
public partial class VoxelDebris : MultiMeshInstance3D
{
	private const float Gravity = 22.0f;
	private const float Lifetime = 2.2f;

	private struct Piece
	{
		public Vector3 Position;
		public Vector3 Velocity;
		public Vector3 Spin;
		public Basis Rotation;
		public float Size;
	}

	private readonly List<Piece> _pieces = new();
	private float _age;
	private static StandardMaterial3D _material;

	public void Launch(RobotMeshes robot, Vector3 push, int count)
	{
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off; // Se mueve en _Process.
		VoxModel model = robot.Model;
		float s = robot.Def.Voxel;
		var rng = new RandomNumberGenerator();
		count = Mathf.Min(count, model.Voxels.Count);
		var mesh = new BoxMesh { Size = Vector3.One };
		_material ??= new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.7f };
		mesh.Material = _material;
		Multimesh = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = mesh,
			InstanceCount = count,
		};
		Vector3 center = new(0.0f, robot.Height * 0.5f, 0.0f);
		Basis toLocal = GlobalBasis.Inverse();
		for (int i = 0; i < count; i++)
		{
			Voxel v = model.Voxels[rng.RandiRange(0, model.Voxels.Count - 1)];
			Vector3 cell = robot.Axes.Cell(v);
			Vector3 pos = (cell + new Vector3(0.5f, 0.5f, 0.5f) - robot.Origin) * s;
			Vector3 outward = (pos - center).Normalized();
			var piece = new Piece
			{
				Position = pos,
				Velocity = outward * rng.RandfRange(3.0f, 9.0f) + Vector3.Up * rng.RandfRange(4.0f, 10.0f) + toLocal * push,
				Spin = new Vector3(rng.RandfRange(-12, 12), rng.RandfRange(-12, 12), rng.RandfRange(-12, 12)),
				Rotation = Basis.Identity,
				Size = s * rng.RandfRange(1.6f, 3.2f),
			};
			_pieces.Add(piece);
			Multimesh.SetInstanceColor(i, model.ColorOf(v.Color).SrgbToLinear());
		}
		UpdateInstances(1.0f);
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_age += dt;
		float scale = _age < Lifetime - 0.6f ? 1.0f : Mathf.Max(0.0f, (Lifetime - _age) / 0.6f);
		for (int i = 0; i < _pieces.Count; i++)
		{
			Piece p = _pieces[i];
			p.Velocity.Y -= Gravity * dt;
			p.Position += p.Velocity * dt;
			if (p.Position.Y < p.Size * 0.5f)
			{
				// Rebote con pérdida y rozamiento contra el suelo.
				p.Position.Y = p.Size * 0.5f;
				p.Velocity = new Vector3(p.Velocity.X * 0.6f, -p.Velocity.Y * 0.35f, p.Velocity.Z * 0.6f);
				p.Spin *= 0.6f;
			}
			p.Rotation = p.Rotation.Rotated(Vector3.Right, p.Spin.X * dt).Rotated(Vector3.Up, p.Spin.Y * dt).Orthonormalized();
			_pieces[i] = p;
		}
		UpdateInstances(scale);
		if (_age >= Lifetime)
			QueueFree();
	}

	private void UpdateInstances(float scale)
	{
		for (int i = 0; i < _pieces.Count; i++)
		{
			Piece p = _pieces[i];
			Multimesh.SetInstanceTransform(i, new Transform3D(p.Rotation.Scaled(Vector3.One * p.Size * scale), p.Position));
		}
	}
}
