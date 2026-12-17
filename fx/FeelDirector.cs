using Godot;

/// <summary>
/// Congelación de impacto (hit-stop): al recibir Events.HitStopRequested baja la escala de tiempo
/// un instante. El temporizador ignora la escala de tiempo para poder volver a la normalidad.
/// </summary>
public partial class FeelDirector : Node
{
	[Export] public float StopScale { get; set; } = 0.05f;

	private int _activeStops;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		Events.Bus.HitStopRequested += OnHitStop;
	}

	public override void _ExitTree()
	{
		Events.Bus.HitStopRequested -= OnHitStop;
		Engine.TimeScale = 1.0;
	}

	private void OnHitStop(float seconds)
	{
		_activeStops++;
		Engine.TimeScale = StopScale;
		SceneTreeTimer timer = GetTree().CreateTimer(seconds, processAlways: true, processInPhysics: false, ignoreTimeScale: true);
		timer.Timeout += () =>
		{
			_activeStops--;
			if (_activeStops <= 0)
				Engine.TimeScale = 1.0;
		};
	}
}
