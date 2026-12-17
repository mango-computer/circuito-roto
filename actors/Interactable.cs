using Godot;

/// <summary>
/// Zona con la que el jugador puede interactuar (E / botón Y). Se registra en el jugador al entrar
/// y anuncia la interacción con la señal <see cref="Interacted"/>; quien la contiene decide qué pasa.
/// </summary>
public partial class Interactable : Area3D
{
	[Signal] public delegate void InteractedEventHandler(Player player);

	[Export] public string Prompt { get; set; } = "Interactuar";
	[Export] public bool Enabled { get; set; } = true;

	public override void _Ready()
	{
		CollisionLayer = Layers.Interaction;
		CollisionMask = Layers.Player;
		Monitorable = false;
		BodyEntered += OnBodyEntered;
		BodyExited += OnBodyExited;
	}

	private void OnBodyEntered(Node3D body)
	{
		if (body is Player p)
			p.RegisterInteractable(this);
	}

	private void OnBodyExited(Node3D body)
	{
		if (body is Player p)
			p.UnregisterInteractable(this);
	}

	public void Interact(Player player)
	{
		if (Enabled)
			EmitSignal(SignalName.Interacted, player);
	}
}
