// Marcador de impacto: borde de anillo parpadeante y un relleno que crece hasta el borde.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 tint : source_color = vec4(1.0, 0.25, 0.15, 1.0);
uniform float progress = 0.0;

void fragment() {
	float r = length(UV - vec2(0.5)) * 2.0;
	if (r > 1.0) {
		discard;
	}
	float ring = smoothstep(0.86, 0.92, r) * (1.0 - smoothstep(0.97, 1.0, r));
	float fill = step(r, progress) * 0.35;
	float blink = 0.6 + 0.4 * sin(TIME * 25.0);
	ALBEDO = tint.rgb * 1.5;
	ALPHA = max(ring * blink, fill) * tint.a;
}
