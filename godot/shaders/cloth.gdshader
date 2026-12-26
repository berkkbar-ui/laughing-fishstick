shader_type spatial;
// Match kit. UV carries the folds' normal and occlusion; UV2 is the kit sheet laid out by tools/blender/kit.py.
render_mode diffuse_burley, specular_schlick_ggx, cull_disabled;
uniform sampler2D folds : hint_default_white, filter_linear_mipmap_anisotropic;
uniform sampler2D sheet : hint_default_black, filter_linear_mipmap_anisotropic;
uniform sampler2D letters : source_color, hint_default_transparent, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D grain : hint_default_white, filter_linear_mipmap, repeat_enable;
uniform vec3 primary : source_color = vec3(.1, .3, .7);
uniform vec3 secondary : source_color = vec3(.2, .4, .8);
uniform vec3 trim : source_color = vec3(1.);
uniform vec3 print : source_color = vec3(1.);
uniform vec3 outline : source_color = vec3(0.);
// Cells of the page of letters: the player's, and the club's badge.
uniform vec2 cell;
uniform vec2 badge;
uniform bool lettered = true;
uniform bool captain = false;
uniform float seed = 0.;
// 0 shirt, 1 shorts, 2 socks.
uniform int part = 0;
// A tracksuit instead of a kit, for the people beside the pitch: a jacket with a zip, and trousers that fall over the shoes.
uniform bool suited = false;
// How far loose cloth trails behind the body, in metres, and the dirt of the match from 0 to 1.
instance uniform vec3 sway : instance_index(1) = vec3(0.);
instance uniform float dirt : instance_index(0) = 0.;

// The same numbers as in kit.py.
const float SPAN = 1.25, FLOOR = .86, BASE = .36, COLLAR = .965, SHOULDER = .345, SHORTS = .50, HEM = .655;

void vertex() {
	float v = 1. - UV2.y, loose = 0.;
	if (part == 0) loose = v < SHOULDER + .001 ? .45 * smoothstep(.12, .28, (SHOULDER - v) * SPAN) : smoothstep(1.32, .90, (v - BASE) * SPAN + FLOOR) * step(v, COLLAR);
	else if (part == 1) loose = .7 * smoothstep(.95, .66, v * SPAN + SHORTS);
	// Cloth is pressed to the body on the side the air comes from and stands off on the other.
	float speed = length(sway), away = speed > .0001 ? clamp(dot(NORMAL, sway / speed) + .25, 0., 1.) : 0.;
	VERTEX += sway * loose * away;
	float wave = sin(TIME * 13. + seed * 40. + VERTEX.y * 24. + VERTEX.x * 9.) + .6 * sin(TIME * 21. + seed * 17. - VERTEX.y * 41. + VERTEX.z * 23.);
	VERTEX += NORMAL * wave * loose * (.0008 + speed * .10);
	if (suited) VERTEX += NORMAL * (part == 2 ? mix(.032, .019, smoothstep(0., .7, v)) : part == 0 ? .009 * step(v, COLLAR) : -.004 * smoothstep(.80, HEM, v * SPAN + SHORTS));
}

// A box of the page of letters, placed on the sheet: centre and size in metres.
vec4 decal(vec2 at, vec2 where, vec2 centre, vec2 size, vec2 from, vec2 to) {
	vec2 q = (at - centre) / size + .5;
	if (any(lessThan(q, vec2(0.))) || any(greaterThan(q, vec2(1.)))) return vec4(0.);
	return texture(letters, where + mix(from, to, vec2(q.x, 1. - q.y)) * vec2(1. / 6., .25));
}

// How far a shirt and a pair of shorts reach from the spine at a height, in metres, as footballer.py cuts them.
float side(float z) { return part == 0 ? .168 + .046 * smoothstep(1.15, .84, z) : .195 + .15 * (.96 - z); }

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * .1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3. - 2. * f);
	return mix(mix(hash(i), hash(i + vec2(1., 0.)), f.x), mix(hash(i + vec2(0., 1.)), hash(i + vec2(1.)), f.x), f.y);
}

// A sock is about this wide around and this high, in metres.
const vec2 SOCK = vec2(.33, .40);

