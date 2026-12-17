// Silueta del jugador cuando un edificio lo tapa. Se usa como material_overlay del robot:
// se dibuja sin prueba de profundidad, pero solo donde el robot NO dejó su marca de plantilla
// (voxel_stencil.gdshader), es decir, donde algo se interpone.
shader_type spatial;
render_mode unshaded, depth_draw_never, depth_test_disabled, cull_back, shadows_disabled;
stencil_mode read, compare_not_equal, 2;

uniform vec4 color : source_color = vec4(0.35, 0.9, 1.0, 0.5);

void fragment() {
	ALBEDO = color.rgb;
	ALPHA = color.a;
}
