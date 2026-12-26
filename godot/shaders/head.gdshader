shader_type spatial;
// The skin of a head: pigment and blood under it, cropped hair and beard in the hair's colour, and light that scatters inside.
render_mode diffuse_burley, specular_schlick_ggx, sss_mode_skin;
#include "pigment.gdshaderinc"
// All sheets are made by tools/blender/skins.py. How a scanned man's skin differs from its mean by place, as roots of a half, and where his brows grow (alpha).
uniform sampler2D maps : hint_default_white, filter_linear_mipmap_anisotropic;
// The scalp (red), the beard (green), the lips (blue) and how open a place lies to the sky (alpha).
uniform sampler2D masks : hint_default_black, filter_linear_mipmap_anisotropic;
uniform sampler2D relief : hint_normal, filter_linear_mipmap_anisotropic;
// Hairs in their true size on 24 mm of skin: whiskers (red), the finer hairs of a hairline (green), pores (blue). See hairs in textures.py.
uniform sampler2D detail : hint_default_black, filter_linear_mipmap_anisotropic;
uniform float melanin = .03;
uniform float blood = .02;
uniform vec3 hair : source_color = vec3(.05, .03, .02);
uniform float crop = .8;
uniform float beard = 0.;
// How full the brows are, 0 to 1.
uniform float brow = .5;
// Only around the mouth and on the chin.
uniform bool goatee = false;
// Freckles over the nose and the cheeks, 0 to 1, and three moles: where on the sheet and how wide.
uniform float freckles = 0.;
uniform vec3 moles[3];
// Sweat, 0 to 1.
instance uniform float dirt : instance_index(0) = 0.;
// The size of the sheet in millimetres of skin.
const vec2 SHEET = vec2(330., 440.);

float noise(vec2 p) { return fract(sin(dot(floor(p), vec2(12.9898, 78.233))) * 43758.5453); }

// The share of the skin that hairs cover: single ones from close by, their mean from afar.
float grown(float hairs, float share, float near) { return mix(share, smoothstep(1.06 - share, 1.20 - share, hairs + .10 * share) * smoothstep(.02, .14, share), near); }

void fragment() {
	vec4 sheet = texture(maps, UV);
	vec3 map = sheet.rgb;
	vec4 m = texture(masks, UV);
	vec2 at = UV * SHEET;
	// Millimetres of skin in one dot of the picture. From further away, where single hairs are too thin to see, tufts of them stand for them.
	float dot_ = length(fwidth(at)), near = clamp(1.6 - dot_ * 3.2, 0., 1.), middling = clamp(1.6 - dot_ * .9, 0., 1.);
	vec3 fine = texture(detail, at / 24.).rgb, tuft = texture(detail, at / 78. + .37).rgb;
	float dark = 1.;
	if (freckles > 0.) {
		// Little islands of pigment, one to four millimetres wide.
		vec2 cell = at / 2.6, spot = floor(cell), face = vec2(abs(UV.x - .5), UV.y);
		float size = noise(spot + 7.) * .42, there = smoothstep(.19, .06, length((face - vec2(.09, .315)) * vec2(1., 1.6))) * step(noise(spot + 31.), .55);
		dark *= 1. + 1.1 * freckles * there * smoothstep(size, size * .3, length(fract(cell) - .5 - (vec2(noise(spot), noise(spot + 3.)) - .5) * .4));
	}
	for (int i = 0; i < 3; i++) dark *= 1. + 2.4 * clamp(2. - 2. * distance(at, moles[i].xy * SHEET) / max(moles[i].z, 1e-3), 0., 1.);
	// Blood shows less through dark skin.
	vec3 skin = pigment(sqrt(melanin) * dark, sqrt(blood)) * pow(map * map * 2., vec3(mix(1., .72, smoothstep(.04, .16, melanin))));
	// Pores, which the sheet with its six dots to the millimetre is too coarse for.
	skin *= 1. - .20 * fine.b * near * (1. - m.b);

	// A shaved head has stubble and a shadow instead of hair.
	float long_ = step(.7, crop);
	// COLOR.r is how full it stands: a barber fades the sides.
	float scalp = smoothstep(.0, mix(1., .75, long_), m.r) * crop * COLOR.r, cropped = mix(grown(tuft.g, scalp, middling * .6 * long_), grown(mix(fine.r, fine.g, long_), scalp, 1.), near);
	// A beard is fine, short hairs over their own soft shadow. The thinner it is, the wider it runs out.
	float grows = mix(textureLod(masks, UV, 4.6).g, m.g, smoothstep(.25, .55, beard));
	float stubble = grows * beard * (goatee ? smoothstep(.125, .095, abs(UV.x - .5)) : 1.), whiskers = mix(grown(tuft.r, stubble, middling * .7), grown(fine.r, stubble, 1.), near);
	// Thin stubble is only a shadow. Its few hairs would look like specks.
	whiskers = mix(stubble, whiskers, smoothstep(.25, .50, beard));
	float cover = min(cropped + whiskers * .85, 1.);
	// Between the hairs it is dark, so that the scalp does not shine through black hair.
	float hair_light = dot(hair, vec3(.3, .5, .2)), fair = smoothstep(.09, .20, hair_light);
	vec3 stem = hair * (.70 + .5 * dot(skin, vec3(.33))) * mix(1., .75 + .5 * tuft.b, middling);
	// Skin shines through fair hair as short as this.
	stem = mix(stem, skin * .60, .35 * fair);
	// Deep in longer hair the roots lie in its shade.
	stem *= mix(1., .45, long_ * smoothstep(.45, .95, m.r) * COLOR.r);
	ALBEDO = mix(skin * (1. - mix(.90, .70 - .45 * fair, long_) * scalp) * mix(vec3(1.), mix(vec3(.13, .125, .13), hair * 1.6 + .30, smoothstep(.012, .035, hair_light)), .85 * stubble), stem, cover);
	float brows = smoothstep(mix(.42, .10, brow), mix(1.15, .70, brow), sheet.a);
	ALBEDO = mix(ALBEDO, hair * mix(.55, .80, fair) + skin * .07, brows * .90);
	cover = max(cover, brows);
	// The forehead, the nose and the lips shine a little more than the cheeks, and sweat lies in patches.
	float oily = smoothstep(.17, .04, abs(UV.x - .5)) * smoothstep(.05, .10, UV.y) * smoothstep(.36, .30, UV.y), film = dirt * smoothstep(.35, .75, tuft.b * .5 + noise(at * 2.) * .3 + .2);
	ROUGHNESS = mix(.56 - .07 * oily - .14 * film + .14 * fine.b * near, .80, cover) - m.b * .10;
	SPECULAR = (.44 + .10 * oily) * (1. - .85 * cover) * (1. - .35 * fine.b * near);
	NORMAL_MAP = texture(relief, UV).rgb;
	NORMAL_MAP_DEPTH = 1.45;
	AO = m.a;
	AO_LIGHT_AFFECT = .38;
	SSS_STRENGTH = .26 * (1. - cover);
}
