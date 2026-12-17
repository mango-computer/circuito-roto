// Material de los robots de vóxeles: el color sale del color de vértice (paleta de MagicaVoxel).
// "flash" es un uniform por instancia: cada robot puede destellar al recibir un golpe
// aunque todos compartan el mismo material.
shader_type spatial;
render_mode cull_back;

uniform float metallic_amount = 0.0;
uniform float roughness_amount = 0.8;
uniform float emission_energy = 0.0;
instance uniform float flash = 0.0;
instance uniform vec4 flash_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
instance uniform float glow = 1.0; // multiplica la emisión (0 = luces apagadas, robot muerto o en reposo)

void fragment() {
	vec3 base = COLOR.rgb;
	ALBEDO = mix(base, flash_color.rgb, flash);
	METALLIC = metallic_amount;
	ROUGHNESS = roughness_amount;
	EMISSION = base * emission_energy * glow + flash_color.rgb * flash * 1.5;
}
