shader_type spatial;
// An eyeball. The unwrap holds angles from straight ahead, so the iris can turn towards what the player looks at. A U of 3 marks teeth, 4 the tongue, 5 the inside of the mouth.
uniform vec3 colour : source_color = vec3(.25, .13, .06);
uniform float seed = 0.;
// To the player's right and up, in radians. At rest he looks a little down, or the white would show below the iris.
instance uniform vec2 gaze : instance_index(2) = vec2(0.);
// An iris is 11.7 mm wide.
const float IRIS = .385;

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

varying flat float part;

void vertex() {
	part = UV.x;
}

void fragment() {
	if (UV.x > 2.) {
		// What light there is comes from the front and above, not from the grass. The lips shade the teeth, the more the further back they stand.
		NORMAL = normalize(NORMAL + (VIEW_MATRIX * vec4(0., 1.2, 0., 0.)).xyz);
		float side = abs(UV.y > 10. ? UV.y - 20. : UV.y), depth = UV.y > 10. ? .22 + .2 * side : smoothstep(1.5, 5., side);
		float gap = abs(fract(UV.y + .5) - .5), line = mix(.45, 1., smoothstep(.0, .09, gap));
		vec3 tooth = vec3(.62, .58, .50) * mix(1., line, clamp(.35 / fwidth(UV.y), 0., 1.)) * mix(1., .2, min(depth, 1.));
		ALBEDO = UV.x > 4.5 ? vec3(.06, .010, .010) : UV.x > 3.5 ? vec3(.21, .058, .055) : tooth;
		ROUGHNESS = .5;
		SPECULAR = UV.x > 4.5 ? 0. : .2;
		AO = UV.x > 4.5 ? .5 : UV.x > 3.5 ? .6 : .9;
	} else {
		vec2 ball = (UV - .5) * 4., at = ball - gaze + vec2(0., .06);
		// The iris lies 3 mm behind the cornea, which bends the light: it seems to slide when seen from the side.
		vec3 look = normalize(VIEW);
		vec2 slide = vec2(dot(look, normalize(TANGENT)), dot(look, normalize(BINORMAL)));
		float r = length(at), inside = 1. - smoothstep(IRIS * .8, IRIS, r);
		vec2 deep = at + slide * .06 * inside;
		float d = length(deep) / IRIS, angle = atan(deep.y, deep.x), edge = fwidth(d) + .02;
		// Fibres run outwards from the pupil, with a paler ruff around it and a dark ring at the rim.
		float fibre = noise(vec2(angle * 14. + seed, d * 2.5)) * .6 + noise(vec2(angle * 34. - seed, d * 4.)) * .4;
		float ruff = smoothstep(.40, .50, d + fibre * .08) * smoothstep(.74, .54, d);
		vec3 iris = colour * mix(.55, 1.5, fibre) * (1. + .55 * ruff);
		iris *= mix(1., .10, smoothstep(.66, .97, d));
		iris *= smoothstep(.36 - edge, .36 + edge, d);
		// The white is never white: it yellows and reddens towards the corners, where the lids shade it.
		float corner = smoothstep(.30, .95, length(ball * vec2(.9, 1.)));
		float vein = smoothstep(.72, .95, noise(ball * vec2(7., 34.) + seed)) * corner;
		vec3 white = mix(vec3(.38, .36, .345), vec3(.26, .18, .16), corner) - vec3(.02, .14, .14) * vein;
		vec3 c = mix(iris, white, smoothstep(1. - edge, 1. + edge, d + (fibre - .5) * .05));
		// The upper lid and its lashes throw a shadow on the ball.
		float shade = mix(1., .38, smoothstep(.06, .34, ball.y)) * mix(1., .75, smoothstep(-.18, -.36, ball.y)) * mix(1., .6, smoothstep(.45, .9, abs(ball.x)));
		ALBEDO = c * shade;
		AO = shade;
		AO_LIGHT_AFFECT = .6;
		// The cornea stands out as a steeper dome.
		NORMAL_MAP = vec3(clamp(at / IRIS * .16 * inside, -.4, .4) + .5, 1.);
		NORMAL_MAP_DEPTH = 1.;
		ROUGHNESS = mix(.16, .04, inside);
		SPECULAR = .55;
		// The bright sky or the floodlights over the stand leave a small glint in the upper half of a wet eye.
		vec3 lamp = normalize((VIEW_MATRIX * vec4(0., .64, 0., 0.)).xyz + .77 * look), dome = normalize(NORMAL + (TANGENT * at.x + BINORMAL * at.y) * .45 * inside);
		EMISSION = vec3(.55, .58, .62) * smoothstep(.985, .996, dot(dome, normalize(lamp + look))) * smoothstep(1., .9, r / IRIS);
	}
}

// Hardly any of the sun gets into a mouth, and shadow maps are too coarse to know that: it takes an even share. The eye takes light like any
// smooth surface (GGX).
void light() {
	if (part < 2.) {
		float facing = clamp(dot(NORMAL, LIGHT), 0., 1.);
		vec3 middle = normalize(LIGHT + VIEW);
		float nh = clamp(dot(NORMAL, middle), 0., 1.), lh = clamp(dot(LIGHT, middle), 0., 1.), nv = max(dot(NORMAL, VIEW), .001);
		float a = max(ROUGHNESS * ROUGHNESS, .002), a2 = a * a, f = nh * nh * (a2 - 1.) + 1.;
		float spread = a2 / (PI * f * f), masked = .5 / max(mix(2. * facing * nv, facing + nv, a), .0001);
		float mirror = .045 + .955 * pow(1. - lh, 5.);
		DIFFUSE_LIGHT += facing * ATTENUATION * LIGHT_COLOR / PI;
		SPECULAR_LIGHT += spread * masked * mirror * facing * ATTENUATION * LIGHT_COLOR * SPECULAR_AMOUNT;
	} else {
		DIFFUSE_LIGHT += .24 * clamp(dot(NORMAL, LIGHT) + .3, 0., 1.) * (LIGHT_IS_DIRECTIONAL ? 1. : ATTENUATION) * LIGHT_COLOR / PI;
	}
}
