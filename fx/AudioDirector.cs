using System.Collections.Generic;
using Godot;

/// <summary>
/// Sonido del nivel: reproduce los efectos que pide el bus (Events.SoundRequested) con un grupo de
/// reproductores 3D reutilizables, y cruza dos bucles de música (calma / combate) según cuántos
/// robots están persiguiendo al jugador o si hay un jefe.
/// </summary>
public partial class AudioDirector : Node
{
	private const int Voices3D = 16;
	private const int Voices2D = 4;

	private static Dictionary<string, AudioStreamWav> _library;
	private static AudioStreamWav _calm;
	private static AudioStreamWav _combat;

	private readonly List<AudioStreamPlayer3D> _voices = new();
	private readonly List<AudioStreamPlayer> _uiVoices = new();
	private readonly Dictionary<string, ulong> _lastPlayed = new();
	private int _next;
	private int _nextUi;
	private AudioStreamPlayer _calmPlayer;
	private AudioStreamPlayer _combatPlayer;
	private float _combatMix;
	private double _checkTimer;
	private bool _bossActive;

	public static void EnsureBuses()
	{
		foreach (string bus in new[] { "SFX", "Music" })
		{
			if (AudioServer.GetBusIndex(bus) >= 0)
				continue;
			AudioServer.AddBus();
			int index = AudioServer.BusCount - 1;
			AudioServer.SetBusName(index, bus);
			AudioServer.SetBusSend(index, "Master");
		}
	}

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		EnsureBuses();
		_library ??= PerfProbe.Measure("sonidos sintetizados", SfxSynth.BuildLibrary);
		_calm ??= PerfProbe.Measure("música tranquila", () => SfxSynth.Music(false));
		_combat ??= PerfProbe.Measure("música de combate", () => SfxSynth.Music(true));
		for (int i = 0; i < Voices3D; i++)
		{
			var v = new AudioStreamPlayer3D { Bus = "SFX", UnitSize = 18.0f, MaxDistance = 90.0f, AttenuationFilterCutoffHz = 20500 };
			AddChild(v);
			_voices.Add(v);
		}
		for (int i = 0; i < Voices2D; i++)
		{
			var v = new AudioStreamPlayer { Bus = "SFX" };
			AddChild(v);
			_uiVoices.Add(v);
		}
		_calmPlayer = new AudioStreamPlayer { Stream = _calm, Bus = "Music", VolumeDb = -8.0f, Autoplay = true };
		_combatPlayer = new AudioStreamPlayer { Stream = _combat, Bus = "Music", VolumeDb = -60.0f, Autoplay = true };
		AddChild(_calmPlayer);
		AddChild(_combatPlayer);
		// Las dos pistas duran lo mismo y se relanzan juntas al terminar (ver SfxSynth.ToWav).
		_calmPlayer.Finished += () =>
		{
			_calmPlayer.Play();
			_combatPlayer.Play();
		};
		// El oyente va con la cámara, a ras de suelo en el punto que sigue.
		if (GetParent().GetNodeOrNull<Node3D>("CameraRig") is Node3D rig)
		{
			var listener = new AudioListener3D();
			rig.AddChild(listener);
			listener.MakeCurrent();
		}
		Events.Bus.SoundRequested += Play;
		Events.Bus.BossStarted += OnBossStarted;
		Events.Bus.BossDefeated += OnBossDefeated;
	}

	public override void _ExitTree()
	{
		Events.Bus.SoundRequested -= Play;
		Events.Bus.BossStarted -= OnBossStarted;
		Events.Bus.BossDefeated -= OnBossDefeated;
	}

	private void OnBossStarted(string name, int max) => _bossActive = true;

	private void OnBossDefeated() => _bossActive = false;

	public void Play(string sound, Vector3 at)
	{
		if (!_library.TryGetValue(sound, out AudioStreamWav stream))
			return;
		// Un mismo sonido no se repite en menos de 40 ms (ráfagas, varios impactos a la vez).
		ulong now = Time.GetTicksMsec();
		if (_lastPlayed.TryGetValue(sound, out ulong last) && now - last < 40)
			return;
		_lastPlayed[sound] = now;
		float pitch = (float)GD.RandRange(0.93, 1.07);
		if (at == Vector3.Zero)
		{
			AudioStreamPlayer ui = _uiVoices[_nextUi];
			_nextUi = (_nextUi + 1) % _uiVoices.Count;
			ui.Stream = stream;
			ui.PitchScale = pitch;
			ui.Play();
			return;
		}
		AudioStreamPlayer3D v = _voices[_next];
		_next = (_next + 1) % _voices.Count;
		v.Stream = stream;
		v.GlobalPosition = at;
		v.PitchScale = pitch;
		v.Play();
	}

	public override void _Process(double delta)
	{
		_checkTimer -= delta;
		if (_checkTimer <= 0.0)
		{
			_checkTimer = 0.5;
			int hunting = 0;
			foreach (Node n in GetTree().GetNodesInGroup("enemies"))
				if (n is Enemy e && e.IsAlive && e.Awareness >= 1.0f)
					hunting++;
			_targetCombat = _bossActive || hunting > 0 ? 1.0f : 0.0f;
		}
		_combatMix = Mathf.MoveToward(_combatMix, _targetCombat, (float)delta * (_targetCombat > _combatMix ? 1.5f : 0.25f));
		_calmPlayer.VolumeDb = Mathf.LinearToDb(Mathf.Max(1.0f - _combatMix, 0.001f)) - 8.0f;
		_combatPlayer.VolumeDb = Mathf.LinearToDb(Mathf.Max(_combatMix, 0.001f)) - 6.0f;
	}

	private float _targetCombat;
}
