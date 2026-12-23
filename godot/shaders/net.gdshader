shader_type spatial;
// Goal nets of 12 cm square mesh. UV is in metres. The cloth bulges and rings where the ball arrives.
render_mode cull_disabled, diffuse_burley, specular_disabled, depth_prepass_alpha;
uniform vec3 impact;
uniform float age = 9.;

void vertex() {
	float side = sign(VERTEX.x);
	float free = smoothstep(52.6, 54.2, abs(VERTEX.x)) * smoothstep(0., .35, VERTEX.y);
	float far = length(VERTEX - impact), t = age - far * .05;
	if (t > 0. && t < 2.5 && side * impact.x > 0.) VERTEX.x += side * free * .62 * exp(-2.6 * t - .75 * far) * cos(9. * t - .5);
	VERTEX.x += side * free * .012 * sin(TIME * 1.7 + VERTEX.z * 1.9 + VERTEX.y);
}

void fragment() {
	vec2 q = UV / .12, w = fwidth(q);
	// Exact coverage of a 4 mm cord by a pixel of width w, so the net thins out with distance instead of flickering.
	vec2 d = abs(fract(q) - .5) - .5 + .018;
	vec2 cord = clamp((d + w * .5) / max(w, vec2(.0001)), vec2(0.), min(vec2(1.), vec2(.036) / max(w, vec2(.0001))) );
	ALBEDO = vec3(.92, .93, .94);
	ROUGHNESS = .8;
	ALPHA = clamp(max(cord.x, cord.y) + .25 * min(cord.x, cord.y), 0., 1.);
	BACKLIGHT = vec3(.3);
}
