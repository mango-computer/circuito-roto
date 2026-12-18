using System.Collections.Generic;
using Godot;

/// <summary>
/// Efectos visuales a petición del bus: explosiones (Events.ExplosionRequested) y chispas de impacto
/// (Events.SparksRequested). Las explosiones BinbunVFX se crean una vez al cargar y se reutilizan,
/// porque instanciarlas en mitad del combate cuesta varios milisegundos.
/// </summary>
public partial class FxDirector : Node3D
{
	private const string VfxDir = "res://assets/vfx/BinbunVFX_Vol2/ExplosionFX/effects/";
	private static readonly Dictionary<string, (string Path, int Pool, float Scale)> Kinds = new()
	{
		["ground"] = (VfxDir + "ground/vfx_ground_explosion_01.tscn", 8, 3.0f),
		["air"] = (VfxDir + "air/vfx_air_explosion_01.tscn", 8, 3.0f),
		["nuke"] = (VfxDir + "nuke/vfx_nuke_explosion_01.tscn", 2, 1.5f),
	};
	private const int SparkPool = 16;

	private readonly Dictionary<string, List<Node3D>> _pools = new();
	private readonly Dictionary<string, int> _next = new();
	private readonly List<GpuParticles3D> _sparks = new();
	private int _nextSpark;

	public override void _Ready()
	{
		if (DebugFlags.Has("sin_particulas"))
			return; // Sin efectos: ni piscinas ni eventos.
		foreach ((string kind, (string path, int pool, float _)) in Kinds)
		{
			var scene = GD.Load<PackedScene>(path);
			var list = new List<Node3D>();
			for (int i = 0; i < pool; i++)
			{
				var fx = scene.Instantiate<Node3D>();
				// Las escenas del pack traen autoplay activado y one_shot desactivado: cada explosión
				// se repetiría en bucle donde estalló. Aquí suenan una vez y solo cuando se piden.
				fx.Set("one_shot", true);
				fx.Set("autoplay", false);
				// Y su animación "main" viene marcada en bucle: sin esto nunca termina.
				if (fx.GetNodeOrNull<AnimationPlayer>("AnimationPlayer") is AnimationPlayer ap && ap.HasAnimation("main"))
					ap.GetAnimation("main").LoopMode = Animation.LoopModeEnum.None;
				fx.Visible = false;
				AddChild(fx);
				list.Add(fx);
			}
			_pools[kind] = list;
			_next[kind] = 0;
		}
		for (int i = 0; i < SparkPool; i++)
		{
			GpuParticles3D sparks = MakeSparks();
			AddChild(sparks);
			_sparks.Add(sparks);
		}
		Events.Bus.ExplosionRequested += OnExplosion;
		Events.Bus.SparksRequested += OnSparks;
	}

	public override void _ExitTree()
	{
		Events.Bus.ExplosionRequested -= OnExplosion;
		Events.Bus.SparksRequested -= OnSparks;
	}

	/// <summary>Lanza cada efecto una vez bajo el suelo, dentro del encuadre, para que compile sus
	/// shaders antes de que empiece la acción (el fundido de entrada tapa el tirón).</summary>
	public void WarmUp(Vector3 at)
	{
		Vector3 hidden = new(at.X, -12.0f, at.Z);
		// Una de cada tipo basta para compilar sus shaders; todas a la vez son un pico de GPU
		// que en móvil se nota justo al empezar el nivel.
		foreach ((string kind, List<Node3D> pool) in _pools)
		{
			Node3D fx = pool[0];
			fx.Visible = true;
			fx.GlobalPosition = hidden;
			fx.Scale = Vector3.One * 0.3f;
			fx.Call("play");
		}
		foreach (GpuParticles3D s in _sparks)
		{
			s.GlobalPosition = hidden;
			s.Restart();
		}
		GetTree().CreateTimer(0.3).Timeout += () =>
		{
			foreach (List<Node3D> pool in _pools.Values)
				foreach (Node3D fx in pool)
					if (fx.GlobalPosition.Y < -10.0f)
						fx.Visible = false;
		};
	}

	private void OnExplosion(Vector3 at, float size, string kind)
	{
		if (!_pools.TryGetValue(kind, out List<Node3D> pool))
			kind = "ground";
		pool = _pools[kind];
		Node3D fx = pool[_next[kind]];
		_next[kind] = (_next[kind] + 1) % pool.Count;
		fx.Visible = true;
		fx.GlobalPosition = at;
		fx.Scale = Vector3.One * Mathf.Max(size, 0.1f) * Kinds[kind].Scale;
		fx.Rotation = new Vector3(0.0f, GD.Randf() * Mathf.Tau, 0.0f);
		fx.Call("play"); // Script GDScript del pack (VFXControllerBB.play).
		if (kind == "nuke")
			Events.Sound("explosion_big", at);
		else if (size >= 0.6f)
			Events.Sound("explosion", at);
		else
			Events.Sound("explosion_small", at);
	}

	private void OnSparks(Vector3 at, Vector3 normal, Color color)
	{
		GpuParticles3D s = _sparks[_nextSpark];
		_nextSpark = (_nextSpark + 1) % _sparks.Count;
		s.GlobalPosition = at;
		var mat = (ParticleProcessMaterial)s.ProcessMaterial;
		mat.Color = color.Lightened(0.3f);
		mat.Direction = normal.LengthSquared() > 0.01f ? normal : Vector3.Up;
		s.Restart();
	}

	private static GpuParticles3D MakeSparks()
	{
		var process = new ParticleProcessMaterial
		{
			Direction = Vector3.Up,
			Spread = 70.0f,
			InitialVelocityMin = 5.0f,
			InitialVelocityMax = 12.0f,
			Gravity = new Vector3(0, -25, 0),
			ScaleMin = 0.6f,
			ScaleMax = 1.4f,
			DampingMin = 2.0f,
			DampingMax = 4.0f,
		};
		var drawMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			VertexColorUseAsAlbedo = true,
		};
		return new GpuParticles3D
		{
			Emitting = false,
			OneShot = true,
			Amount = 10,
			Lifetime = 0.35,
			Explosiveness = 1.0f,
			ProcessMaterial = process,
			DrawPass1 = new BoxMesh { Size = new Vector3(0.12f, 0.12f, 0.12f), Material = drawMat },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityAabb = new Aabb(new Vector3(-4, -4, -4), new Vector3(8, 8, 8)),
		};
	}
}
