shader_type spatial;
// Hair: cards with bundles of strands (tools/blender/hair.py). COLOR.r is how much light gets down to a place, .g a number for each bundle,
// .b how softly it begins: at the hairline and on the sides.
render_mode cull_disabled, alpha_to_coverage;
// How light a strand is (red), how deep it lies in its bundle (green), how far it is from the root (blue), and where there is any.
uniform sampler2D strands : hint_default_white, filter_linear_mipmap_anisotropic;
// The sheet of his head, which keeps the colour of his hair beside that of his skin in the lower right corner.
uniform sampler2D colours : source_color, hint_default_white, filter_linear_mipmap;
uniform vec3 dye = vec3(1.);
uniform float grey = 0.;
// Which way the strands run, and the colour of this man's hair.
varying vec3 along;
varying flat vec3 tint;

void vertex() {
	along = (VIEW_MATRIX * vec4(MODEL_NORMAL_MATRIX * BINORMAL, 0.)).xyz;
	tint = textureLod(colours, vec2(.930, .967), 3.).rgb * dye;
	tint = mix(tint, vec3(dot(tint, vec3(.5, .8, .5)) + .04), grey);
}

void fragment() {
	vec4 c = texture(strands, UV);
	// Seen from afar thin strands melt into each other, and all but the thickest would fall under the threshold. Near the scalp they come out one by one.
	float far = max(textureQueryLod(strands, UV).x, 0.);
	ALPHA = clamp(c.a * (1. + .45 * far), 0., 1.) * smoothstep(0., mix(.16, .55, COLOR.b), c.b + .25 * (c.r - .6));
	ALPHA_SCISSOR_THRESHOLD = .35;
	ALPHA_ANTIALIASING_EDGE = .3;
	ALPHA_TEXTURE_COORDINATE = UV * vec2(textureSize(strands, 0));
	// Roots are darker than tips, and no two bundles are quite alike.
	ALBEDO = tint * (.38 + 1.15 * c.r) * mix(.92, 1.10, COLOR.g) * mix(.80, 1.10, c.b);
	AO = COLOR.r * mix(.55, 1., c.g);
	AO_LIGHT_AFFECT = .75;
	ROUGHNESS = .6;
	SPECULAR = .25;
	// The normals are those of the round head, whichever side of a card is seen.
	NORMAL = normalize(FRONT_FACING ? NORMAL : -NORMAL);
}

// A hair is a thin cylinder: it is lit from all sides across and shines in a band around the head (Kajiya and Kay 1989), once in the colour of the light and
// a little further from the root in its own (Marschner 2003).
void light() {
	vec3 hair = normalize(along), middle = normalize(LIGHT + VIEW);
	float facing = clamp(dot(NORMAL, LIGHT) * .70 + .30, 0., 1.), across = sqrt(max(1. - pow(dot(hair, LIGHT), 2.), 0.));
	DIFFUSE_LIGHT += facing * mix(.55, 1., across) * ATTENUATION * LIGHT_COLOR / PI;
	float first = dot(normalize(hair + NORMAL * .10), middle), second = dot(normalize(hair - NORMAL * .16), middle);
	float white = pow(max(1. - first * first, 0.), 55.) * .022, own = pow(max(1. - second * second, 0.), 14.);
	SPECULAR_LIGHT += (vec3(white) + ALBEDO * own * .45) * facing * facing * ATTENUATION * LIGHT_COLOR;
}
