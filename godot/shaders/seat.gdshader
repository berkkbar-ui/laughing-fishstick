shader_type spatial;
// Tip-up seats. Custom data: random, sky, visitors, random.
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;
uniform vec3 plastic : source_color = vec3(.035, .10, .27);
varying flat vec4 place;

void vertex() { place = INSTANCE_CUSTOM; }

void fragment() {
	ALBEDO = plastic * (.86 + .28 * place.w);
	ROUGHNESS = .48;
	SPECULAR = .4;
	AO = mix(.2, 1., place.y);
	AO_LIGHT_AFFECT = 0.;
}
