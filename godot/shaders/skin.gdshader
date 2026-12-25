shader_type spatial;
// Skin: a painted tone, the cropped scalp and beard in the hair's colour, and light that scatters under the surface.
render_mode diffuse_burley, specular_schlick_ggx, sss_mode_skin;
uniform sampler2D tone : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D relief : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D masks : hint_default_black, filter_linear_mipmap_anisotropic;
// Hairs in their true size on 24 mm of skin: whiskers (red), the finer hairs of a hairline (green), pores (blue). See hairs in textures.py.
uniform sampler2D detail : hint_default_black, filter_linear_mipmap_anisotropic;
uniform vec3 hair : source_color = vec3(.05, .03, .02);
uniform float crop = .8;
uniform float beard = 0.;
// Only around the mouth and on the chin.
uniform bool goatee = false;
// Freckles over the nose and the cheeks, 0 to 1, and three moles: where on the sheet and how wide.
uniform float freckles = 0.;
uniform vec3 moles[3];
// Long sleeves and trousers instead of bare limbs, for the people beside the pitch.
uniform bool suited = false;
uniform vec3 suit : source_color = vec3(.1);
// Sweat, 0 to 1.
instance uniform float dirt : instance_index(0) = 0.;

float noise(vec2 p) {
	return fract(sin(dot(floor(p), vec2(12.9898, 78.233))) * 43758.5453);
}

// The share of the skin that hairs cover: single ones from close by, their mean from afar.
float grown(float hairs, float share, float near) { return mix(share, smoothstep(1.06 - share, 1.20 - share, hairs + .10 * share) * smoothstep(.02, .14, share), near); }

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
	// A sheet of a metre holds the whole man. From further away, where single hairs are too thin to see, tufts of them stand for them.
	float dot_ = length(fwidth(UV)), near = clamp(1.6 - dot_ * 3200., 0., 1.), middling = clamp(1.6 - dot_ * 900., 0., 1.);
	vec3 fine = texture(detail, UV * 41.7).rgb, tuft = texture(detail, UV * vec2(12.6, 14.) + .37).rgb;
	// A shaved head has stubble and a shadow instead of hair.
	float long_ = step(.7, crop);
	// The scalp begins with short, single hairs and closes over a centimetre and a half behind the hairline.
	// COLOR.r is how full it stands: a barber fades the sides.
	float scalp = smoothstep(.06, mix(1.05, .62, long_), m.r) * mix(.75 + .5 * tuft.b, 1., long_) * crop * COLOR.r, cropped = mix(grown(tuft.g, scalp, middling * .6 * long_), grown(mix(fine.r, fine.g, long_), scalp, 1.), near);
	// A beard is fine, short hairs over their own soft shadow. The mouth lies at .516 on the sheet.
	// The thinner it is, the wider it runs out.
	float grows = mix(textureLod(masks, UV, 4.6).g, m.g, smoothstep(.25, .55, beard));
	float stubble = grows * beard * (goatee ? smoothstep(.040, .026, abs(UV.y - .516)) : 1.), whiskers = mix(grown(tuft.r, stubble, middling * .7), grown(fine.r, stubble, 1.), near);
	// Thin stubble is only a shadow. Its few hairs would look like specks.
	whiskers = mix(stubble, whiskers, smoothstep(.25, .50, beard));
	float cover = min(cropped + whiskers * .85, 1.);
	// Lips are smoother than cheeks, and a little of the blood shows through them.
	skin *= mix(vec3(1.), vec3(1.0, .90, .90), m.b * .7);
	vec2 face = vec2(UV.x, abs(UV.y - .516));
	// The rim of the lower lid lies in the shade of the lashes. In the sun it would shine between them like white specks.
	skin *= 1. - .30 * smoothstep(.0055, .0030, abs(face.x - .8385)) * smoothstep(.020, .013, abs(face.y - .034));
	if (freckles > 0.) {
		vec2 cell = UV * 460., spot = floor(cell);
		float size = noise(spot + 7.) * .40, there = smoothstep(.10, .03, distance(face * vec2(1.4, 1.), vec2(1.218, .035))) * step(noise(spot + 31.), .55);
		skin *= mix(vec3(1.), vec3(.74, .56, .44), freckles * there * smoothstep(size, size * .4, length(fract(cell) - .5 - (vec2(noise(spot), noise(spot + 3.)) - .5) * .4)));
	}
	for (int i = 0; i < 3; i++) skin *= mix(vec3(1.), vec3(.42, .30, .24), clamp(2. - 2. * distance(UV, moles[i].xy) / max(moles[i].z, 1e-6), 0., 1.));
	// Pores, which the sheet with its two dots to the millimetre is too coarse for.
	skin *= 1. - .24 * fine.b * near * (1. - m.b);
	// Between the hairs it is dark, so that the scalp does not shine through black hair.
	float hair_light = dot(hair, vec3(.3, .5, .2)), fair = smoothstep(.09, .20, hair_light);
	vec3 stem = hair * (.70 + .5 * dot(skin, vec3(.33))) * mix(1., .75 + .5 * tuft.b, middling);
	// Skin shines through fair hair as short as this.
	stem = mix(stem, skin * .60, .35 * fair);
	ALBEDO = mix(skin * (1. - mix(.90, .70 - .45 * fair, long_) * scalp) * mix(vec3(1.), mix(vec3(.13, .125, .13), hair * 1.6 + .30, smoothstep(.012, .035, hair_light)), .85 * stubble), stem, cover);
	float shine = dot(skin, vec3(.3, .5, .2));
	// Skin is matt but for a film of sweat, which lies in patches.
	float film = dirt * smoothstep(.35, .75, noise(UV * 700.) * .3 + texture(tone, UV * 3.).g);
	// The forehead and the nose shine a little more than the cheeks.
	float oily = smoothstep(.055, .020, face.y) * smoothstep(.79, .80, UV.x) * smoothstep(.90, .87, UV.x);
	ROUGHNESS = mix(mix(.58, .50, 1. - shine) - .05 * oily - .14 * film + .16 * fine.b * near + .10 * (tuft.b - .3) * middling, .80, cover) - m.b * .06;
	SPECULAR = .36 * (1. - .85 * cover);
	NORMAL_MAP = texture(relief, UV).rgb;
	NORMAL_MAP_DEPTH = .38;
	SSS_STRENGTH = .26 * (1. - cover);
	if (clothed(UV)) {
		ALBEDO = suit;
		ROUGHNESS = .85;
		SPECULAR = .2;
		SSS_STRENGTH = 0.;
	}
}
