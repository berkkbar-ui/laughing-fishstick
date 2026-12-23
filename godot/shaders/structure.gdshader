shader_type spatial;
// Concrete, steel and cladding. UV is in metres; COLOR.r is the share of sky each corner sees, baked by venue.py.
render_mode diffuse_burley, specular_schlick_ggx;
uniform sampler2D detail : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 tint : source_color = vec3(.6);
uniform float roughness = .8;
uniform float metallic = 0.;
uniform float grime = .4;

void fragment() {
	vec3 broad = texture(detail, UV * .043).rgb, near = texture(detail, UV * .61).rgb;
	float wear = (broad.r - .5) * .9 + (texture(detail, UV * vec2(.21, .06)).g - .5) * .8 + (near.b - .5) * .5;
	ALBEDO = tint * (1. + wear * grime);
	ROUGHNESS = clamp(roughness - wear * .12, .05, 1.);
	METALLIC = metallic;
	SPECULAR = .4;
	AO = mix(.24, 1., COLOR.r);
	AO_LIGHT_AFFECT = 0.;
}
