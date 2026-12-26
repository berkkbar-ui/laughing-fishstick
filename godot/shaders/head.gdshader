shader_type spatial;
// The head of a man, painted from photographs (tools/blender/heads.py): skin that lets light in, and hair, brows and beard that do not.
render_mode diffuse_burley, specular_schlick_ggx, sss_mode_skin;
// His colours, and in the alpha where hair grows.
uniform sampler2D colours : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
// The shape of pores and creases (red and green) and how much a place shines (blue).
uniform sampler2D relief : hint_default_white, filter_linear_mipmap_anisotropic;
// Pores and fine lines, which repeat every two and a half centimetres (tools/blender/skins.py): their slope, and how deep a place lies (blue).
uniform sampler2D pores : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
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
	vec3 p = texture(pores, UV * vec2(16., 12.)).rgb;
	float hair = c.a, skin = 1. - hair;
	ALBEDO = c.rgb * mix(tan_, 1., hair) * mix(vec3(1.), dye, hair);
	ALBEDO = mix(ALBEDO, vec3(dot(c.rgb, vec3(.5, .8, .5)) + .04), grey * hair);
	ALBEDO *= mix(1., .80 + .20 * p.b, skin);
	NORMAL_MAP = vec3(r.rg + (p.rg - .5) * .55 * skin, 1.);
	NORMAL_MAP_DEPTH = 1. - .4 * hair;
	// Skin shines twice: broadly, and through a thin film of oil more sharply, on the forehead, the nose and the lips most and more so when he sweats. No light gets into pores.
	ROUGHNESS = mix(.60 - .20 * r.b - .12 * dirt, .85, hair);
	// Nor out of nostrils and ears.
	float open = smoothstep(0., .14, r.b);
	SPECULAR = mix((.36 + .22 * r.b) * p.b * open, .10, hair);
	CLEARCOAT = skin * (.02 + .16 * r.b * r.b + .25 * dirt) * p.b * open;
	CLEARCOAT_ROUGHNESS = .50 - .12 * dirt;
	AO = mix(.15, 1., open);
	AO_LIGHT_AFFECT = 1.;
	SSS_STRENGTH = .17 * skin;
}
