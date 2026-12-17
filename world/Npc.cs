using Godot;

/// <summary>
/// Robot amistoso con el que se habla (E): Chispa, Cargo, el Vigía. Mira al jugador cuando está
/// cerca y abre su diálogo. Si se indica, solo habla una vez.
/// </summary>
public partial class Npc : Node3D
{
	[Export] public string RobotId { get; set; } = "cargo";
	[Export] public string Dialogue { get; set; } = "cargo";
	[Export] public string Prompt { get; set; } = "Hablar";
	[Export] public bool Once { get; set; }
	[Export] public string DisplayName { get; set; } = "";
	/// <summary>Variable de la historia que, si ya tiene valor, desactiva la conversación (p. ej. vigia_choice).</summary>
	[Export] public string DoneFlag { get; set; } = "";

	public RobotRig Rig { get; private set; }

	private Interactable _interact;
	private Label3D _name;

	public override void _Ready()
	{
		AddToGroup("npcs");
		Rig = new RobotRig { RobotId = RobotId };
		AddChild(Rig);
		Rig.SnapTo(Rotation.Y, Rotation.Y);
		Rotation = Vector3.Zero;
		var body = new StaticBody3D { CollisionLayer = Layers.World };
		body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = Rig.Radius * 0.7f, Height = Rig.Height }, Position = Vector3.Up * Rig.Height / 2.0f });
		AddChild(body);
		_interact = new Interactable { Prompt = Prompt };
		_interact.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = Rig.Radius + 3.0f, Height = 5.0f }, Position = Vector3.Up * 2.5f });
		AddChild(_interact);
		_interact.Interacted += OnInteracted;
		if (DoneFlag != "" && GameState.Instance.Story.TryGetValue(DoneFlag, out object done) && done is true or string { Length: > 0 })
			_interact.Enabled = false;
		if (DisplayName != "")
		{
			_name = new Label3D
			{
				Text = DisplayName,
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				FontSize = 64,
				OutlineSize = 16,
				PixelSize = 0.012f,
				Modulate = new Color(0.8f, 1.0f, 0.7f),
				Position = Vector3.Up * (Rig.Height + 0.8f),
			};
			AddChild(_name);
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		if (GetTree().GetFirstNodeInGroup("player") is not Node3D player)
			return;
		Vector3 to = Enemy.Flat(player.GlobalPosition - GlobalPosition);
		if (to.Length() < 14.0f && to.LengthSquared() > 0.1f)
			Rig.AimYaw = Combat.YawOf(to);
	}

	private void OnInteracted(Player player)
	{
		if (DialogueManager.Instance == null || !DialogueManager.Instance.Start(Dialogue))
			return;
		if (Once)
			_interact.Enabled = false;
	}
}
