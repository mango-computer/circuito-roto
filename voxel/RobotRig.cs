using System.Collections.Generic;
using Godot;

/// <summary>
/// Cuerpo visual de un robot de vóxeles con animación procedural: las piernas pisan en alternancia
/// según la velocidad, el torso gira hacia donde apunta, retrocede al disparar y destella al recibir golpes.
/// No sabe nada de juego: su dueño (jugador o enemigo) le pasa rumbo, puntería y velocidad.
/// </summary>
public partial class RobotRig : Node3D
{
	[Export] public string RobotId { get; set; } = "trooper";

	/// <summary>Velocidad normalizada (0 quieto, 1 a plena marcha). Controla el paso.</summary>
	public float Stride { get; set; }
	/// <summary>Pasos por segundo a plena marcha.</summary>
	public float StepRate { get; set; } = 2.2f;
	/// <summary>Rumbo de las piernas (radianes, como Node3D.Rotation.Y).</summary>
	public float Heading { get; set; }
	/// <summary>Hacia dónde apunta el torso (radianes, en el mundo).</summary>
	public float AimYaw { get; set; }
	/// <summary>Grados por segundo a los que gira el torso hacia la puntería.</summary>
	public float TorsoTurnSpeed { get; set; } = 720.0f;
	public float LegTurnSpeed { get; set; } = 400.0f;

	/// <summary>Un pie (o pata) acaba de apoyarse. Lo usan el jugador y el jefe para sonido y temblor.</summary>
	public event System.Action Footstep;

	public RobotMeshes Meshes { get; private set; }
	public Node3D Torso { get; private set; }
	public float Height => Meshes?.Height ?? 1.0f;
	public float Radius => Meshes?.Radius ?? 1.0f;

	private readonly List<Node3D> _legs = new();
	private readonly List<GeometryInstance3D> _geometry = new();
	private float _phase;
	private float _torsoYaw;
	private float _legYaw;
	private float _recoil;
	private float _idleTime;
	private Tween _flashTween;

	public override void _Ready()
	{
		Meshes = RobotLibrary.Get(RobotId);
		Torso = new Node3D { Name = "Torso", Position = Meshes.Torso.Pivot };
		AddChild(Torso);
		AddMesh(Torso, Meshes.Torso.Mesh);
		foreach (RobotPart part in Meshes.Legs)
		{
			var leg = new Node3D { Name = part.Name, Position = part.Pivot };
			AddChild(leg);
			AddMesh(leg, part.Mesh);
			_legs.Add(leg);
		}
		_legYaw = Heading;
		_torsoYaw = AimYaw;
		_idleTime = GD.Randf() * 10.0f;
	}

	private void AddMesh(Node3D parent, Mesh mesh)
	{
		var mi = new MeshInstance3D { Mesh = mesh };
		parent.AddChild(mi);
		_geometry.Add(mi);
	}

	// Se anima en el paso de física para que la interpolación de física lo suavice junto al cuerpo.
	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		_idleTime += dt;
		_legYaw = Mathf.RotateToward(_legYaw, Heading, Mathf.DegToRad(LegTurnSpeed) * dt);
		_torsoYaw = Mathf.RotateToward(_torsoYaw, AimYaw, Mathf.DegToRad(TorsoTurnSpeed) * dt);
		Rotation = new Vector3(0.0f, _legYaw, 0.0f);
		_recoil = Mathf.MoveToward(_recoil, 0.0f, dt * 6.0f);

		float stride = Mathf.Clamp(Stride, 0.0f, 1.0f);
		_phase += dt * StepRate * Mathf.Tau * (0.35f + 0.65f * stride) * (stride > 0.05f ? 1.0f : 0.0f);
		float h = Meshes.Height;
		float bob = Mathf.Abs(Mathf.Sin(_phase)) * 0.025f * h * stride + Mathf.Sin(_idleTime * 2.0f) * 0.006f * h;
		Vector3 torsoPos = Meshes.Torso.Pivot + new Vector3(0.0f, bob, 0.0f);
		torsoPos += new Vector3(0.0f, 0.0f, _recoil * 0.06f * h).Rotated(Vector3.Up, _torsoYaw - _legYaw);
		Torso.Position = torsoPos;
		Torso.Rotation = new Vector3(-_recoil * 0.12f, Mathf.AngleDifference(_legYaw, _torsoYaw), Mathf.Sin(_phase) * 0.03f * stride);

