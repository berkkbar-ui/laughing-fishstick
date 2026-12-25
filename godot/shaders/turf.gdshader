shader_type spatial;
// The pitch: blades from tools/blender/grass.py, mowing bands, wear and painted lines, all laid out in world metres.
render_mode diffuse_burley, specular_schlick_ggx;
uniform sampler2D blades : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D bumps : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D noise : filter_linear_mipmap_anisotropic, repeat_enable;
const vec2 HALF = vec2(52.5, 34.);
const float PAINT = .06;       // half the width of a line
varying vec3 world;

void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz; }

// Share of a pixel of width px that a line of half width PAINT at distance d covers.
float stroke(float d, float px) { return clamp(min(d + px * .5, PAINT) - max(d - px * .5, -PAINT), 0., px) / px; }

float frame(vec2 p, vec2 centre, vec2 size, float px) {
	vec2 q = abs(p - centre) - size;
	return stroke(length(max(q, 0.)) + min(max(q.x, q.y), 0.), px);
}

// Lines of one half; the pitch is symmetrical. The outer edges of the lines are the limits of each area.
float lines(vec2 p, float px) {
	vec2 q = abs(p);
	float ink = frame(p, vec2(0.), HALF - PAINT, px);
	ink = max(ink, stroke(q.x, px) * step(q.y, HALF.y));
	float r = length(q);
	ink = max(ink, stroke(r - 9.15 + PAINT, px));
	ink = max(ink, 1. - smoothstep(.11 - px, .11 + px, r));
	ink = max(ink, frame(q, vec2(HALF.x - 8.25, 0.), vec2(8.25, 20.16) - PAINT, px));
	ink = max(ink, frame(q, vec2(HALF.x - 2.75, 0.), vec2(2.75, 9.16) - PAINT, px));
	float spot = length(q - vec2(HALF.x - 11., 0.));
	ink = max(ink, 1. - smoothstep(.11 - px, .11 + px, spot));
	ink = max(ink, stroke(spot - 9.15 + PAINT, px) * step(q.x, HALF.x - 16.5));
	ink = max(ink, stroke(length(q - HALF) - 1. + PAINT, px) * step(q.x, HALF.x) * step(q.y, HALF.y));
	return ink;
}

// Blades at a shift that changes from patch to patch, so that no repeat can be seen.
vec3 untiled(sampler2D sheet, vec2 uv, float patch) {
	float k = patch * 7.;
	vec2 a = sin(vec2(3., 7.) * floor(k)), b = sin(vec2(3., 7.) * (floor(k) + 1.)), dx = dFdx(uv), dy = dFdy(uv);
	return mix(textureGrad(sheet, uv + a, dx, dy), textureGrad(sheet, uv + b, dx, dy), smoothstep(.35, .65, fract(k))).rgb;
}

void fragment() {
	vec2 p = world.xz;
	float px = max(length(fwidth(p)) * .72, .002);
	vec3 broad = texture(noise, p * .013).rgb, patchy = texture(noise, p * .071 + .3).rgb;
	float patch = texture(noise, p * .043 + .7).g;
	vec3 plain = textureLod(blades, vec2(.5), 9.).rgb, fine = untiled(blades, p * .92, patch);
	float mean = dot(plain, vec3(.33));
	// From far away only the colour is left of the blades.
	vec3 grass = mix(fine, plain, smoothstep(.02, .07, px) * .8);
	// Tufts and thin places, a hand to a stride wide. They are what the stand still sees of the blades.
	vec3 tufts = texture(noise, p * .41 + .1).rgb;
	float clumps = texture(noise, mat2(vec2(.8, .6), vec2(-.6, .8)) * p * 1.13 + .6).r;    // turned, so that the two never line up
	float rough = (tufts.r - .5) * .9 + (clumps - .5) * .7;
	grass *= 1. + .36 * rough;
	grass *= mix(vec3(1.), vec3(1.14, 1.02, .80), clamp((tufts.b - .5) * 2.2, 0., 1.));

	// Mowing bands lie towards or away from the viewer: 5.25 m along the pitch, with a fainter cut across it.
	float edge = (patchy.b - .5) * .10;
	float along = sin((p.x + edge) * 3.14159 / 5.25), across = sin((p.y + edge) * 3.14159 / 5.6667 + 1.5708);
	float w = px * .6;
	float band = clamp(along / (w + .02), -1., 1.) * step(abs(p.x), HALF.x + 3.), cross_band = clamp(across / (w + .02), -1., 1.);
	// Which bands stand out depends on where one looks from: along the way they were mown.
	vec2 look = normalize(p - CAMERA_POSITION_WORLD.xz + .001);
	grass *= 1. - .17 * band * look.y + .13 * cross_band * look.x;
	// A cool, watered green; the band lying away from the viewer is darker and bluer.
	grass *= vec3(.345, .575, .48) * vec3(1. - .05 * band * look.y, 1., 1. + .05 * band * look.y);
	grass *= .86 + .28 * broad.r;
	grass = mix(grass, grass * vec3(1.16, 1.02, .86), smoothstep(.55, .85, patchy.r) * .35);

	// Studs wear the goalmouths, the spots and the touchline where the assistant runs.
	vec2 q = abs(p);
	float wear = .75 * exp(-dot((q - vec2(50.6, 0.)) * vec2(.42, .26), (q - vec2(50.6, 0.)) * vec2(.42, .26)));
	wear += .35 * exp(-dot(q - vec2(41.5, 0.), q - vec2(41.5, 0.)) * .8) + .30 * exp(-dot(q, q) * .30);
	wear += .30 * exp(-pow((q.y - 35.3) * 1.6, 2.));
	wear = clamp(wear * (.35 + 1.3 * patchy.r) - .10 + (dot(fine, vec3(.33)) / mean - 1.) * -.10 * step(.05, wear), 0., .5);
	grass = mix(grass, vec3(.13, .125, .055) * (.75 + .5 * patchy.b), wear);

	// Paint sits on the blades, so it is broken up by them from close by.
	float ink = lines(p, px) * mix(.93, .72 + .42 * smoothstep(.3, 1.2, dot(fine, vec3(.33)) / mean), clamp(1. - px * 40., 0., 1.));
	ALBEDO = mix(grass, vec3(.80, .82, .78) * (.88 + .12 * patchy.g), clamp(ink, 0., 1.));
	vec3 n = untiled(bumps, p * .92, patch);
	NORMAL_MAP = n;
	NORMAL_MAP_DEPTH = .55;
	ROUGHNESS = .82;
	SPECULAR = .22;
	BACKLIGHT = grass * .15 * (1. - ink);
}
