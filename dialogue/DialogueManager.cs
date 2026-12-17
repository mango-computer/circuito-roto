using System.Collections.Generic;
using System.Text.RegularExpressions;
using Godot;

/// <summary>
/// Autoload "Dialogue": abre conversaciones (dialogue/data/*.json), las conecta con el cuadro de
/// diálogo y ejecuta sus órdenes ("do"). Anuncia el principio y el final en el bus de eventos;
/// GameFlow pasa entonces a su estado Diálogo y jugador y enemigos se quedan quietos.
/// </summary>
public partial class DialogueManager : Node
{
	public static DialogueManager Instance { get; private set; }

	private const string DataDir = "res://dialogue/data/";
	private const string SpeakersPath = "res://dialogue/speakers.json";

	/// <summary>Órdenes que puede usar un diálogo. El validador de las pruebas rechaza cualquier otra.</summary>
	public static readonly string[] Commands =
	{
		"give_scrap", "take_scrap", "buy_upgrade", "heal", "refill_pulse", "trigger",
		"message", "objective", "boss_fight", "win",
	};
	/// <summary>Valores del juego que los diálogos pueden leer (no escribir).</summary>
	public static readonly string[] GameVars =
	{
		"scrap", "health", "max_health", "kills", "relays_online",
		"upgrade_blaster", "upgrade_coolant", "upgrade_armor", "upgrade_emp",
		"cost_blaster", "cost_coolant", "cost_armor", "cost_emp",
	};
	/// <summary>Tras cerrar, se ignora la entrada un instante para que la misma tecla no dispare.</summary>
	private const ulong InputGraceMsec = 250;

	public bool Active { get; private set; }
	public Dictionary<string, SpeakerData> Speakers { get; private set; } = new();
	public DialogueBox Box { get; private set; }
	public DialogueRunner Runner { get; private set; }
	public string CurrentId { get; private set; } = "";

	private ulong _closedAtMsec;
	private bool _everClosed;
	private string _pendingWin = "";
	private readonly Dictionary<string, DialogueGraph> _cache = new();
	private static readonly Regex Placeholder = new(@"\{(\w+)\}");

	public override void _EnterTree()
	{
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;
	}

	public override void _Ready()
	{
		Speakers = JsonData.Load<Dictionary<string, SpeakerData>>(SpeakersPath) ?? new();
		Box = new DialogueBox();
		AddChild(Box);
		Box.AdvanceRequested += () => Runner?.Advance();
		Box.ChoiceMade += index => Runner?.Choose(index);
	}

	public static string PathOf(string id) => id.StartsWith("res://") ? id : DataDir + id + ".json";

	public DialogueGraph LoadGraph(string id)
	{
		string path = PathOf(id);
		if (!_cache.TryGetValue(path, out DialogueGraph graph))
		{
			graph = JsonData.Load<DialogueGraph>(path);
			_cache[path] = graph;
		}
		return graph;
	}

	/// <summary>Abre la conversación "id" (nombre del archivo sin .json). False si ya hay una abierta.</summary>
	public bool Start(string id)
	{
		if (Active)
			return false;
		DialogueGraph graph = LoadGraph(id);
		if (graph == null)
			return false;
		GameState gs = GameState.Instance;
		Runner = new DialogueRunner(graph, gs.Story, LookupGameVar);
		Runner.LineShown += OnLine;
		Runner.ChoicesShown += OnChoices;
		Runner.CommandIssued += RunCommand;
		Runner.Finished += Finish;
		Active = true;
		CurrentId = id;
		_pendingWin = "";
		Events.Prompt("");
		Box.Open();
		Events.Bus.EmitSignal(Events.SignalName.DialogueStarted, id);
		Runner.Start();
		return true;
	}

	/// <summary>True mientras hay conversación o justo después de cerrarla.</summary>
	public bool IsBusy() => Active || (_everClosed && Time.GetTicksMsec() - _closedAtMsec < InputGraceMsec);

