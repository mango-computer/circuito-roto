// Campo de energía de las barreras: líneas que suben, brillo en los bordes y parpadeo suave.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 tint : source_color = vec4(1.0, 0.3, 0.2, 1.0);
uniform float strength = 1.0;

void fragment() {
	float lines = 0.5 + 0.5 * sin((UV.y * 40.0 - TIME * 6.0));
	float hex = abs(sin(UV.x * 60.0) * sin(UV.y * 30.0 + TIME));
	float edge = smoothstep(0.85, 1.0, abs(UV.x - 0.5) * 2.0) + smoothstep(0.8, 1.0, UV.y) + smoothstep(0.15, 0.0, UV.y);
	float a = (0.12 + lines * 0.12 + hex * 0.08 + edge * 0.6) * strength;
	ALBEDO = tint.rgb * a * 2.0;
}
