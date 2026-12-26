shader_type spatial;
// The head of a man, painted from photographs (tools/blender/heads.py): skin that lets light in, and hair, brows and beard that do not.
render_mode diffuse_burley, specular_schlick_ggx, sss_mode_skin;
// His colours, and in the alpha where hair grows.
uniform sampler2D colours : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
// The shape of pores and creases (red and green) and how much a place shines (blue).
uniform sampler2D relief : hint_default_white, filter_linear_mipmap_anisotropic;
// The hair of the picture times this colour.
uniform vec3 dye = vec3(1.);
uniform float grey = 0.;
// How much lighter or darker than in the picture his skin is.
uniform float tan_ = 1.;
// Sweat, 0 to 1.
instance uniform float dirt : instance_index(0) = 0.;

void fragment() {
	vec4 c = texture(colours, UV);
	vec3 r = texture(relief, UV).rgb;
	// The inside of the mouth lies in the lower left corner of the sheet.
	float mouth = step(UV.x, .178) * step(.898, UV.y), hair = c.a * (1. - mouth);
	ALBEDO = c.rgb * mix(tan_, 1., max(hair, mouth)) * mix(vec3(1.), dye, hair) * mix(1., .55, mouth);
	ALBEDO = mix(ALBEDO, vec3(dot(c.rgb, vec3(.5, .8, .5)) + .04), grey * hair);
	NORMAL_MAP = vec3(r.rg, 1.);
	NORMAL_MAP_DEPTH = 1. - .2 * hair;
	// The forehead, the nose and the lips shine more than the cheeks, and more so when he sweats.
	ROUGHNESS = mix(mix(.60 - .14 * r.b - .13 * dirt, .68, hair), .85, mouth);
	SPECULAR = mix(mix(.34 + .14 * r.b, .15, hair), .08, mouth);
	SSS_STRENGTH = .20 * (1. - max(hair, mouth));
	AO = 1. - .75 * mouth;
	AO_LIGHT_AFFECT = .8;
}
