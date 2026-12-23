shader_type spatial;
// Match ball: 12 pentagons and 20 hexagons, found from the direction of a point on the sphere, with coloured blades.
render_mode diffuse_burley, specular_schlick_ggx;
varying vec3 at;
const float G = 1.618034;
// Distances of the faces of a truncated icosahedron from its centre, for equal edges.
const float PENTAGON = 2.32744, HEXAGON = 2.26728;

void vertex() {
	at = VERTEX;
}

void face(vec3 n, vec3 p, float reach, inout vec3 best, inout float first, inout float second) {
	float d = dot(p, n) / (length(n) * reach);
	float s = abs(d);
	if (s > first) {
		second = first;
		first = s;
		best = n * sign(d);
	} else {
		second = max(second, s);
	}
}

void fragment() {
	vec3 p = normalize(at), best = vec3(0.);
	float first = 0., second = 0.;
	for (int k = 0; k < 3; k++) {
		for (float s = -1.; s < 2.; s += 2.) {
			vec3 five = vec3(0., s, G), six = vec3(0., s / G, G);
			face(k == 0 ? five : k == 1 ? five.zxy : five.yzx, p, PENTAGON, best, first, second);
			face(k == 0 ? six.yxz : k == 1 ? six.zyx : six.xzy, p, HEXAGON, best, first, second);
		}
	}
	for (float s = -1.; s < 2.; s += 2.) {
		face(vec3(1., 1., s), p, HEXAGON, best, first, second);
		face(vec3(1., -1., s), p, HEXAGON, best, first, second);
	}
	float edge = (first - second) * 2.3;
	float wide = fwidth(edge);
	float seam = 1. - smoothstep(.004, .012 + wide, edge);
	vec3 n = normalize(best), across = p - n * dot(p, n);
	float away = length(across) * 4.8;
	bool pentagon = abs(length(best) - sqrt(1. + G * G)) < .01;
	// Blades turn round the middle of each pentagon.
	vec3 u = normalize(cross(n, abs(n.y) > .9 ? vec3(1., 0., 0.) : vec3(0., 1., 0.)));
	float angle = atan(dot(across, cross(n, u)), dot(across, u));
	float blade = pentagon ? smoothstep(-.12, .12, sin(angle * 5. + away * 3.4) - .1) : 0.;
	vec3 white = vec3(.86, .87, .88);
	vec3 paint = mix(vec3(.02, .05, .20), vec3(.93, .23, .05), step(.62, away));
	vec3 c = mix(white, paint, blade * smoothstep(.03, .12, away));
	ALBEDO = mix(c, vec3(.10), seam * .75);
	ROUGHNESS = mix(.36, .7, seam);
	SPECULAR = .45;
	CLEARCOAT = .25;
	CLEARCOAT_ROUGHNESS = .3;
}
