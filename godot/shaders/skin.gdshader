shader_type spatial;
// Skin: a painted tone, the cropped scalp and beard in the hair's colour, and light that scatters under the surface.
render_mode diffuse_burley, specular_schlick_ggx;
uniform sampler2D tone : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D masks : hint_default_black, filter_linear_mipmap_anisotropic;
uniform vec3 hair : source_color = vec3(.05, .03, .02);
uniform float crop = .8;
uniform float beard = 0.;

void fragment() {
	vec3 skin = texture(tone, UV).rgb;
	vec3 m = texture(masks, UV).rgb;
	float cover = clamp(m.r * crop + m.g * beard, 0., .96);
	// Cloth, hair and the jaw shade what lies under them. Lips are smoother than cheeks.
	ALBEDO = mix(skin, hair * (.6 + .5 * dot(skin, vec3(.33))), cover);
	float shine = dot(skin, vec3(.3, .5, .2));
	ROUGHNESS = mix(mix(.50, .43, 1. - shine), .78, cover) - m.b * .12;
	SPECULAR = .42;
	SSS_STRENGTH = .16 * (1. - cover);
	RIM = .10;
	RIM_TINT = .7;
}
