shader_type spatial;
// Skin: a painted tone, the cropped scalp and beard in the hair's colour, and light that scatters under the surface.
render_mode diffuse_burley, specular_schlick_ggx;
uniform sampler2D tone : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D relief : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D masks : hint_default_black, filter_linear_mipmap_anisotropic;
uniform vec3 hair : source_color = vec3(.05, .03, .02);
uniform float crop = .8;
uniform float beard = 0.;
// Sweat, 0 to 1.
instance uniform float dirt : instance_index(0) = 0.;

float noise(vec2 p) {
	return fract(sin(dot(floor(p), vec2(12.9898, 78.233))) * 43758.5453);
}

void fragment() {
	vec3 skin = texture(tone, UV).rgb;
	// The painted fair tones are those of a studio. Outdoors, blood and sun make them warmer and deeper.
	float light = dot(skin, vec3(.3, .5, .2));
	skin *= mix(vec3(1.), vec3(.84, .70, .62), smoothstep(.18, .55, light));
	vec3 m = texture(masks, UV).rgb;
	// The hairline is ragged: single hairs reach past it and gaps open behind it.
	float edge = m.r * (1. - m.r) * 4.;
	m.r = clamp(m.r * m.r + edge * (noise(UV * vec2(900., 260.)) - .6) * .7, 0., 1.);
	float cover = clamp(m.r * crop + m.g * beard, 0., .96);
	// Cloth, hair and the jaw shade what lies under them. Lips are smoother than cheeks.
	ALBEDO = mix(skin, hair * (.6 + .5 * dot(skin, vec3(.33))), cover);
	float shine = dot(skin, vec3(.3, .5, .2));
	// Skin is matt but for a film of sweat, which lies in patches.
	float film = dirt * smoothstep(.35, .75, noise(UV * 700.) * .3 + texture(tone, UV * 3.).g);
	ROUGHNESS = mix(mix(.58, .50, 1. - shine) - .14 * film, .80, cover) - m.b * .10;
	SPECULAR = .36;
	NORMAL_MAP = texture(relief, UV).rgb;
	NORMAL_MAP_DEPTH = .38;
	SSS_STRENGTH = .16 * (1. - cover);
	RIM = .08;
	RIM_TINT = .7;
}
