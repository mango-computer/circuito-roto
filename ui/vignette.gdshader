// Viñeta roja de integridad baja: bordes que laten, centro limpio.
shader_type canvas_item;

void fragment() {
	vec2 d = UV - vec2(0.5);
	float edge = smoothstep(0.35, 0.75, length(d * vec2(1.2, 1.0)));
	float beat = 0.55 + 0.45 * sin(TIME * 6.0);
	COLOR = vec4(0.8, 0.05, 0.05, edge * beat * 0.55);
}
