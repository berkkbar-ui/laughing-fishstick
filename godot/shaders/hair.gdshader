shader_type spatial;
// Curls as layers over the scalp: every layer shows only the hair that is long enough to reach it (footballer.py, curls).
// UV spreads the scalp around the crown over half a metre, UV2 is the skin's unwrap, COLOR the layer, the length there and how thick a beard is.
render_mode cull_disabled, alpha_to_coverage, diffuse_burley, specular_schlick_ggx;
uniform sampler2D masks : hint_default_black, filter_linear_mipmap;
uniform vec3 tint : source_color = vec3(.08, .05, .03);
// 0 cropped close, 1 tight curls.
uniform float curl = 0.;
uniform bool beard = false;

vec3 hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * vec3(.1031, .1030, .0973));
	q += dot(q, q.yxz + 33.33);
	return fract((q.xxy + q.yzz) * q.zyx);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3. - 2. * f);
	return mix(mix(hash(i).x, hash(i + vec2(1., 0.)).x, f.x), mix(hash(i + vec2(0., 1.)).x, hash(i + vec2(1.)).x, f.x), f.y);
}

// Neighbouring curls lean together into tufts.
float tufts(vec2 at) { return smoothstep(.22, .78, noise(at * 150.) * .6 + noise(at * 330. + 5.7) * .4); }

void fragment() {
	// A beard lies on the unwrap of the skin, a metre wide, and its hairs are half as thick.
	vec2 at = UV * (beard ? 2. : .5);
	float layer = COLOR.r, metres = COLOR.g * .05, big = smoothstep(.004, .014, metres);
	float lock = tufts(at);
	// Strands run into their tuft on the way up.
	at += (vec2(noise(at * 260.), noise(at * 260. + 7.3)) - .5) * mix(.0018, .0040, curl) * layer;
	vec2 grid = at / .0011;
	vec3 h = hash(floor(grid));
	float top = mix(1., mix(.34, 1.04, lock), big);
	float reach = top * mix(.72, 1., h.x), thin = 1. - layer / max(reach, .01);
	float strand = smoothstep(0., .22, thin + .10) * smoothstep(.66, .44, length(fract(grid) - .5 - (h.yz - .5) * .35) - .24 * thin);
	// Too small to see: the share of the layer that is covered instead.
	float blurred = smoothstep(1.02, .84, layer / top);
	float cover = mix(strand, blurred, smoothstep(.45, 1.3, length(fwidth(grid))));
	// Towards the hairline there are fewer hairs, until single ones stand on the skin.
	// A beard is painted on the skin. Up close single hairs stand on it, most where it is full.
	float line = beard ? smoothstep(.30, 1., textureLod(masks, UV2, 2.).g) * COLOR.b * .8 : texture(masks, UV2).r;
	cover *= mix(step(h.z, smoothstep(.10, .85, line)), smoothstep(.10, .85, line), smoothstep(.45, 1.3, length(fwidth(grid))));
	ALPHA = clamp(cover, 0., 1.);
	ALPHA_SCISSOR_THRESHOLD = .45;
	ALPHA_ANTIALIASING_EDGE = .3;
	ALPHA_TEXTURE_COORDINATE = grid;
	// Little light reaches the roots and the gaps between the locks.
	float depth = mix(.34, 1.05, pow(layer, 1.3)) * mix(1., mix(.50, 1.35, lock), .35 + .65 * big) * mix(.80, 1.20, h.y);
	ALBEDO = tint * depth;
	ROUGHNESS = mix(.50, .75, curl) + .1 * h.x;
	SPECULAR = .40 * layer * lock * (.3 + .7 * h.x);
	// The locks' own relief, from how the height changes over the picture.
	vec3 n = normalize(FRONT_FACING ? NORMAL : -NORMAL), dx = dFdx(VERTEX), dy = dFdy(VERTEX);
	vec3 r1 = cross(dy, n), r2 = cross(n, dx);
	float det = dot(dx, r1), rise = metres * .55 * big;
	vec3 slope = sign(det) * (dFdx(lock) * r1 + dFdy(lock) * r2) * rise;
	NORMAL = normalize(normalize(max(abs(det), 1e-9) * n - slope) + (h - .5) * .30);
	BACKLIGHT = tint * .3 * layer;
}
