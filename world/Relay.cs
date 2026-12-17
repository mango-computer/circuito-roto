using System.Collections.Generic;
using Godot;

/// <summary>
/// Repetidor de señal. Es el objetivo de cada distrito:
/// Apagado → (el jugador lo reinicia) Subiendo señal → En línea.
/// Mientras sube, el jugador tiene que quedarse dentro del radio (si sale, se pausa) y aguantar
/// las oleadas que llegan. Al terminar lanza un pulso que destruye a los robots de sus oleadas,
/// marca el repetidor en GameState y dispara su canal (abre barreras, avanza la historia).
/// </summary>
public partial class Relay : Node3D
{
	[Export] public string RelayId { get; set; } = "mercado";
	[Export] public string DisplayName { get; set; } = "Repetidor del Mercado";
	[Export] public float Radius { get; set; } = 11.0f;
	[Export] public float UploadTime { get; set; } = 32.0f;
	/// <summary>Oleadas: "segundo:tipo*cantidad,tipo*cantidad;segundo:..." (tipos: recon, spider, tank, fighter, guardian).</summary>
	[Export] public string Waves { get; set; } = "0:recon*2;10:spider*2;20:recon*2,fighter*1";
	[Export] public float SpawnDistance { get; set; } = 20.0f;

	public StateMachine<Relay> Machine { get; private set; }
	public float Progress { get; private set; }
	public string Squad => "relay_" + RelayId;

	private readonly List<(float Time, string Kind, int Count)> _waves = new();
	private int _nextWave;
	private Interactable _interact;
	private MeshInstance3D _beacon;
	private StandardMaterial3D _beaconMat;
	private OmniLight3D _light;
	private MeshInstance3D _ring;
	private ShaderMaterial _areaMat;
	private MeshInstance3D _beam;

	private static readonly Color Red = new(1.0f, 0.25f, 0.2f);
	private static readonly Color Amber = new(1.0f, 0.75f, 0.2f);
	private static readonly Color Cyan = new(0.35f, 0.9f, 1.0f);