		AnimateLegs(stride, h);
	}

	private float _lastStepSin;

	private void AnimateLegs(float stride, float h)
	{
		// Un pie se apoya cuando el seno del paso cruza de positivo a negativo (dos veces por ciclo).
		float stepSin = Mathf.Sin(_phase * 2.0f);
		if (stride > 0.2f && _lastStepSin > 0.0f && stepSin <= 0.0f)
			Footstep?.Invoke();
		_lastStepSin = stepSin;
		bool biped = _legs.Count == 2;
		for (int i = 0; i < _legs.Count; i++)
		{
			// Bípedo: piernas en contrafase. Cuadrúpedo: patas en diagonal (0 y 3 juntas, 1 y 2 juntas).
			float offset = biped ? i * Mathf.Pi : (i == 0 || i == 3 ? 0.0f : Mathf.Pi);
			float s = Mathf.Sin(_phase + offset);
			float lift = Mathf.Max(0.0f, s) * 0.06f * h * stride;
			Node3D leg = _legs[i];
			Vector3 pivot = Meshes.Legs[i].Pivot;
			leg.Position = pivot + new Vector3(0.0f, lift, 0.0f);
			leg.Rotation = new Vector3(Mathf.Cos(_phase + offset) * 0.32f * stride, 0.0f, 0.0f);
		}
	}

	/// <summary>Coloca rumbo y puntería al instante (al aparecer o reaparecer).</summary>
	public void SnapTo(float heading, float aim)
	{
		Heading = heading;
		AimYaw = aim;
		_legYaw = heading;
		_torsoYaw = aim;
	}

	/// <summary>Patada del disparo (0..1).</summary>
	public void Recoil(float amount = 1.0f) => _recoil = Mathf.Min(_recoil + amount, 1.0f);

	/// <summary>Punto delante del torso, a media altura, en coordenadas del mundo.</summary>
	public Vector3 MuzzlePosition(float forward = 0.55f, float up = 0.45f)
	{
		float torsoHeight = Meshes.Height - Meshes.HipHeight;
		Vector3 local = new(0.0f, torsoHeight * up, -Meshes.Radius * forward);
		return Torso.GlobalTransform * local;
	}

	public Vector3 AimDirection => new Vector3(0.0f, 0.0f, -1.0f).Rotated(Vector3.Up, _torsoYaw);

	private ulong _lastFlashMsec;

	/// <summary>Destello de color. Con fuego rápido no se reinicia en cada impacto (si no, el robot
	/// se quedaría blanco todo el rato): solo si ha pasado un momento desde el anterior.</summary>
	public void Flash(Color color, double seconds = 0.12, float strength = 1.0f)
	{
		ulong now = Time.GetTicksMsec();
		if (seconds < 0.3 && now - _lastFlashMsec < 90)
			return;
		_lastFlashMsec = now;
		_flashTween?.Kill();
		SetInstanceParam("flash_color", color);
		SetInstanceParam("flash", strength);
		_flashTween = CreateTween();
		_flashTween.TweenMethod(Callable.From<float>(v => SetInstanceParam("flash", v)), strength, 0.0f, seconds);
	}

	public void SetGlow(float glow) => SetInstanceParam("glow", glow);

	/// <summary>Silueta visible a través de los edificios: materiales con marca de plantilla y la capa de rayos X.</summary>
	public void EnableXRay(Material overlay)
	{
		foreach (GeometryInstance3D g in _geometry)
		{
			if (g is MeshInstance3D mi)
				for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
					mi.SetSurfaceOverrideMaterial(i, VoxMesher.StencilVariant(mi.Mesh.SurfaceGetMaterial(i)));
			g.MaterialOverlay = overlay;
		}
	}

	private void SetInstanceParam(string name, Variant value)
	{
		foreach (GeometryInstance3D g in _geometry)
			g.SetInstanceShaderParameter(name, value);
	}

	/// <summary>Revienta el robot en cubos de vóxel y lo oculta.</summary>
	public void Shatter(Vector3 push, int pieces = 140)
	{
		Node parent = Combat.SceneRoot(GetParent());
		var debris = new VoxelDebris();
		parent.AddChild(debris);
		debris.GlobalTransform = GlobalTransform;
		debris.Launch(Meshes, push, pieces);
		Visible = false;
	}
}
