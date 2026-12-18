using System.Collections.Generic;
using System.Text.Json;
using Godot;

/// <summary>
/// Datos de la partida en curso (autoload "GameState"): vida, chatarra, mejoras, repetidores,
/// punto de control y variables de la historia. Cada cambio se anuncia en <see cref="Events"/>,
/// así el HUD, el audio o los diálogos reaccionan sin que GameState sepa que existen.
/// </summary>
public partial class GameState : Node
{
	public static GameState Instance { get; private set; }

	public const int BaseMaxHealth = 100;
	public const int MaxUpgradeLevel = 3;
	public static readonly string[] RelayIds = { "mercado", "industrial", "puerto" };
	public static readonly string[] UpgradeIds = { "blaster", "coolant", "armor", "emp" };
	private const string StoryVarsPath = "res://dialogue/vars.json";

	public bool Running { get; set; }
	public int Health { get; private set; } = BaseMaxHealth;
	public int MaxHealth => BaseMaxHealth + UpgradeLevel("armor") * 25;
	public int Scrap { get; private set; }
	public int Kills { get; private set; }
	public double PlayTime { get; private set; }
	public Vector3 CheckpointPosition { get; private set; }
	public bool HasCheckpoint { get; private set; }
	public string EndingId { get; private set; } = "";

	private readonly Dictionary<string, int> _upgrades = new();
	private readonly HashSet<string> _relaysOnline = new();
	public Dictionary<string, object> Story { get; } = new();

	public int RelaysOnline => _relaysOnline.Count;
	public int RelaysTotal => RelayIds.Length;
	public bool AllRelaysOnline => _relaysOnline.Count >= RelaysTotal;

	public override void _EnterTree() => Instance = this;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Pausable;
		NewGame();
		Running = false;
	}

	public override void _Process(double delta)
	{
		if (Running)
			PlayTime += delta;
	}

	public void NewGame()
	{
		Running = true;
		_upgrades.Clear();
		_relaysOnline.Clear();
		Health = MaxHealth;
		Scrap = 0;
		Kills = 0;
		PlayTime = 0.0;
		HasCheckpoint = false;
		ResumeAtCheckpoint = false;
		EndingId = "";
		LoadStoryDefaults();
	}

	/// <summary>Variables de la historia con su valor inicial (dialogue/vars.json).</summary>
	public void LoadStoryDefaults()
	{
		Story.Clear();
		var vars = JsonData.Load<Dictionary<string, JsonElement>>(StoryVarsPath);
		if (vars == null)
			return;
		foreach ((string key, JsonElement value) in vars)
			Story[key] = JsonData.ToPlain(value);
	}

	public bool StoryFlag(string key) => Story.TryGetValue(key, out object v) && v is true;

	public string StoryText(string key) => Story.TryGetValue(key, out object v) && v is string s ? s : "";

	// --- Vida ---

	public void Damage(int amount)
	{
		if (Health <= 0 || amount <= 0)
			return;
		Health = Mathf.Max(Health - amount, 0);
		Events.Bus.EmitSignal(Events.SignalName.PlayerHealthChanged, Health, MaxHealth);
		if (Health == 0)
			Events.Bus.EmitSignal(Events.SignalName.PlayerDied);
	}

	public void Heal(int amount)
	{
		if (Health <= 0)
			return;
		Health = Mathf.Min(Health + amount, MaxHealth);
		Events.Bus.EmitSignal(Events.SignalName.PlayerHealthChanged, Health, MaxHealth);
	}

	public void RestoreFullHealth()
	{
		Health = MaxHealth;
		Events.Bus.EmitSignal(Events.SignalName.PlayerHealthChanged, Health, MaxHealth);
	}

	// --- Chatarra y mejoras ---

	public void AddScrap(int amount)
	{
		Scrap += amount;
		Events.Bus.EmitSignal(Events.SignalName.ScrapChanged, Scrap);
	}

	public bool SpendScrap(int amount)
	{
		if (Scrap < amount)
			return false;
		Scrap -= amount;
		Events.Bus.EmitSignal(Events.SignalName.ScrapChanged, Scrap);
		return true;
	}

	public int UpgradeLevel(string id) => _upgrades.TryGetValue(id, out int level) ? level : 0;

	public static int UpgradeCost(int nextLevel) => 20 + nextLevel * 15;

	/// <summary>Sube una mejora si hay chatarra. Devuelve false si no se pudo.</summary>
	public bool BuyUpgrade(string id)
	{
		int next = UpgradeLevel(id) + 1;
		if (next > MaxUpgradeLevel || !SpendScrap(UpgradeCost(next)))
			return false;
		_upgrades[id] = next;
		Events.Bus.EmitSignal(Events.SignalName.UpgradeChanged, id, next);
		if (id == "armor")
			Heal(25);
		return true;
	}

	public void CountKill() => Kills++;

	// --- Repetidores y control ---

	public bool IsRelayOnline(string id) => _relaysOnline.Contains(id);

	public void SetRelayOnline(string id)
	{
		if (!_relaysOnline.Add(id))
			return;
		Story["relays_online"] = (double)_relaysOnline.Count;
		Events.Bus.EmitSignal(Events.SignalName.RelaysChanged, RelaysOnline, RelaysTotal);
	}

	public void SetCheckpoint(Vector3 position)
	{
		CheckpointPosition = position;
		HasCheckpoint = true;
	}

	public void Win(string endingId)
	{
		EndingId = endingId;
		Running = false;
		Events.Bus.EmitSignal(Events.SignalName.GameWon, endingId);
	}

	/// <summary>Al continuar: el jugador aparece en el punto de control guardado.</summary>
	public bool ResumeAtCheckpoint { get; set; }

	/// <summary>Rellena la partida desde un guardado (tras NewGame).</summary>
	public void Restore(SaveData data)
	{
		NewGame();
		Scrap = data.Scrap;
		Kills = data.Kills;
		PlayTime = data.PlayTime;
		foreach ((string id, int level) in data.Upgrades)
			if (System.Array.IndexOf(UpgradeIds, id) >= 0)
				_upgrades[id] = Mathf.Clamp(level, 0, MaxUpgradeLevel);
		foreach (string id in data.Relays)
			if (System.Array.IndexOf(RelayIds, id) >= 0)
				_relaysOnline.Add(id);
		foreach ((string key, JsonElement value) in data.Story)
			Story[key] = JsonData.ToPlain(value);
		Health = MaxHealth;
		if (data.Checkpoint is { Length: 3 })
		{
			CheckpointPosition = new Vector3(data.Checkpoint[0], data.Checkpoint[1], data.Checkpoint[2]);
			HasCheckpoint = true;
			ResumeAtCheckpoint = true;
		}
	}

	public static string FormatTime(double seconds)
	{
		int total = (int)seconds;
		return $"{total / 60}:{total % 60:00}";
	}
}
