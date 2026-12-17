using Godot;

/// <summary>
/// Bus de eventos global (autoload "Events"). Quien provoca algo lo anuncia aquí y no sabe quién escucha:
/// la cámara tiembla, suena el audio, el HUD se actualiza y la IA oye el ruido sin conocerse entre sí.
/// Emitir: <c>Events.Bus.EmitSignal(Events.SignalName.X, ...)</c> o los atajos de abajo.
/// Escuchar desde C#: <c>Events.Bus.X += Handler;</c> y quitarlo en <c>_ExitTree</c>, porque el bus vive más que la escena.
/// </summary>
public partial class Events : Node
{
	public static Events Bus { get; private set; }

	// --- Jugador ---
	[Signal] public delegate void PlayerHealthChangedEventHandler(int health, int maxHealth);
	[Signal] public delegate void PlayerHeatChangedEventHandler(float heat, bool overheated);
	[Signal] public delegate void PlayerAbilityChangedEventHandler(float charge);
	[Signal] public delegate void PlayerDiedEventHandler();
	[Signal] public delegate void PlayerRespawnedEventHandler();
	[Signal] public delegate void ScrapChangedEventHandler(int scrap);
	[Signal] public delegate void UpgradeChangedEventHandler(string upgrade, int level);

	// --- Combate ---
	[Signal] public delegate void DamageDealtEventHandler(Node3D target, int amount, Vector3 at);
	[Signal] public delegate void EnemyKilledEventHandler(Node3D enemy, string kind, Vector3 at);
	[Signal] public delegate void ExplosionRequestedEventHandler(Vector3 at, float size, string kind);
	[Signal] public delegate void NoiseMadeEventHandler(Vector3 at, float radius);
	[Signal] public delegate void SparksRequestedEventHandler(Vector3 at, Vector3 normal, Color color);

	// --- Sensaciones (cámara, tiempo, audio) ---
	[Signal] public delegate void CameraShakeRequestedEventHandler(float trauma);
	[Signal] public delegate void HitStopRequestedEventHandler(float seconds);
	[Signal] public delegate void SoundRequestedEventHandler(string sound, Vector3 at);

	// --- Mundo y objetivos ---
	[Signal] public delegate void MessageShownEventHandler(string text, float seconds);
	[Signal] public delegate void PromptChangedEventHandler(string text);
	[Signal] public delegate void ObjectiveChangedEventHandler(string text);
	[Signal] public delegate void ZoneEnteredEventHandler(string zoneName);
	[Signal] public delegate void RelayStateChangedEventHandler(string relayId, string state, float progress);
	[Signal] public delegate void RelaysChangedEventHandler(int online, int total);
	[Signal] public delegate void CheckpointReachedEventHandler(Vector3 at);
	/// <summary>Un canal de progresión se activa (tutorial hecho, repetidor en línea...). Las barreras escuchan.</summary>
	[Signal] public delegate void TriggerFiredEventHandler(string channel);
	/// <summary>Dónde está el objetivo actual (la flecha del HUD apunta allí).</summary>
	[Signal] public delegate void ObjectiveMarkerChangedEventHandler(Vector3 at, bool visible);

	// --- Jefe ---
	[Signal] public delegate void BossStartedEventHandler(string bossName, int maxHealth);
	[Signal] public delegate void BossHealthChangedEventHandler(int health, int maxHealth);
	[Signal] public delegate void BossPhaseChangedEventHandler(int phase);
	[Signal] public delegate void BossDefeatedEventHandler();

	// --- Diálogo y final ---
	[Signal] public delegate void DialogueStartedEventHandler(string dialogueId);
	[Signal] public delegate void DialogueFinishedEventHandler(string dialogueId);
	/// <summary>Comentario por radio que no detiene la partida (subtítulo en el HUD).</summary>
	[Signal] public delegate void RadioEventHandler(string speakerId, string text);
	[Signal] public delegate void GameWonEventHandler(string endingId);

	public override void _EnterTree()
	{
		Bus = this;
		InputBindings.EnsureDefaults();
	}

	public override void _ExitTree()
	{
		if (Bus == this)
			Bus = null;
	}

	// Atajos para los eventos más frecuentes.
	public static void Shake(float trauma) => Bus?.EmitSignal(SignalName.CameraShakeRequested, trauma);

	public static void HitStop(float seconds) => Bus?.EmitSignal(SignalName.HitStopRequested, seconds);

	public static void Sound(string sound, Vector3 at) => Bus?.EmitSignal(SignalName.SoundRequested, sound, at);

	public static void Noise(Vector3 at, float radius) => Bus?.EmitSignal(SignalName.NoiseMade, at, radius);

	public static void Explosion(Vector3 at, float size, string kind = "ground") =>
		Bus?.EmitSignal(SignalName.ExplosionRequested, at, size, kind);

	public static void Sparks(Vector3 at, Vector3 normal, Color color) =>
		Bus?.EmitSignal(SignalName.SparksRequested, at, normal, color);

	public static void Message(string text, float seconds = 3.0f) => Bus?.EmitSignal(SignalName.MessageShown, text, seconds);

	public static void Prompt(string text) => Bus?.EmitSignal(SignalName.PromptChanged, text);

	public static void Objective(string text) => Bus?.EmitSignal(SignalName.ObjectiveChanged, text);

	public static void Trigger(string channel) => Bus?.EmitSignal(SignalName.TriggerFired, channel);

	public static void ObjectiveAt(Vector3 at, bool visible = true) => Bus?.EmitSignal(SignalName.ObjectiveMarkerChanged, at, visible);
}
