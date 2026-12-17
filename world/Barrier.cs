using Godot;

/// <summary>
/// Barrera de energía que corta una calle hasta que se activa su canal (Events.TriggerFired).
/// Máquina de estados: Cerrada ⇄ Abriéndose/Cerrándose ⇄ Abierta. Bloquea al jugador y a los robots.
/// Las de la arena del jefe empiezan abiertas y se cierran con CloseChannel.
/// </summary>
public partial class Barrier : StaticBody3D
{
	[Export] public string Channel { get; set; } = "";
	[Export] public float Width { get; set; } = 12.0f;
	[Export] public float Height { get; set; } = 5.0f;
	[Export] public Color Tint { get; set; } = new(1.0f, 0.3f, 0.2f);
	[Export] public string OpenMessage { get; set; } = "";
	[Export] public bool StartsOpen { get; set; }
	[Export] public string CloseChannel { get; set; } = "";

	public StateMachine<Barrier> Machine { get; private set; }
	public bool IsOpen => Machine.Is<OpenState>();

	private ShaderMaterial _mat;
	private CollisionShape3D _shape;
	private OmniLight3D _light;

	public override void _Ready()
	{
		AddToGroup("barriers");
		CollisionLayer = Layers.World;
		CollisionMask = 0;
		_shape = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Width, Height, 1.0f) }, Position = new Vector3(0, Height / 2.0f, 0) };
		AddChild(_shape);
		_mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://world/energy_field.gdshader") };
		_mat.SetShaderParameter("tint", Tint);
		var field = new MeshInstance3D
		{
			Mesh = new QuadMesh { Size = new Vector2(Width, Height) },
			Position = new Vector3(0, Height / 2.0f, 0),
			MaterialOverride = _mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		AddChild(field);
		var postMesh = new BoxMesh { Size = new Vector3(0.6f, Height + 0.6f, 0.6f) };
		var postMat = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.19f, 0.22f), Metallic = 0.7f, Roughness = 0.4f, EmissionEnabled = true, Emission = Tint, EmissionEnergyMultiplier = 0.4f };
		foreach (float x in new[] { -Width / 2.0f, Width / 2.0f })
			AddChild(new MeshInstance3D { Mesh = postMesh, MaterialOverride = postMat, Position = new Vector3(x, (Height + 0.6f) / 2.0f, 0) });
		_light = new OmniLight3D { LightColor = Tint, OmniRange = Width * 0.7f, LightEnergy = 1.5f, Position = new Vector3(0, 2.0f, 0) };
		AddChild(_light);

		Machine = new StateMachine<Barrier>(this, "barrera").Add(new ClosedState()).Add(new OpeningState()).Add(new OpenState()).Add(new ClosingState());
		bool startOpen = StartsOpen || (Channel != "" && GameState.Instance.Story.TryGetValue("gate_" + Channel, out object v) && v is true);
		if (startOpen)
			Machine.Start<OpenState>();
		else
			Machine.Start<ClosedState>();
		Events.Bus.TriggerFired += OnTrigger;
	}

	public override void _ExitTree() => Events.Bus.TriggerFired -= OnTrigger;

	public override void _Process(double delta) => Machine.Update(delta);

	private void OnTrigger(string channel)
	{
		if (channel == Channel)
			Machine.Send("open");
		else if (channel == CloseChannel && CloseChannel != "")
			Machine.Send("close");
	}

	private sealed class ClosedState : State<Barrier>
	{
		public override bool OnEvent(string name, object data)
		{
			if (name != "open")
				return false;
			Go<OpeningState>();
			return true;
		}
	}

	private sealed class OpeningState : State<Barrier>
	{
		public override void Enter()
		{
			Barrier b = Owner;
			if (!b.StartsOpen)
				GameState.Instance.Story["gate_" + b.Channel] = true;
			Events.Sound("barrier_open", b.GlobalPosition);
			if (b.OpenMessage != "")
				Events.Message(b.OpenMessage, 3.0f);
		}

		public override void Update(double delta)
		{
			float k = 1.0f - Mathf.Clamp((float)TimeInState / 0.8f, 0.0f, 1.0f);
			float flicker = TimeInState < 0.4 && (int)(TimeInState * 30) % 2 == 0 ? 0.2f : 1.0f;
			Owner._mat.SetShaderParameter("strength", k * flicker);
			Owner._light.LightEnergy = 1.5f * k;
			if (TimeInState >= 0.8)
				Go<OpenState>();
		}
	}

	private sealed class OpenState : State<Barrier>
	{
		public override void Enter()
		{
			Barrier b = Owner;
			b._shape.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
			b._mat.SetShaderParameter("strength", 0.0f);
			b._light.Visible = false;
			b.Visible = false;
		}

		public override bool OnEvent(string name, object data)
		{
			if (name != "close")
				return false;
			Go<ClosingState>();
			return true;
		}
	}

	/// <summary>Se enciende: el campo crece en medio segundo y vuelve a bloquear.</summary>
	private sealed class ClosingState : State<Barrier>
	{
		public override void Enter()
		{
			Barrier b = Owner;
			b.Visible = true;
			b._light.Visible = true;
			b._shape.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
			Events.Sound("barrier_open", b.GlobalPosition);
		}

		public override void Update(double delta)
		{
			float k = Mathf.Clamp((float)TimeInState / 0.5f, 0.0f, 1.0f);
			Owner._mat.SetShaderParameter("strength", k);
			Owner._light.LightEnergy = 1.5f * k;
			if (TimeInState >= 0.5)
				Go<ClosedState>();
		}
	}
}
