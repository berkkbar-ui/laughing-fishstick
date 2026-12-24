shader_type spatial;
// Hair as layers over the scalp: every layer shows only the strands that are long enough to reach it (footballer.py, strands).
// UV spreads the scalp around the crown over half a metre, UV2 is the skin's unwrap, COLOR the layer and the length there.
render_mode cull_disabled, alpha_to_coverage, diffuse_burley, specular_schlick_ggx;
uniform sampler2D masks : hint_default_black, filter_linear_mipmap;
uniform vec3 tint : source_color = vec3(.08, .05, .03);
// 0 smooth strands, 1 tight curls.
uniform float curl = 0.;
// The way the locks lie on the flat scalp: to the right and forwards.
uniform vec2 flow = vec2(0., 1.);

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

// Neighbouring strands lean together into locks, 6 mm wide and three times as long, and curls into tufts.
float locks(vec2 at) {
	vec2 along = normalize(flow), p = vec2(dot(at, vec2(along.y, -along.x)), dot(at, along));
	p.x += (noise(at * 60.) - .5) * .008;
	float smooth_lock = noise(p * vec2(170., 48.)) * .62 + noise(p * vec2(420., 95.) + 3.1) * .38;
	float tuft = noise(at * 150.) * .6 + noise(at * 330. + 5.7) * .4;
	return smoothstep(.22, .78, mix(smooth_lock, tuft, curl));
}

void fragment() {
	vec2 at = UV * .5;
	float layer = COLOR.r, metres = COLOR.g * .05, big = smoothstep(.004, .014, metres);
	float lock = locks(at);
	// Strands run into their lock on the way up.
	at += (vec2(noise(at * 260.), noise(at * 260. + 7.3)) - .5) * mix(.0018, .0040, curl) * layer;
	vec2 grid = at / .0011;
	vec3 h = hash(floor(grid));
	float top = mix(1., mix(.34, 1.04, lock), big);
	float reach = top * mix(.72, 1., h.x), thin = 1. - layer / max(reach, .01);
	float strand = smoothstep(0., .22, thin + .10) * smoothstep(.66, .44, length(fract(grid) - .5 - (h.yz - .5) * .35) - .24 * thin);
	// Too small to see: the share of the layer that is covered instead.
	float blurred = smoothstep(1.02, .84, layer / top);
	float cover = mix(strand, blurred, smoothstep(.45, 1.3, length(fwidth(grid))));
	// The hairline is ragged.
	float line = texture(masks, UV2).r;
	cover *= smoothstep(.22, .55, line + (h.z - .5) * .5);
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
