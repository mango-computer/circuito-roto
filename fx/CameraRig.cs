using Godot;

/// <summary>
/// Cámara ortogonal isométrica que sigue al jugador. Se adelanta un poco hacia donde apunta,
/// tiembla con el "trauma" que le llega por el bus (Events.CameraShakeRequested) y puede cambiar
/// de zoom (por ejemplo al entrar en la arena del jefe).
/// </summary>
public partial class CameraRig : Node3D
{
	[Export] public NodePath TargetPath { get; set; } = "../Player";
	[Export] public float Size { get; set; } = 30.0f;
	[Export] public float Yaw { get; set; } = 45.0f;
	[Export] public float Pitch { get; set; } = 35.264f; // Isométrica clásica: atan(1/√2).
	[Export] public float Distance { get; set; } = 90.0f;
	[Export] public float FollowSharpness { get; set; } = 7.0f;
	[Export] public float LookAhead { get; set; } = 0.25f;
	[Export] public float MaxLookAhead { get; set; } = 6.0f;
	[Export] public float MaxShakeOffset { get; set; } = 1.1f;

	public Camera3D Camera { get; private set; }

	private Node3D _target;
	private float _trauma;
	private float _zoom;
	private float _zoomTarget;
	private readonly FastNoiseLite _noise = new() { Frequency = 3.0f };
	private float _time;

	public override void _Ready()
	{
		_zoom = Size;
		_zoomTarget = Size;
		// Se mueve en _Process siguiendo la posición interpolada del objetivo: sin interpolación propia.
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		RotationDegrees = new Vector3(-Pitch, Yaw, 0.0f);
		Camera = new Camera3D
		{
			Projection = Camera3D.ProjectionType.Orthogonal,
			Size = Size,
			Near = 1.0f,
			Far = Distance * 2.5f,
			Position = new Vector3(0.0f, 0.0f, Distance),
			Current = true,
		};
		AddChild(Camera);
		_target = GetNodeOrNull<Node3D>(TargetPath);
		if (_target != null)
			GlobalPosition = _target.GlobalPosition;
		Events.Bus.CameraShakeRequested += AddTrauma;
	}

	public override void _ExitTree() => Events.Bus.CameraShakeRequested -= AddTrauma;

	public void AddTrauma(float amount) => _trauma = Mathf.Min(_trauma + amount, 1.0f);

	public void SetZoom(float size) => _zoomTarget = size;

	/// <summary>Coloca la cámara sobre el objetivo sin suavizado (al reaparecer o cambiar de escena).</summary>
	public void Snap()
	{
		if (_target != null)
			GlobalPosition = _target.GlobalPosition;
		ResetPhysicsInterpolation();
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_time += dt;
		if (_target == null || !IsInstanceValid(_target))
			return;
		Vector3 goal = _target.GetGlobalTransformInterpolated().Origin;
		if (_target is Player p && p.IsAlive)
		{
			Vector3 ahead = p.AimPoint - p.GlobalPosition;
			ahead.Y = 0.0f;
			goal += (ahead * LookAhead).LimitLength(MaxLookAhead);
		}
		// Suavizado exponencial: no depende de los FPS.
		float t = 1.0f - Mathf.Exp(-FollowSharpness * dt);
		GlobalPosition = GlobalPosition.Lerp(goal, t);

		_zoom = Mathf.Lerp(_zoom, _zoomTarget, 1.0f - Mathf.Exp(-3.0f * dt));
		Camera.Size = _zoom;

		float shake = _trauma * _trauma;
		Camera.HOffset = _noise.GetNoise2D(_time * 60.0f, 0.0f) * MaxShakeOffset * shake;
		Camera.VOffset = _noise.GetNoise2D(0.0f, _time * 60.0f) * MaxShakeOffset * shake;
		_trauma = Mathf.Max(_trauma - dt * 1.4f, 0.0f);
	}
}
