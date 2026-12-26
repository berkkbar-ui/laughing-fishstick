shader_type spatial;
// Bare arms, legs and hands in the colour of the man's face.
render_mode diffuse_burley, specular_schlick_ggx, sss_mode_skin;
// What is lighter than the rest (red), redder (green), and the pale palms (blue), half as large as it is: see limbs in tools/blender/textures.py.
uniform sampler2D limbs : hint_default_white, filter_linear_mipmap_anisotropic;
// The sheet of his head, which keeps the colour of his skin in its lower right corner.
uniform sampler2D colours : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
uniform float tan_ = 1.;
// Long sleeves and trousers instead of bare limbs, for the people beside the pitch.
uniform bool suited = false;
uniform vec3 suit : source_color = vec3(.1);
// Sweat, 0 to 1.
instance uniform float dirt : instance_index(0) = 0.;

// Where the sheet shows neither hands nor feet.
bool clothed(vec2 uv) { return suited && (uv.x < .635 && uv.y < .865 || uv.y < .20); }

void vertex() {
	// Trousers are wider than sleeves. The legs lie in this box of the sheet.
	bool leg = abs(UV.x - .38) < .26 && abs(UV.y - .69) < .09;
	if (clothed(UV)) VERTEX += NORMAL * (leg ? .025 : .016);
}

void fragment() {
	vec3 sheet = texture(limbs, UV).rgb;
	vec3 tone = textureLod(colours, vec2(.977, .967), 3.).rgb * tan_;
	// Palms and soles stay pale on dark men.
	float dark = smoothstep(.30, .06, tone.r);
	vec3 skin = mix(tone, vec3(.46, .27, .19), .7 * dark * sheet.b) * sheet.r * 2.;
	skin.r *= mix(1., sheet.g * 2., .5);
	bool cloth = clothed(UV);
	ALBEDO = cloth ? suit : skin;
	ROUGHNESS = cloth ? .85 : .56 - .12 * dirt;
	SPECULAR = cloth ? .2 : .36;
	SSS_STRENGTH = cloth ? 0. : .18;
}
