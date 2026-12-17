using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

/// <summary>
/// Recorre un grafo de diálogo. No dibuja nada: avisa con eventos y espera a que
/// el cuadro de diálogo llame a Advance() o Choose().
/// </summary>
public sealed class DialogueRunner
{
	public event Action<string, string> LineShown;          // personaje, texto
	public event Action<List<DialogueChoice>> ChoicesShown;
	public event Action<string, string> CommandIssued;      // orden, argumento
	public event Action Finished;

	public DialogueGraph Graph { get; }
	/// <summary>Variables de la historia (es GameState.Story: sobreviven a la conversación).</summary>
	public Dictionary<string, object> Vars { get; }
	public string CurrentId { get; private set; } = "";
	public bool WaitingContinue { get; private set; }
	public bool IsFinished { get; private set; }
	/// <summary>Opciones que se están mostrando ahora mismo.</summary>
	public IReadOnlyList<DialogueChoice> Choices => _choices;

	private readonly DialogueExpr.Lookup _gameLookup;
	private string _nextId = "";
	private readonly List<DialogueChoice> _choices = new();

	public DialogueRunner(DialogueGraph graph, Dictionary<string, object> storyVars, DialogueExpr.Lookup gameLookup)
	{
		Graph = graph;
		Vars = storyVars;
		_gameLookup = gameLookup;
	}

	public void Start() => Goto(Graph.Start);

	/// <summary>El jugador pide continuar tras una línea sin opciones.</summary>
	public void Advance()
	{
		if (!WaitingContinue)
			return;
		WaitingContinue = false;
		Goto(_nextId);
	}

	/// <summary>El jugador elige la opción "index" de las que se le mostraron.</summary>
	public void Choose(int index)
	{
		if (index < 0 || index >= _choices.Count)
			return;
		DialogueChoice choice = _choices[index];
		_choices.Clear();
		// Los costes van en la transición: se pagan una vez aunque se vuelva al nodo.
		ApplySet(choice.Set);
		RunDo(choice.Do);
		Goto(choice.To);
	}

	public bool LookupVar(string name, out object value)
	{
		if (Vars.TryGetValue(name, out value))
			return true;
		return _gameLookup(name, out value);
	}

	public bool Passes(string condition) =>
		string.IsNullOrEmpty(condition) || DialogueExpr.Evaluate(condition, LookupVar) is true;

	private void Goto(string nodeId)
	{
		// Bucle en vez de recursión: los saltos silenciosos encadenados no llenan la pila.
		for (int guard = 0; guard < 100; guard++)
		{
			if (nodeId == null || !Graph.Nodes.TryGetValue(nodeId, out DialogueNode node))
			{
				GD.PushError($"Diálogo: el nodo «{nodeId}» no existe");
				Finish();
				return;
			}
			CurrentId = nodeId;
			ApplySet(node.Set);
			RunDo(node.Do);

			if (node.Branch != null)
			{
				nodeId = null;
				foreach (DialogueCase option in node.Branch)
				{
					if (Passes(option.If))
					{
						nodeId = option.To;
						break;
					}
				}
				continue;
			}
			if (node.End)
			{
				Finish();
				return;
			}
			bool hasLine = node.Line != null;
			if (hasLine)
				LineShown?.Invoke(node.Speaker ?? "", node.Line);
			if (node.Choices != null)
			{
				_choices.Clear();
				foreach (DialogueChoice choice in node.Choices)
				{
					if (Passes(choice.If))
						_choices.Add(choice);
				}
				if (_choices.Count == 0)
				{
					GD.PushError($"Diálogo: ninguna opción disponible en «{nodeId}»");
					Finish();
					return;
				}
				ChoicesShown?.Invoke(new List<DialogueChoice>(_choices));
				return;
			}
			if (node.Next != null)
			{
				if (hasLine)
				{
					_nextId = node.Next;
					WaitingContinue = true;
					return;
				}
				nodeId = node.Next; // Sin línea: salto directo.
				continue;
			}
			GD.PushError($"Diálogo: el nodo «{nodeId}» no tiene salida");
			Finish();
			return;
		}
		GD.PushError("Diálogo: demasiados saltos seguidos (¿bucle de branch?)");
		Finish();
	}

	/// <summary>Valor de una asignación: un texto es una expresión; true/false y números, literales.</summary>
	public object ValueOf(JsonElement value) => value.ValueKind == JsonValueKind.String
		? DialogueExpr.Evaluate(value.GetString(), LookupVar)
		: JsonData.ToPlain(value);

	private void ApplySet(Dictionary<string, JsonElement> sets)
	{
		if (sets == null)
			return;
		// Primero se calculan todos los valores y luego se guardan, para que dos
		// asignaciones del mismo bloque no se vean entre sí.
		var updates = new Dictionary<string, object>();
		foreach (var (key, value) in sets)
		{
			if (!Vars.ContainsKey(key))
			{
				GD.PushError($"Diálogo: «{key}» no está declarada en vars.json");
				continue;
			}
			updates[key] = ValueOf(value);
		}
		foreach (var (key, value) in updates)
			Vars[key] = value;
	}

	private void RunDo(List<string> commands)
	{
		if (commands == null)
			return;
		foreach (string entry in commands)
		{
			string[] parts = entry.Split(':', 2);
			CommandIssued?.Invoke(parts[0], parts.Length > 1 ? parts[1] : "");
		}
	}

	private void Finish()
	{
		if (IsFinished)
			return;
		IsFinished = true;
		WaitingContinue = false;
		Finished?.Invoke();
	}
}
