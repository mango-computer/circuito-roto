// Parte común de los materiales de vóxeles: el color sale del color de vértice (paleta de MagicaVoxel).
// "flash" y "glow" son uniforms por instancia: cada robot destella o apaga sus luces por separado
// aunque todos compartan el mismo material.
uniform float metallic_amount = 0.0;
uniform float roughness_amount = 0.8;
uniform float emission_energy = 0.0;
instance uniform float flash = 0.0;
instance uniform vec4 flash_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
instance uniform float glow = 1.0;

void fragment() {
	vec3 base = COLOR.rgb;
	ALBEDO = mix(base, flash_color.rgb, flash);
	METALLIC = metallic_amount;
	ROUGHNESS = roughness_amount;
	EMISSION = base * emission_energy * glow + flash_color.rgb * flash * 1.5;
}
