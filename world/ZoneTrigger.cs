using Godot;

/// <summary>
/// Zona invisible que reacciona cuando el jugador entra: anuncia el distrito, cambia el objetivo,
/// dispara un canal o inicia un diálogo. Una sola vez si así se indica.
/// </summary>
public partial class ZoneTrigger : Area3D
{
	[Export] public string ZoneName { get; set; } = "";
	[Export] public string Objective { get; set; } = "";
	[Export] public string Channel { get; set; } = "";
	[Export] public string Dialogue { get; set; } = "";
	/// <summary>Comentario de radio "personaje|texto" que se muestra sin parar la partida.</summary>
	[Export] public string Radio { get; set; } = "";
	[Export] public Vector3 Size { get; set; } = new(20, 6, 20);
	[Export] public bool Once { get; set; } = true;

	private bool _fired;

	public override void _Ready()
	{
		CollisionLayer = 0;
		CollisionMask = Layers.Player;
		AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Size }, Position = Vector3.Up * Size.Y / 2.0f });
		BodyEntered += OnBodyEntered;
	}

	/// <summary>Si ya hay una conversación abierta, espera a que termine: la de la zona no se pierde.</summary>
	private void StartDialogue()
	{
		if (DialogueManager.Instance == null || DialogueManager.Instance.Start(Dialogue))
			return;
		void Retry(string _)
		{
			Events.Bus.DialogueFinished -= Retry;
			Callable.From(StartDialogue).CallDeferred();
		}
		Events.Bus.DialogueFinished += Retry;
	}

	private void OnBodyEntered(Node3D body)
	{
		if (body is not Player || (Once && _fired))
			return;
		_fired = true;
		if (ZoneName != "")
			Events.Bus.EmitSignal(Events.SignalName.ZoneEntered, ZoneName);
		if (Objective != "")
			Events.Objective(Objective);
		if (Channel != "")
			Events.Trigger(Channel);
		if (Dialogue != "")
			StartDialogue();
		if (Radio != "")
		{
			string[] parts = Radio.Split('|', 2);
			Events.Bus.EmitSignal(Events.SignalName.Radio, parts[0], parts.Length > 1 ? parts[1] : "");
		}
	}
}
