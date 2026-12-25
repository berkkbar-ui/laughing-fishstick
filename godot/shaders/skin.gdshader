shader_type spatial;
// Skin: a painted tone, the cropped scalp and beard in the hair's colour, and light that scatters under the surface.
render_mode diffuse_burley, specular_schlick_ggx;
uniform sampler2D tone : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D relief : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D masks : hint_default_black, filter_linear_mipmap_anisotropic;
uniform vec3 hair : source_color = vec3(.05, .03, .02);
uniform float crop = .8;
uniform float beard = 0.;
// Only around the mouth and on the chin.
uniform bool goatee = false;
// Long sleeves and trousers instead of bare limbs, for the people beside the pitch.
uniform bool suited = false;
uniform vec3 suit : source_color = vec3(.1);
// Sweat, 0 to 1.
instance uniform float dirt : instance_index(0) = 0.;

float noise(vec2 p) {
	return fract(sin(dot(floor(p), vec2(12.9898, 78.233))) * 43758.5453);
}

// Where the sheet shows neither the head nor hands and feet.
bool clothed(vec2 uv) { return suited && (uv.x < .635 && uv.y < .865 || uv.y < .20); }

void vertex() {
	if (clothed(UV)) VERTEX += NORMAL * .016;
}

void fragment() {
	vec3 skin = texture(tone, UV).rgb;
	// The painted fair tones are those of a studio. Outdoors, blood and sun make them warmer and deeper.
	float light = dot(skin, vec3(.3, .5, .2));
	skin *= mix(vec3(1.), vec3(.84, .70, .62), smoothstep(.18, .55, light));
	vec3 m = texture(masks, UV).rgb;
	// Hair begins with single ones on the bare skin and closes over a centimetre behind the hairline.
	float grown = smoothstep(.10, .80, m.r), single = noise(UV * vec2(2600., 3400.));
	m.r = mix(grown, step(single, grown), .35 * clamp(1. - length(fwidth(UV)) * 2400., 0., 1.));
	// The mouth lies at .516 on the sheet. From close by the beard is single hairs.
	float whiskers = m.g * beard * (goatee ? smoothstep(.040, .026, abs(UV.y - .516)) : 1.);
	whiskers = mix(whiskers, .85 * step(noise(UV * vec2(3100., 2700.)), whiskers * 1.15), .6 * clamp(1. - length(fwidth(UV)) * 2400., 0., 1.));
	float cover = min(m.r * crop + whiskers, 1.);
	// Lips are smoother than cheeks, and the blood shows through them.
	skin *= mix(vec3(1.), vec3(1.02, .80, .80), m.b * .7);
	// Between the hairs it is dark, so that the scalp does not shine through black hair.
	ALBEDO = mix(skin * (1. - .6 * m.r * crop), hair * (.50 + .2 * dot(skin, vec3(.33))), cover);
	float shine = dot(skin, vec3(.3, .5, .2));
	// Skin is matt but for a film of sweat, which lies in patches.
	float film = dirt * smoothstep(.35, .75, noise(UV * 700.) * .3 + texture(tone, UV * 3.).g);
	ROUGHNESS = mix(mix(.58, .50, 1. - shine) - .14 * film, .80, cover) - m.b * .10;
	SPECULAR = .36 * (1. - .85 * cover);
	NORMAL_MAP = texture(relief, UV).rgb;
	NORMAL_MAP_DEPTH = .38;
	SSS_STRENGTH = .16 * (1. - cover);
	if (clothed(UV)) {
		ALBEDO = suit;
		ROUGHNESS = .85;
		SPECULAR = .2;
		SSS_STRENGTH = 0.;
	}
}
