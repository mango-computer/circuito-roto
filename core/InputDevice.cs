using Godot;

/// <summary>Con qué está jugando el jugador ahora mismo (el último dispositivo que envió entrada).</summary>
public enum InputKind { KeyboardMouse, Gamepad, Touch }

/// <summary>
/// Detección del último dispositivo usado, para cambiar los textos de ayuda ("[E]", "[Y]", "Usar")
/// y para que el apuntado con ratón no se active con los toques: en móvil cada toque genera también
/// un evento de ratón emulado (con Device == DeviceIdEmulation) que hay que ignorar.
/// </summary>
public static class InputDevice
{
	public static InputKind Last { get; private set; } = OS.HasFeature("mobile") ? InputKind.Touch : InputKind.KeyboardMouse;

	public static bool IsTouch => Last == InputKind.Touch;

	/// <summary>Se anuncia cuando cambia (el HUD actualiza sus textos).</summary>
	public static event System.Action<InputKind> Changed;

	public static void Observe(InputEvent e)
	{
		InputKind? kind = e switch
		{
			InputEventScreenTouch or InputEventScreenDrag => InputKind.Touch,
			InputEventMouse m when m.Device == InputEvent.DeviceIdEmulation => null, // Ratón emulado desde un toque.
			InputEventMouseButton or InputEventKey => InputKind.KeyboardMouse,
			InputEventMouseMotion mm when mm.Relative.LengthSquared() > 4.0f => InputKind.KeyboardMouse,
			InputEventJoypadButton => InputKind.Gamepad,
			InputEventJoypadMotion j when Mathf.Abs(j.AxisValue) > 0.4f => InputKind.Gamepad,
			_ => null,
		};
		if (kind is InputKind k && k != Last)
		{
			Last = k;
			Changed?.Invoke(k);
		}
	}

	/// <summary>Cómo se llama el botón de interactuar en el dispositivo actual.</summary>
	public static string InteractLabel => Last switch
	{
		InputKind.Gamepad => "[Y]",
		InputKind.Touch => "[Usar]",
		_ => "[E]",
	};

	public static string PulseLabel => Last switch
	{
		InputKind.Gamepad => "[LB]",
		InputKind.Touch => "[Pulso]",
		_ => "[clic der.]",
	};

	/// <summary>Para las pruebas.</summary>
	public static void Force(InputKind kind)
	{
		Last = kind;
		Changed?.Invoke(kind);
	}
}
