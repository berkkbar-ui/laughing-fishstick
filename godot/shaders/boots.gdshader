shader_type spatial;
uniform sampler2D marks : hint_default_black, filter_linear_mipmap_anisotropic;
uniform vec3 upper : source_color = vec3(.1);
uniform vec3 accent : source_color = vec3(1.);
uniform vec3 sole : source_color = vec3(.05);

void fragment() {
	vec3 m = texture(marks, UV).rgb;
	vec3 c = mix(mix(upper, accent, m.r), accent, m.b);
	// Knitted upper: a fine relief that fades with distance.
	vec2 k = UV * 420.;
	float fine = 1. - clamp(length(fwidth(k)) * .5, 0., 1.);
	ALBEDO = mix(c, sole, m.g) * (1. - .16 * fine * step(.5, fract(k.x)) * step(.5, fract(k.y)));
	ROUGHNESS = mix(.42, .55, m.g);
	SPECULAR = .5;
	CLEARCOAT = .35 * (1. - m.g);
	CLEARCOAT_ROUGHNESS = .3;
}