	public static bool LookupGameVar(string name, out object value)
	{
		GameState gs = GameState.Instance;
		value = name switch
		{
			"scrap" => gs.Scrap,
			"health" => gs.Health,
			"max_health" => gs.MaxHealth,
			"kills" => gs.Kills,
			"relays_online" => gs.RelaysOnline,
			"upgrade_blaster" => gs.UpgradeLevel("blaster"),
			"upgrade_coolant" => gs.UpgradeLevel("coolant"),
			"upgrade_armor" => gs.UpgradeLevel("armor"),
			"upgrade_emp" => gs.UpgradeLevel("emp"),
			"cost_blaster" => GameState.UpgradeCost(gs.UpgradeLevel("blaster") + 1),
			"cost_coolant" => GameState.UpgradeCost(gs.UpgradeLevel("coolant") + 1),
			"cost_armor" => GameState.UpgradeCost(gs.UpgradeLevel("armor") + 1),
			"cost_emp" => GameState.UpgradeCost(gs.UpgradeLevel("emp") + 1),
			_ => null,
		};
		return value != null;
	}

	/// <summary>Sustituye {variable} en el texto por su valor (historia o juego).</summary>
	public string Interpolate(string text) => Placeholder.Replace(text, m =>
	{
		if (Runner != null && Runner.LookupVar(m.Groups[1].Value, out object v))
			return v is double d ? ((int)d).ToString() : v?.ToString() ?? "";
		return m.Value;
	});

	private void OnLine(string speakerId, string text)
	{
		Speakers.TryGetValue(speakerId, out SpeakerData speaker);
		if (speakerId != "" && speaker == null)
			GD.PushError($"Diálogo: el personaje «{speakerId}» no está en speakers.json");
		Box.ShowLine(speaker, Interpolate(Tr(text)));
	}

	private void OnChoices(List<DialogueChoice> choices)
	{
		var shown = new List<DialogueChoice>();
		foreach (DialogueChoice c in choices)
			shown.Add(new DialogueChoice { Text = Interpolate(Tr(c.Text)), To = c.To });
		Box.ShowChoices(shown);
	}

	/// <summary>Cierra la conversación en curso (también la usan las pruebas).</summary>
	public void Finish()
	{
		if (!Active)
			return;
		Box.Close();
		Active = false;
		Runner = null;
		_closedAtMsec = Time.GetTicksMsec();
		_everClosed = true;
		string id = CurrentId;
		Events.Bus.EmitSignal(Events.SignalName.DialogueFinished, id);
		if (_pendingWin != "")
			GameState.Instance.Win(_pendingWin);
	}

	public void RunCommand(string command, string argument)
	{
		GameState gs = GameState.Instance;
		switch (command)
		{
			case "give_scrap":
				gs.AddScrap(argument.ToInt());
				Events.Message($"+{argument} de chatarra", 1.5f);
				break;
			case "take_scrap":
				gs.SpendScrap(argument.ToInt());
				Events.Message($"-{argument} de chatarra", 1.5f);
				break;
			case "buy_upgrade":
				if (gs.BuyUpgrade(argument))
				{
					Events.Sound("upgrade", Vector3.Zero);
					Events.Message($"Mejora instalada: {UpgradeName(argument)} nivel {gs.UpgradeLevel(argument)}", 2.0f);
				}
				break;
			case "heal":
				gs.RestoreFullHealth();
				break;
			case "refill_pulse":
				(GetTree().GetFirstNodeInGroup("player") as Player)?.Pulse.Refill();
				break;
			case "trigger":
				Events.Trigger(argument);
				break;
			case "message":
				Events.Message(argument, 3.0f);
				break;
			case "objective":
				Events.Objective(argument);
				break;
			case "boss_fight":
				GetTree().CallGroup("boss", "StartFight", argument == "weak");
				break;
			case "win":
				// Se aplica al cerrar el cuadro, para que la pantalla final no lo tape.
				_pendingWin = argument != "" ? argument : "demolicion";
				break;
			default:
				GD.PushError($"Diálogo: orden desconocida «{command}»");
				break;
		}
	}

	public static string UpgradeName(string id) => id switch
	{
		"blaster" => "Bláster",
		"coolant" => "Refrigeración",
		"armor" => "Blindaje",
		"emp" => "Pulso",
		_ => id,
	};
}
