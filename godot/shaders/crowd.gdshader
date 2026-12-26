shader_type spatial;
// Supporters: one card each, turned to the camera about the vertical. The atlas has sixteen people by four poses (crowd.py).
// Custom data: random, sky, visitors, random.
render_mode cull_disabled, diffuse_lambert, specular_disabled, alpha_to_coverage;
uniform sampler2D people : source_color, filter_linear_mipmap;
uniform sampler2D masks : filter_linear_mipmap;
uniform vec3 home : source_color = vec3(.1, .3, .8);
uniform vec3 away : source_color = vec3(.8, .1, .1);
// The supporters of the home side and the visitors: 0 quiet, 1 a goal.
uniform vec2 mood = vec2(0.);
// Where a scorer celebrates (x and z), and how much the people near him surge towards him.
uniform vec3 scorer = vec3(0.);
const vec2 PEOPLE = vec2(16., 4.);
varying flat vec3 shirt;
varying flat vec3 scarf;
varying flat float sky_share;

float hash(float n) { return fract(sin(n * 78.233) * 43758.5453); }

void vertex() {
	vec4 seat = INSTANCE_CUSTOM;
	float a = seat.x, b = seat.w, c = hash(a + b * 3.1), d = hash(b * 7.7 + a);
	// Some seats stay empty.
	float taken = step(.06, d);
	// Each supporter has a threshold for clapping and one for jumping up. The visitors are always livelier.
	float heat = (seat.z > .5 ? mood.y : mood.x) + (seat.z > .5 ? .18 : 0.) + .10 * sin(TIME * .31 + floor(MODEL_MATRIX[3].x * .12) * 1.7);
	// The nearest ones all jump up and crowd towards the front.
	vec2 there = scorer.xy - MODEL_MATRIX[3].xz;
	float close = scorer.z * step(.5, seat.z > .5 ? mood.y : mood.x) * smoothstep(32., 14., length(there)) * smoothstep(10., 3., MODEL_MATRIX[3].y);
	heat += close * 1.1;
	bool up = heat > .10 + .75 * c;
	float beat = fract(TIME * (1.4 + .8 * b) + a);
	float row = up ? (b > .55 || heat > .75 ? 3. : 2.) : (c > .62 ? 1. : 0.);
	float hop = up ? abs(sin((TIME * (1.6 + .5 * b) + a) * 3.1416)) * (row > 2.5 ? .16 : .04) * min(heat * 1.4, 1.) : 0.;
	float person = floor(a * PEOPLE.x * .9999);
	bool flip = b > .5;
	UV = (vec2(person + (flip ? 1. - UV.x : UV.x), row + UV.y)) / PEOPLE;
	// Clothing: club colours, and the everyday dark and pale clothes of a crowd.
	vec3 club = seat.z > .5 ? away : home;
	float pick = hash(a * 5.3 + b);
	vec3 plain = pick < .40 ? vec3(.028, .032, .040) : pick < .62 ? vec3(.085, .092, .11) : pick < .69 ? vec3(.40, .40, .39)
		: pick < .83 ? vec3(.03, .055, .12) : pick < .90 ? vec3(.17, .125, .08) : pick < .96 ? vec3(.075, .11, .07) : vec3(.20, .04, .04);
	shirt = c < (seat.z > .5 ? .66 : .46) ? mix(club, vec3(dot(club, vec3(.33))), .15) * (.55 + .5 * b) : plain;
	scarf = mix(club, vec3(.62), .55 * step(.86, b)) * (.7 + .4 * a);
	sky_share = seat.y;
	vec3 root = MODEL_MATRIX[3].xyz + vec3(MODEL_MATRIX[2].x, 0., MODEL_MATRIX[2].z) * (up ? .28 : .02);
	root.xz += normalize(there + vec2(.001)) * close * (.15 + .3 * c);
	vec3 view = CAMERA_POSITION_WORLD - root;
	vec2 to = normalize(view.xz);
	float tall = (.95 + .1 * d) * taken, sway = up ? sin(TIME * 2.1 + a * 6.28) * .03 : sin(TIME * .7 + a * 40.) * .012;
	vec3 right = vec3(to.y, 0., -to.x);
	vec3 world = root + right * (VERTEX.x * tall + sway * VERTEX.y) + vec3(0., VERTEX.y * tall + hop, 0.);
	VERTEX = (inverse(MODEL_MATRIX) * vec4(world, 1.)).xyz;
	NORMAL = inverse(mat3(MODEL_MATRIX)) * normalize(vec3(to.x, .75, to.y));
}

void fragment() {
	vec4 c = texture(people, UV);
	vec2 m = texture(masks, UV).rg;
	c.rgb *= mix(mix(vec3(1.), shirt * 1.5, m.r), scarf * 1.3, m.g);
	ALBEDO = c.rgb * .70;
	// Small cards keep their outline: sharpen the coverage by the size of a pixel in the atlas.
	ALPHA = clamp((c.a - .42) / max(fwidth(c.a), .08) + .5, 0., 1.);
	ALPHA_SCISSOR_THRESHOLD = .5;
	ALPHA_ANTIALIASING_EDGE = .35;
	ALPHA_TEXTURE_COORDINATE = UV * vec2(textureSize(people, 0));
	AO = mix(.22, 1., sky_share);
	AO_LIGHT_AFFECT = 0.;
}
