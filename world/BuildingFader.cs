using System.Collections.Generic;
using Godot;

/// <summary>
/// Hace semitransparente un edificio cuando tapa al jugador desde la cámara ortogonal.
/// Se pone como hijo del edificio. Cada 0,1 s proyecta la caja del edificio a pantalla y comprueba
/// si el jugador cae dentro y queda detrás; la transparencia (GeometryInstance3D.Transparency)
/// se suaviza para que no parpadee.
/// </summary>
public partial class BuildingFader : Node
{
	[Export] public float FadedTransparency { get; set; } = 0.72f;

	private readonly List<GeometryInstance3D> _geometry = new();
	private Aabb _box;
	private float _current;
	private float _target;
	private double _timer;

	public override void _Ready()
	{
		var building = GetParent<Node3D>();
		bool first = true;
		foreach (Node n in building.FindChildren("*", "GeometryInstance3D", true, false))
		{
			var g = (GeometryInstance3D)n;
			_geometry.Add(g);
			Aabb world = g.GlobalTransform * g.GetAabb();
			_box = first ? world : _box.Merge(world);
			first = false;
		}
		_timer = GD.Randf() * 0.1;
	}

	public override void _Process(double delta)
	{
		_timer -= delta;
		if (_timer <= 0.0)
		{
			_timer = 0.1;
			_target = Occludes() ? FadedTransparency : 0.0f;
		}
		if (Mathf.IsEqualApprox(_current, _target))
			return;
		_current = Mathf.MoveToward(_current, _target, (float)delta * 3.0f);
		foreach (GeometryInstance3D g in _geometry)
			g.Transparency = _current;
	}

	private bool Occludes()
	{
		Camera3D cam = GetViewport().GetCamera3D();
		if (cam == null || GetTree().GetFirstNodeInGroup("player") is not Node3D player)
			return false;
		Vector3 forward = -cam.GlobalBasis.Z;
		Vector3 target = player.GlobalPosition + Vector3.Up * 2.0f;
		// Detrás: el jugador está más lejos de la cámara que la cara frontal del edificio.
		float playerDepth = forward.Dot(target - cam.GlobalPosition);
		float nearest = float.MaxValue;
		var min = new Vector2(float.MaxValue, float.MaxValue);
		var max = new Vector2(float.MinValue, float.MinValue);
		for (int i = 0; i < 8; i++)
		{
			Vector3 corner = _box.GetEndpoint(i);
			nearest = Mathf.Min(nearest, forward.Dot(corner - cam.GlobalPosition));
			Vector2 s = cam.UnprojectPosition(corner);
			min = min.Min(s);
			max = max.Max(s);
		}
		if (playerDepth < nearest + 2.0f)
			return false;
		Vector2 p = cam.UnprojectPosition(target);
		const float margin = 40.0f;
		return p.X > min.X - margin && p.X < max.X + margin && p.Y > min.Y - margin && p.Y < max.Y + margin;
	}
}
