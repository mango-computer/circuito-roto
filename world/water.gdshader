// Agua del puerto: ondas que se mueven y reflejos del cielo del atardecer.
shader_type spatial;
render_mode cull_disabled;

uniform vec4 deep : source_color = vec4(0.05, 0.12, 0.18, 1.0);
uniform vec4 shallow : source_color = vec4(0.12, 0.3, 0.38, 1.0);

void vertex() {
	VERTEX.y += sin(VERTEX.x * 0.3 + TIME * 1.2) * 0.08 + cos(VERTEX.z * 0.25 + TIME) * 0.08;
}

void fragment() {
	vec2 p = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xz;
	float w = sin(p.x * 0.8 + TIME * 1.5) * sin(p.y * 0.6 - TIME * 1.1);
	ALBEDO = mix(deep.rgb, shallow.rgb, 0.5 + 0.5 * w);
	ROUGHNESS = 0.08;
	METALLIC = 0.2;
	SPECULAR = 0.8;
	NORMAL_MAP = normalize(vec3(0.5 + 0.08 * w, 0.5 - 0.08 * w, 1.0));
}
