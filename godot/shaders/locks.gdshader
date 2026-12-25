shader_type spatial;
// Straight hair in flat locks (footballer.py, locks). UV runs across a lock and from its tip to its root, UV2 holds its own number and how
// close to the hairline it grows. Every lock is some fifteen strands that thin out towards the tip.
render_mode cull_disabled, alpha_to_coverage, diffuse_burley, specular_schlick_ggx;
uniform vec3 tint : source_color = vec3(.08, .05, .03);
const float STRANDS = 17.;

vec3 hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * vec3(.1031, .1030, .0973));
	q += dot(q, q.yxz + 33.33);
	return fract((q.xxy + q.yzz) * q.zyx);
}

// So many strands side by side, each as long as chance has it: three random numbers of the strand, and whether it is here.
vec4 strands(float x, float count, float along, float own) {
	vec3 h = hash(vec2(floor(x * count), own));
	float left = 1. - along / mix(.45, 1., h.x);
	float off = abs(fract(x * count) - .5 + (h.y - .5) * .3), half_ = mix(.03, .50, smoothstep(0., .70, left));
	return vec4(h, smoothstep(half_ + .10, half_ - .06, off) * step(0., left) * step(abs(x - .5), .5) * step(h.z * .16, along));
}

varying float shift;
varying vec3 fibre;

void fragment() {
	float along = 1. - UV.y, own = floor(UV2.x * 4096.);
	vec3 lock = hash(vec2(own, 7.));
	// Strands wander a little and run together at the tip.
	float x = UV.x + (.10 * sin(along * 5. + lock.x * 6.3) + .05 * sin(along * 13. + lock.y * 6.3)) * along;
	x = (x - .5) * mix(1., 1.5, along * along) * (1. + .5 * smoothstep(.2, 0., along)) + .5;
	// From close by there are single strands, from the touchline tufts of four, and from the stand the share of the lock that is covered.
	float fine = fwidth(x * STRANDS);
	vec4 one = strands(x, STRANDS, along, own), four = strands(x, STRANDS / 4., along, own + .5);
	float dense = smoothstep(1.02, .45, along) * smoothstep(-.06, .14, along) * smoothstep(.55, .38, abs(x - .5));
	float cover = mix(mix(one.w, four.w, smoothstep(.35, 1., fine)), dense * .85, smoothstep(1.4, 4., fine));
	vec3 h = mix(one.xyz, four.xyz, smoothstep(.35, 1., fine));
	// Fewer strands towards the hairline.
	cover *= step(h.z, smoothstep(-.15, .40, 1. - UV2.y) * 1.1 - .02);
	ALPHA = clamp(cover, 0., 1.);
	ALPHA_SCISSOR_THRESHOLD = .42;
	ALPHA_ANTIALIASING_EDGE = .3;
	ALPHA_TEXTURE_COORDINATE = UV * vec2(STRANDS, 8.);
	// Little light reaches the roots.
	float root = mix(.55, 1.06, smoothstep(0., .45, along));
	ALBEDO = tint * root * mix(.72, 1.30, h.y) * mix(.86, 1.14, lock.z);
	shift = (h.x - .5) * .16;
	fibre = normalize(BINORMAL);
	ROUGHNESS = .7;
	SPECULAR = .3;
	NORMAL = normalize(FRONT_FACING ? NORMAL : -NORMAL);
	AO = root;
	BACKLIGHT = tint * .4;
}

// Light on a bundle of fibres (Kajiya and Kay 1989, Marschner 2003): a pale streak where the light mirrors off the scales, tilted towards the root,
// and one in the hair's own colour from light that has been inside it.
void light() {
	vec3 strand = fibre, middle = normalize(LIGHT + VIEW);
	float facing = dot(NORMAL, LIGHT), wrap = clamp((facing + .30) / 1.30, 0., 1.), lit = smoothstep(-.10, .35, facing);
	vec3 first = normalize(strand + NORMAL * (shift - .06)), second = normalize(strand + NORMAL * (shift + .12));
	float a = dot(first, middle), b = dot(second, middle);
	float gloss = pow(sqrt(max(1. - a * a, 0.)), 90.), glow = pow(sqrt(max(1. - b * b, 0.)), 22.);
	DIFFUSE_LIGHT += wrap * ATTENUATION * LIGHT_COLOR / PI;
	SPECULAR_LIGHT += (gloss * .0035 + glow * .10 * ALBEDO) * lit * ATTENUATION * LIGHT_COLOR * SPECULAR_AMOUNT;
}
