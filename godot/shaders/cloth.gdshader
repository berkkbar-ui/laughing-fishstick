shader_type spatial;
// Match kit. UV carries the folds' normal and occlusion; UV2 is the kit sheet in metres (see tools/blender/textures.py).
render_mode diffuse_burley, specular_schlick_ggx, cull_disabled;
uniform sampler2D folds : hint_default_white, filter_linear_mipmap_anisotropic;
uniform sampler2D sheet : hint_default_black, filter_linear_mipmap_anisotropic;
uniform sampler2D letters : source_color, hint_default_transparent, filter_linear_mipmap_anisotropic, repeat_disable;
uniform vec3 primary : source_color = vec3(.1, .3, .7);
uniform vec3 secondary : source_color = vec3(.2, .4, .8);
uniform vec3 trim : source_color = vec3(1.);
uniform vec3 print : source_color = vec3(1.);
uniform vec2 cell;
uniform float seed = 0.;
// 0 shirt, 1 shorts, 2 socks.
uniform int part = 0;

void vertex() {
	// Loose cloth trembles around the hem and sleeves.
	float loose = part == 0 ? smoothstep(.45, .2, abs(UV2.y - .5)) * .4 + .6 : part == 1 ? 1. : 0.;
	VERTEX += NORMAL * sin(TIME * 9. + seed * 40. + VERTEX.y * 17. + VERTEX.x * 11.) * .0022 * loose;
}

// A box of the letter atlas, placed on the sheet: centre and size in metres.
float decal(vec2 at, vec2 centre, vec2 size, vec2 from, vec2 to) {
	vec2 q = (at - centre) / size + .5;
	if (any(lessThan(q, vec2(0.))) || any(greaterThan(q, vec2(1.)))) return 0.;
	return texture(letters, cell + mix(from, to, vec2(q.x, 1. - q.y)) * vec2(1. / 6., .25)).r;
}

void fragment() {
	vec3 f = texture(folds, UV).rgb;
	vec3 c = primary;
	float shade = 1., ink = 0.;
	bool back = UV2.x > .5;
	// Metres to the reader's right of the spine, and height.
	float x = (UV2.x - (back ? .75 : .25)) * 1.1;
	if (part == 0) {
		vec3 m = texture(sheet, UV2).rgb;
		c = mix(mix(c, secondary, m.r), trim, m.g);
		ink = m.b;
		float z = (1. - UV2.y - .36) * 1.1 + .8;
		if (back && UV2.y < .68) {
			ink = max(ink, decal(vec2(x, z), vec2(0., 1.405), vec2(.30, .062), vec2(0., 0.), vec2(1., .22)));
			ink = max(ink, decal(vec2(x, z), vec2(0., 1.215), vec2(.27, .27), vec2(.06, .24), vec2(.94, 1.)));
		}
		shade = mix(1., f.b, .75);
	} else if (part == 1) {
		float z = (1. - UV2.y) * 1.1 + .55;
		// A panel down each outer seam and a turned hem.
		c = mix(c, trim, smoothstep(.176, .179, abs(x)));
		if (!back) ink = decal(vec2(x, z), vec2(.085, .70), vec2(.10, .10), vec2(.06, .24), vec2(.94, 1.));
		shade = mix(1., f.b, .6);
	} else {
		float h = 1. - UV2.y;
		c = mix(c, trim, step(.86, h) * (1. - step(.985, h)));
		c = mix(c, primary, step(.90, h) * (1. - step(.94, h)));
		// Ribbed knit.
		shade = 1. - .12 * smoothstep(.2, .9, abs(fract(UV2.x * 60.) - .5) * 2.) * (1. - clamp(fwidth(UV2.x * 60.), 0., 1.));
	}
	c = mix(c, print, ink);
	// Breathable knit, visible only from close up.
	vec2 k = UV2 * 620.;
	float fine = part == 2 ? 0. : 1. - clamp(length(fwidth(k)) * .6, 0., 1.);
	shade *= 1. - .14 * fine * smoothstep(.55, .75, sin(k.x * 3.1416) * sin(k.y * 3.1416));
	ALBEDO = c * shade;
	ROUGHNESS = mix(.80, .52, ink);
	SPECULAR = .28;
	if (part != 2) {
		NORMAL_MAP = vec3(f.rg, 1.);
		NORMAL_MAP_DEPTH = 1.25;
	}
	// The folds belong to the suit that shirt and shorts are cut from. Socks have none.
	AO = part == 2 ? 1. : f.b;
	AO_LIGHT_AFFECT = .35;
	if (!FRONT_FACING) ALBEDO *= .35;
	// Polyester lets a little light through and brightens at grazing angles.
	BACKLIGHT = c * .10;
	RIM = .12;
	RIM_TINT = .8;
}