// How far the knit of a sock stands off, in metres. at: around the leg from the back, and up from the ankle.
float knit(vec2 at, float close) {
	// It slips down and gathers in rings above the boot, and a little under the turned band.
	float rings = noise(vec2(at.x * 7. + seed, at.y * 27. + sin(at.x * 6.283 + seed * 5.) * 1.1)) * .65 + noise(vec2(at.x * 11. - seed, at.y * 58. + sin(at.x * 12.57) * .8)) * .35;
	float slack = smoothstep(.42, .16, at.y) + .35 * smoothstep(.70, .80, at.y) * step(at.y, .86) + .10;
	// The guard's edge shows through at the front of the shin.
	vec2 plate = abs(vec2((at.x - .5) * SOCK.x, (at.y - .53) * SOCK.y)) - vec2(.040, .068);
	float guard = smoothstep(.010, -.004, length(max(plate, vec2(0.))) + min(max(plate.x, plate.y), 0.) - .014);
	// Fine ribs, wider ones on the band.
	float band = step(.862, at.y), rib = abs(fract(at.x * SOCK.x / mix(.0034, .0062, band)) - .5) * 2.;
	return rings * slack * .0042 * (1. - .75 * guard) + guard * .0022 + band * .0020 + smoothstep(.15, .85, rib) * mix(.0005, .0010, band) * close;
}

float value(vec3 c) { return dot(c, vec3(.3, .6, .1)); }

// Plain print takes the shirt's colour where it would vanish on the pattern.
vec3 legible(vec3 ink, vec3 under) { return mix(primary, ink, smoothstep(.10, .22, abs(value(sqrt(ink)) - value(sqrt(under))))); }

vec3 letter(vec3 c, vec4 l, vec3 fill) { return mix(c, mix(outline, fill, l.r), l.a); }

