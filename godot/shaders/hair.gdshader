shader_type spatial;
// Curls as layers over the scalp: every layer shows only the hair that is long enough to reach it (footballer.py, curls).
// UV spreads the scalp around the crown over half a metre, UV2 is the skin's unwrap, COLOR the layer, the length there and how full the hair stands.
render_mode cull_disabled, alpha_to_coverage, diffuse_burley, specular_schlick_ggx;
uniform sampler2D masks : hint_default_black, filter_linear_mipmap;
uniform vec3 tint : source_color = vec3(.08, .05, .03);
// 0 cropped close, 1 tight curls.
uniform float curl = 0.;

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
// Tufts of curls are round. Straight hair lies in strands that run outwards from the crown, which is the middle of the unwrap: where they are cut they part a little.
float tufts(vec2 at) {
	vec2 out_ = at - .25;
	float far = length(out_), way = atan(out_.y, out_.x) + .35 * noise(at * 22.);
	float strands = noise(vec2(way * 46. * (.35 + far * 4.), far * 95.)) * .55 + noise(vec2(way * 120. * (.35 + far * 4.), far * 210. + 9.)) * .45;
	return smoothstep(.22, .78, mix(strands, noise(at * 150.) * .6 + noise(at * 330. + 5.7) * .4, curl));
}

void fragment() {
	vec2 at = UV * .5;
	float layer = COLOR.r, metres = COLOR.g * .05, big = smoothstep(.004, .014, metres);
	// A curl winds round on its way up, a turn to every eleven millimetres, and no two begin at the same place.
	float turn = layer * metres * 570. + 6.3 * noise(at * 90. + 2.1);
	at += vec2(cos(turn), sin(turn)) * .0052 * curl * smoothstep(.0, .012, layer * metres);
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
	// Towards the hairline there are fewer hairs. The last centimetre is short ones that lie on the skin: see scalp in skin.gdshader.
	// Where the sides are faded they thin out the same way.
	float line = min(texture(masks, UV2).r, mix(.40, .95, COLOR.b));
	float dense = smoothstep(.10, .85, line) * 1.04 - .04;
	cover *= mix(step(h.z, dense), dense, smoothstep(.45, 1.3, length(fwidth(grid))));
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
