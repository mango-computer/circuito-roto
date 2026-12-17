using System.Collections.Generic;
using Godot;

/// <summary>
/// Guion de la partida en un solo sitio. Escucha los canales del bus (Events.TriggerFired) y, para
/// cada uno, abre un diálogo, cambia el objetivo y mueve la flecha del HUD hacia el siguiente sitio.
/// Los repetidores, barricadas y zonas solo anuncian lo que pasa; aquí se decide qué significa.
/// </summary>
public partial class StoryDirector : Node
{
	private sealed record Beat(string Dialogue, string Objective, string MarkerGroup, string MarkerId);

	private static readonly Dictionary<string, Beat> Beats = new()
	{
		["game_start"] = new("intro", "Destruye la barricada con el barril explosivo", "tutorial_barricade", ""),
		["tutorial"] = new("tutorial_done", "Llega al repetidor del Mercado", "relays", "mercado"),
		["relay_mercado"] = new("relay1_done", "Reinicia el repetidor del Polígono Industrial", "relays", "industrial"),
		["relay_industrial"] = new("relay2_done", "Reinicia el repetidor del Puerto", "relays", "puerto"),
		["relays_all"] = new("relays_all", "Entra en la Plaza Central y detén a NODO", "boss_arena", ""),
		["boss_defeated"] = new("boss_end", "", "", ""),
	};

	private readonly Queue<string> _pending = new();

	public override void _Ready()
	{
		Events.Bus.TriggerFired += OnTrigger;
		Events.Bus.DialogueFinished += OnDialogueFinished;
		if (GameState.Instance.StoryFlag("intro_seen"))
		{
			GetTree().CreateTimer(1.2).Timeout += RestoreObjective;
			return;
		}
		// El primer diálogo, después del fundido de entrada.
		if (!GameState.Instance.StoryFlag("intro_seen"))
			GetTree().CreateTimer(1.4).Timeout += () =>
			{
				GameState.Instance.Story["intro_seen"] = true;
				OnTrigger("game_start");
			};
	}

	public override void _ExitTree()
	{
		Events.Bus.TriggerFired -= OnTrigger;
		Events.Bus.DialogueFinished -= OnDialogueFinished;
	}

	private void OnTrigger(string channel)
	{
		if (!Beats.TryGetValue(channel, out Beat beat))
			return;
		if (beat.Objective != "")
			Events.Objective(beat.Objective);
		PointAt(beat);
		if (beat.Dialogue == "")
			return;
		if (!DialogueManager.Instance.Start(beat.Dialogue))
			_pending.Enqueue(beat.Dialogue); // Ya había una conversación abierta: va después.
	}

	/// <summary>Al continuar un guardado: el objetivo y la flecha según lo que ya está hecho.</summary>
	private void RestoreObjective()
	{
		GameState gs = GameState.Instance;
		string beat = !gs.StoryFlag("broken_tutorial") ? "game_start"
			: !gs.IsRelayOnline("mercado") ? "tutorial"
			: !gs.IsRelayOnline("industrial") ? "relay_mercado"
			: !gs.IsRelayOnline("puerto") ? "relay_industrial"
			: "relays_all";
		Beat b = Beats[beat];
		Events.Objective(b.Objective);
		PointAt(b);
		Events.Message("Partida recuperada en la última estación de carga", 3.0f);
	}

	private void OnDialogueFinished(string id)
	{
		if (_pending.Count > 0)
			Callable.From(() => DialogueManager.Instance.Start(_pending.Dequeue())).CallDeferred();
	}

	private void PointAt(Beat beat)
	{
		if (beat.MarkerGroup == "")
		{
			Events.ObjectiveAt(Vector3.Zero, false);
			return;
		}
		foreach (Node n in GetTree().GetNodesInGroup(beat.MarkerGroup))
		{
			if (n is not Node3D node)
				continue;
			if (beat.MarkerId != "" && !(n is Relay r && r.RelayId == beat.MarkerId))
				continue;
			Events.ObjectiveAt(node.GlobalPosition);
			return;
		}
	}
}