void fragment() {
	vec3 f = texture(folds, UV).rgb;
	vec3 c = primary;
	float ink = 0., gather = 0.;
	bool back = UV2.x > .5;
	float v = 1. - UV2.y;
	// Metres to the reader's right of the spine, and height.
	float x = (UV2.x - (back ? .75 : .25)) * SPAN, z = (v - BASE) * SPAN + FLOOR;
	if (part == 0) {
		vec3 m = texture(sheet, UV2).rgb;
		c = mix(mix(c, secondary, m.r), trim, m.g);
		c = mix(c, legible(print, c), m.b);
		ink = m.b;
		if (suited) {
			c = mix(primary, secondary, step(1.40, z) * step(SHOULDER + .001, v));
			ink = 0.;
			if (!back) c = mix(c, print * .5, (1. - smoothstep(.0025, .0035, abs(x))) * step(SHOULDER + .001, v));
		}
		if (v > COLLAR - .003) {
			// Ribbed knit around the neck.
			gather = abs(fract(UV2.x * 110.) - .5) * 2.;
		} else if (v < SHOULDER + .001) {
			float along = (SHOULDER - v) * SPAN;
			if (captain && !back) {
				float band = smoothstep(.128, .130, along) * (1. - smoothstep(.196, .198, along));
				float edge = band * (1. - smoothstep(.134, .136, along) * (1. - smoothstep(.190, .192, along)));
				c = mix(mix(c, vec3(.92, .80, .06), band), vec3(.02), edge);
			}
		} else if (lettered && back) {
			vec4 name = decal(vec2(x, z), cell, vec2(0., 1.418), vec2(.34, .075), vec2(0.), vec2(1., .22));
			vec4 number = decal(vec2(x, z), cell, vec2(0., 1.235), vec2(.300, .285), vec2(.05, .24), vec2(.95, 1.));
			c = letter(letter(c, name, print), number, print);
			ink = max(ink, max(name.a, number.a));
		} else if (lettered || suited && !back) {
			vec4 crest = decal(vec2(x, z), badge, vec2(.083, 1.337), vec2(.088, .088), vec2(0.), vec2(1.));
			c = mix(c, crest.rgb, crest.a);
			ink = max(ink, crest.a);
		}
	} else if (part == 1) {
		z = v * SPAN + SHORTS;
		// A panel down each outer seam and a line beside it.
		float in_ = side(z) - abs(x);
		c = mix(c, trim, 1. - smoothstep(.013, .015, in_));
		c = mix(c, trim, smoothstep(.0205, .0215, in_) * (1. - smoothstep(.0245, .0255, in_)));
		if (lettered && !back) {
			vec4 number = decal(vec2(x, z), cell, vec2(.105, .735), vec2(.095, .090), vec2(.05, .24), vec2(.95, 1.));
			c = mix(c, print, number.r * number.a);
			vec4 crest = decal(vec2(x, z), badge, vec2(-.105, .735), vec2(.070, .070), vec2(0.), vec2(1.));
			c = mix(c, crest.rgb, crest.a);
			ink = max(number.a, crest.a);
		}
		// Two rows of stitches hold the hem, one runs beside the panel.
		float row = min(min(abs(z - HEM - .017), abs(z - HEM - .021)), abs(in_ - .0175));
		gather = (1. - smoothstep(.0004, .0011, row)) * step(.3, fract((row == abs(in_ - .0175) ? z : x) / .0042)) * 1.6;
	} else if (!suited) {
		// A turned band in the second colour with two rings.
		c = mix(c, trim, step(.862, v));
		c = mix(c, primary, step(.895, v) * (1. - step(.915, v)) + step(.935, v) * (1. - step(.955, v)));
	}
	vec2 slope = vec2(0.);
	if (part == 1) {
		// Folds that fall from the hips and open towards the hem, no two alike.
		float drop = smoothstep(.95, .62, z), at = (abs(x) - .10) * mix(46., 30., drop) + (x < 0. ? 17. : 0.) + (back ? 41. : 0.) + seed * 9.;
		slope.x = (noise(vec2(at + .12, z * 5.)) - noise(vec2(at - .12, z * 5.))) * 1.5 * mix(.25, 1., drop) * sign(x);
	}
	if (part == 2 && suited) {
		// Trousers crease where they meet the shoes.
		vec2 at = vec2(UV2.x * 5. + seed, v * 13.), step_ = vec2(.02, 0.);
		float slack = .0045 * smoothstep(.75, .05, v), here = noise(at);
		slope = slack * vec2(noise(at + step_.xy) - here, (noise(at + step_.yx) - here) * 2.) / .0013;
	} else if (part == 2) {
		vec2 at = vec2(UV2.x, v), step_ = vec2(.0009, .0009) / SOCK;
		float close = 1. - clamp(fwidth(UV2.x) * SOCK.x / .0034 * 2.6, 0., 1.), here = knit(at, close);
		slope = (vec2(knit(at + vec2(step_.x, 0.), close), knit(at + vec2(0., step_.y), close)) - here) / .0009;
		// Little light reaches the grooves.
		gather = clamp(1. - here / .0035, 0., 1.) * .8;
	}
	float shade = part == 2 ? 1. : mix(1., max(f.b * f.b, .42), .85);
	shade *= 1. - (part == 2 ? .34 : .16 * (1. - clamp(fwidth(UV2.x * 110.), 0., 1.))) * gather;
	// The weave: small dimples in rows, open mesh down the flanks. It melts into the colour with distance.
	vec2 k = UV2 * SPAN / .0024;
	k.x += .5 * mod(floor(k.y), 2.);
	float near = 1. - clamp(length(fwidth(k)) * .75, 0., 1.), hole = 1. - smoothstep(.16, .36, length(fract(k) - .5));
	bool vent = part == 0 && v > SHOULDER && abs(x) > side(z) - .017 && z < 1.335;
	if (part != 2) shade *= 1. - near * hole * (ink > .5 ? .05 : vent ? .55 : .26);
	c *= shade;

	// Grass and earth from falls: most on the shorts, the socks and the tail of the shirt.
	vec3 g = texture(grain, UV2 * vec2(1.7, 2.3) + seed).rgb, fine = texture(grain, UV2 * 9. + seed).rgb;
	float low = part == 0 ? smoothstep(1.35, .88, z) * .55 + .12 : part == 1 ? .85 : 1. - .5 * v;
	float stain = smoothstep(.62, .30, g.r + .35 * (fine.b - .5) + (1. - dirt * low)) * .75;
	c = mix(c, mix(vec3(.075, .10, .022), vec3(.13, .085, .045), step(.5, fine.r)) * (.7 + .6 * fine.g), clamp(stain, 0., .7));
	// Sweat darkens the chest and the back.
	float wet = part == 0 && v > SHOULDER ? dirt * smoothstep(.17, .02, abs(x) + .12 * (g.g - .5)) * smoothstep(1.12, 1.30, z) : 0.;
	ALBEDO = c * (1. - .20 * wet);
	// Shorts are of a smoother cloth than shirts, socks of cotton.
	ROUGHNESS = mix(mix(part == 1 ? .62 : part == 2 ? .92 : .70, .55, ink), .55, wet);
	SPECULAR = part == 2 ? .12 : .34;
	NORMAL_MAP = part == 2 ? normalize(vec3(-slope, 1.)) * .5 + .5 : vec3(f.rg - slope * .5, 1.);
	NORMAL_MAP_DEPTH = part == 2 ? 1. : 1.25;
	AO = part == 2 ? 1. : f.b;
	AO_LIGHT_AFFECT = .45;
	if (!FRONT_FACING) ALBEDO *= .30;
	// Polyester lets a little light through, and its fibres catch it at grazing angles.
	BACKLIGHT = c * .08;
	RIM = .20;
	RIM_TINT = .85;
}