	public override void _Ready()
	{
		AddToGroup("relays");
		ParseWaves();
		BuildVisuals();
		_interact = new Interactable { Prompt = $"Reiniciar {DisplayName}" };
		_interact.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 4.5f, Height = 5.0f }, Position = Vector3.Up * 2.5f });
		AddChild(_interact);
		_interact.Interacted += _ => Machine.Send("activate");

		Machine = new StateMachine<Relay>(this, "repetidor").Add(new OfflineState()).Add(new UploadingState()).Add(new OnlineState());
		if (GameState.Instance.IsRelayOnline(RelayId))
			Machine.Start<OnlineState>();
		else
			Machine.Start<OfflineState>();
	}

	public override void _PhysicsProcess(double delta) => Machine.Update(delta);

	private void ParseWaves()
	{
		foreach (string wave in Waves.Split(';', System.StringSplitOptions.RemoveEmptyEntries))
		{
			string[] parts = wave.Split(':');
			float time = parts[0].Trim().ToFloat();
			foreach (string group in parts[1].Split(','))
			{
				string[] kc = group.Split('*');
				_waves.Add((time, kc[0].Trim(), kc.Length > 1 ? kc[1].Trim().ToInt() : 1));
			}
		}
		_waves.Sort((a, b) => a.Time.CompareTo(b.Time));
	}

	private void BuildVisuals()
	{
		var plate = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.21f, 0.24f), Metallic = 0.7f, Roughness = 0.45f };
		AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.6f, 0.4f, 4.6f) }, MaterialOverride = plate, Position = Vector3.Up * 0.2f });
		var body = new StaticBody3D { CollisionLayer = Layers.World };
		body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3.2f, 10.0f, 3.2f) }, Position = Vector3.Up * 5.0f });
		AddChild(body);
		// Celosía con columnas metálicas del MegaKit: cuatro patas de tres tramos.
		string[] pieces = { "Bottom", "Center", "Top" };
		foreach (Vector2 c in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
		{
			for (int i = 0; i < 3; i++)
			{
				var piece = GD.Load<PackedScene>($"res://assets/city/Metal_Column_{pieces[i]}.gltf").Instantiate<Node3D>();
				piece.Position = new Vector3(c.X * 1.1f, 0.4f + i * 3.0f, c.Y * 1.1f);
				AddChild(piece);
			}
		}
		AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.2f, 0.5f, 3.2f) }, MaterialOverride = plate, Position = Vector3.Up * 9.6f });
		_beaconMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Red, EmissionEnabled = true, Emission = Red, EmissionEnergyMultiplier = 3.0f };
		_beacon = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.7f, Height = 1.4f }, MaterialOverride = _beaconMat, Position = Vector3.Up * 10.6f };
		AddChild(_beacon);
		_ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 2.0f, OuterRadius = 2.3f }, MaterialOverride = _beaconMat, Position = Vector3.Up * 6.0f, Scale = new Vector3(1, 0.6f, 1) };
		AddChild(_ring);
		_light = new OmniLight3D { LightColor = Red, OmniRange = 12.0f, LightEnergy = 2.0f, Position = Vector3.Up * 9.0f };
		AddChild(_light);
		// Círculo de la zona que hay que defender.
		_areaMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://fx/ground_marker.gdshader") };
		_areaMat.SetShaderParameter("tint", new Color(Amber, 0.0f));
		AddChild(new MeshInstance3D
		{
			Mesh = new PlaneMesh { Size = new Vector2(Radius * 2.0f, Radius * 2.0f) },
			MaterialOverride = _areaMat,
			Position = Vector3.Up * 0.08f,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private void SetColor(Color c)
	{
		_beaconMat.AlbedoColor = c;
		_beaconMat.Emission = c;
		_light.LightColor = c;
	}

	private bool PlayerInside()
	{
		if (GetTree().GetFirstNodeInGroup("player") is not Player p || !p.IsAlive)
			return false;
		return Enemy.Flat(p.GlobalPosition - GlobalPosition).Length() <= Radius;
	}

	private void SpawnWave(string kind, int count)
	{
		Node parent = GetParent();
		for (int i = 0; i < count; i++)
		{
			float angle = GD.Randf() * Mathf.Tau;
			Vector3 at = GlobalPosition + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * SpawnDistance;
			// Los puntos de aparición marcados a mano tienen prioridad.
			var markers = FindChildren("Spawn*", "Marker3D", false, false);
			if (markers.Count > 0)
				at = ((Marker3D)markers[(int)(GD.Randi() % markers.Count)]).GlobalPosition + new Vector3((float)GD.RandRange(-2, 2), 0, (float)GD.RandRange(-2, 2));
			Enemy e = Spawner.Spawn(parent, $"res://enemies/{kind}.tscn", at, Squad);
			// Las oleadas sueltan más kits: defender el repetidor tiene que ser duro, pero aguantable.
			e.HealthDropChance = Mathf.Max(e.HealthDropChance, 0.4f);
		}
	}

	// --- Estados ---

	private sealed class OfflineState : State<Relay>
	{
		public override void Enter()
		{
			Owner.SetColor(Red);
			Owner._interact.Enabled = true;
		}

		public override void Update(double delta)
		{
			// Parpadeo rojo de "fuera de servicio".
			Owner._beacon.Visible = (int)(TimeInState * 2.0) % 2 == 0;
		}

		public override bool OnEvent(string name, object data)
		{
			if (name != "activate")
				return false;
			Go<UploadingState>();
			return true;
		}
	}

	private sealed class UploadingState : State<Relay>
	{
		private double _clock;
		private bool _wasInside = true;

		public override void Enter()
		{
			Relay r = Owner;
			r._interact.Enabled = false;
			r._beacon.Visible = true;
			r.SetColor(Amber);
			r._nextWave = 0;
			_clock = 0.0;
			r._areaMat.SetShaderParameter("tint", Amber);
			Events.Sound("relay_start", r.GlobalPosition);
			Events.Message($"{r.DisplayName}: subiendo señal. ¡Defiende la zona!", 3.5f);
			Events.Objective("Mantente cerca del repetidor hasta que la señal llegue al 100 %");
			Events.Noise(r.GlobalPosition, 60.0f);
		}

		public override void Update(double delta)
		{
			Relay r = Owner;
			_clock += delta;
			while (r._nextWave < r._waves.Count && r._waves[r._nextWave].Time <= _clock)
			{
				var w = r._waves[r._nextWave++];
				r.SpawnWave(w.Kind, w.Count);
			}
			bool inside = r.PlayerInside();
			if (inside != _wasInside)
			{
				_wasInside = inside;
				Events.Message(inside ? "Señal reanudada" : "¡Señal en pausa! Vuelve al repetidor", 1.8f);
			}
			if (inside)
				r.Progress = Mathf.Min(r.Progress + (float)delta / r.UploadTime, 1.0f);
			r._areaMat.SetShaderParameter("progress", r.Progress);
			r._ring.RotateY((float)delta * (inside ? 3.0f : 0.6f));
			Events.Bus.EmitSignal(Events.SignalName.RelayStateChanged, r.RelayId, inside ? "uploading" : "paused", r.Progress);
			if (r.Progress >= 1.0f)
				Go<OnlineState>();
		}
	}

	private sealed class OnlineState : State<Relay>
	{
		public override void Enter()
		{
			Relay r = Owner;
			r.Progress = 1.0f;
			r._interact.Enabled = false;
			r._beacon.Visible = true;
			r.SetColor(Cyan);
			r._areaMat.SetShaderParameter("tint", new Color(Cyan, 0.0f));
			r.AddBeam();
			bool firstTime = !GameState.Instance.IsRelayOnline(r.RelayId);
			if (!firstTime)
				return;
			// Pulso del repetidor: revienta a los robots de sus oleadas.
			foreach (Node n in r.GetTree().GetNodesInGroup("squad_" + r.Squad))
				if (n is Enemy e && e.IsAlive)
					e.TakeHit(new HitInfo { Damage = 9999, Direction = Enemy.Flat(e.GlobalPosition - r.GlobalPosition).Normalized(), Knockback = 10, Point = e.GlobalPosition, Explosive = true });
			var ring = new PulseRing { Radius = 30.0f };
			r.GetParent().AddChild(ring);
			ring.GlobalPosition = r.GlobalPosition + Vector3.Up * 0.5f;
			GameState.Instance.SetRelayOnline(r.RelayId);
			Events.Bus.EmitSignal(Events.SignalName.RelayStateChanged, r.RelayId, "online", 1.0f);
			Events.Sound("relay_online", r.GlobalPosition);
			Events.Shake(0.5f);
			Events.Message($"{r.DisplayName} en línea ({GameState.Instance.RelaysOnline}/{GameState.Instance.RelaysTotal})", 4.0f);
			Events.Trigger("relay_" + r.RelayId);
			if (GameState.Instance.AllRelaysOnline)
				Events.Trigger("relays_all");
		}

		public override void Update(double delta) => Owner._ring.RotateY((float)delta * 1.2f);
	}

	private void AddBeam()
	{
		if (_beam != null)
			return;
		var mat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			AlbedoColor = new Color(Cyan, 0.35f),
		};
		_beam = new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 120.0f },
			MaterialOverride = mat,
			Position = Vector3.Up * 70.0f,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		AddChild(_beam);
		_light.LightEnergy = 3.0f;
	}
}
