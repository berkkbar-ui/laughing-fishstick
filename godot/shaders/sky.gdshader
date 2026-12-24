shader_type sky;
// A clear sky with thin high cloud, at the hour Stadium.cs asks for. Nothing moves, so the radiance is computed once.
uniform vec3 top = vec3(.13, .29, .62);
uniform vec3 horizon = vec3(.62, .73, .86);
uniform vec3 glow = vec3(1., .82, .58);
uniform vec3 cloud = vec3(1.02, 1., .97);
// What the undersides of roofs and players see: the lit turf and the stands.
uniform vec3 ground = vec3(.17, .22, .13);
// How far the glow of the sun spreads. 0 when it has set.
uniform float spread = 1.;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3. - 2. * f);
	return mix(mix(hash(i), hash(i + vec2(1., 0.)), f.x), mix(hash(i + vec2(0., 1.)), hash(i + vec2(1.)), f.x), f.y);
}
float fbm(vec2 p) {
	float sum = 0., size = .5;
	for (int i = 0; i < 5; i++) { sum += noise(p) * size; p = p * 2.03 + vec2(17.3, 9.1); size *= .5; }
	return sum;
}

void sky() {
	float up = max(EYEDIR.y, 0.);
	vec3 c = mix(horizon, top, pow(up, .55));
	float sun = max(dot(EYEDIR, LIGHT0_DIRECTION), 0.);
	c += glow * spread * (.20 * pow(sun, 6.) + .55 * pow(sun, 90.));
	if (EYEDIR.y > .01) {
		vec2 p = EYEDIR.xz / (EYEDIR.y + .12);
		float veil = smoothstep(.50, .86, fbm(p * vec2(1.1, 2.1) + 3.)) * smoothstep(.02, .25, EYEDIR.y);
		c = mix(c, cloud * (1. + .5 * spread * pow(sun, 8.)), veil * .72);
	}
	c = mix(c, ground, smoothstep(.02, -.10, EYEDIR.y));
	if (!AT_CUBEMAP_PASS && spread > 0.) c += LIGHT0_COLOR * smoothstep(.99992, .99997, dot(EYEDIR, LIGHT0_DIRECTION)) * 30.;
	COLOR = c;
}
