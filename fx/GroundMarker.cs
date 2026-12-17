using Godot;

/// <summary>Aviso en el suelo de un ataque de área: un anillo que se llena hasta el impacto.</summary>
public partial class GroundMarker : MeshInstance3D
{
	public float Radius { get; set; } = 4.0f;
	public float Duration { get; set; } = 1.0f;
	public Color Tint { get; set; } = new(1.0f, 0.25f, 0.15f);

	private ShaderMaterial _mat;
	private float _age;

	public static GroundMarker Spawn(Node from, Vector3 at, float radius, float duration, Color? tint = null)
	{
		var marker = new GroundMarker { Radius = radius, Duration = duration };
		if (tint.HasValue)
			marker.Tint = tint.Value;
		from.GetTree().CurrentScene.AddChild(marker);
		marker.GlobalPosition = new Vector3(at.X, 0.06f, at.Z);
		return marker;
	}

	public override void _Ready()
	{
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		Mesh = new PlaneMesh { Size = new Vector2(Radius * 2.0f, Radius * 2.0f) };
		_mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://fx/ground_marker.gdshader") };
		_mat.SetShaderParameter("tint", Tint);
		MaterialOverride = _mat;
		CastShadow = ShadowCastingSetting.Off;
	}

	public override void _Process(double delta)
	{
		_age += (float)delta;
		_mat.SetShaderParameter("progress", Mathf.Clamp(_age / Duration, 0.0f, 1.0f));
		if (_age >= Duration + 0.05f)
			QueueFree();
	}
}
