using Godot;

/// <summary>
/// Acciones de entrada por defecto. Se registran al arrancar solo si no existen, así cualquier
/// acción definida en Proyecto → Configuración → Mapa de entrada tiene prioridad.
/// </summary>
public static class InputBindings
{
	public static void EnsureDefaults()
	{
		Add("move_left", Key(Godot.Key.A), Key(Godot.Key.Left), Axis(JoyAxis.LeftX, -1));
		Add("move_right", Key(Godot.Key.D), Key(Godot.Key.Right), Axis(JoyAxis.LeftX, 1));
		Add("move_up", Key(Godot.Key.W), Key(Godot.Key.Up), Axis(JoyAxis.LeftY, -1));
		Add("move_down", Key(Godot.Key.S), Key(Godot.Key.Down), Axis(JoyAxis.LeftY, 1));
		Add("aim_left", Axis(JoyAxis.RightX, -1));
		Add("aim_right", Axis(JoyAxis.RightX, 1));
		Add("aim_up", Axis(JoyAxis.RightY, -1));
		Add("aim_down", Axis(JoyAxis.RightY, 1));
		Add("fire", Mouse(MouseButton.Left), Key(Godot.Key.J), Axis(JoyAxis.TriggerRight, 1));
		Add("dash", Key(Godot.Key.Space), Key(Godot.Key.Shift), Button(JoyButton.A), Button(JoyButton.RightShoulder));
		Add("pulse", Mouse(MouseButton.Right), Key(Godot.Key.Q), Button(JoyButton.LeftShoulder), Axis(JoyAxis.TriggerLeft, 1));
		Add("interact", Key(Godot.Key.E), Button(JoyButton.Y));
		Add("pause", Key(Godot.Key.Escape), Key(Godot.Key.P), Button(JoyButton.Start));
		Add("debug_states", Key(Godot.Key.F3));
	}

	private static void Add(string action, params InputEvent[] events)
	{
		if (InputMap.HasAction(action))
			return;
		InputMap.AddAction(action, 0.25f);
		foreach (InputEvent e in events)
			InputMap.ActionAddEvent(action, e);
	}

	private static InputEventKey Key(Key key) => new() { PhysicalKeycode = key };

	private static InputEventMouseButton Mouse(MouseButton button) => new() { ButtonIndex = button };

	private static InputEventJoypadButton Button(JoyButton button) => new() { ButtonIndex = button };

	private static InputEventJoypadMotion Axis(JoyAxis axis, float value) => new() { Axis = axis, AxisValue = value };
}
