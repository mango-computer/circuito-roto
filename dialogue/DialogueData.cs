using System.Collections.Generic;
using System.Text.Json;

/// <summary>Una conversación (dialogue/data/*.json): nodo inicial y nodos por id.</summary>
public sealed class DialogueGraph
{
	public string Start { get; set; } = "";
	public Dictionary<string, DialogueNode> Nodes { get; set; } = new();
}

/// <summary>
/// Nodo: línea opcional (speaker + line), asignaciones (set), órdenes (do) y una salida:
/// next, choices, branch o end.
/// </summary>
public sealed class DialogueNode
{
	public string Speaker { get; set; } = "";
	public string Line { get; set; }
	public Dictionary<string, JsonElement> Set { get; set; }
	public List<string> Do { get; set; }
	public string Next { get; set; }
	public List<DialogueChoice> Choices { get; set; }
	public List<DialogueCase> Branch { get; set; }
	public bool End { get; set; }
}

/// <summary>Opción que elige el jugador.</summary>
public sealed class DialogueChoice
{
	public string Text { get; set; } = "";
	public string To { get; set; } = "";
	public string If { get; set; }
	public Dictionary<string, JsonElement> Set { get; set; }
	public List<string> Do { get; set; }
}

/// <summary>Caso de un salto silencioso ("branch"); el último, sin "if", es el de por defecto.</summary>
public sealed class DialogueCase
{
	public string If { get; set; }
	public string To { get; set; } = "";
}

/// <summary>Personaje (dialogue/speakers.json): nombre, color del nombre y robot de su retrato 3D.</summary>
public sealed class SpeakerData
{
	public string Name { get; set; } = "";
	public string Color { get; set; } = "#ffffff";
	/// <summary>Id del robot en data/robots.json; vacío = sin retrato.</summary>
	public string Robot { get; set; } = "";
}
