shader_type spatial;
// Loose hair: cards with a picture of strands over the painted scalp (tools/blender/heads.py).
render_mode cull_disabled, alpha_to_coverage, diffuse_burley, specular_schlick_ggx;
uniform sampler2D colours : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
uniform vec3 dye = vec3(1.);
uniform float grey = 0.;

void fragment() {
	vec4 c = texture(colours, UV);
	ALPHA = c.a;
	ALPHA_SCISSOR_THRESHOLD = .40;
	ALPHA_ANTIALIASING_EDGE = .3;
	ALPHA_TEXTURE_COORDINATE = UV * vec2(textureSize(colours, 0));
	ALBEDO = mix(c.rgb * dye, vec3(dot(c.rgb, vec3(.5, .8, .5)) + .04), grey);
	ROUGHNESS = .85;
	SPECULAR = .06;
	// The normals are those of the round head, whichever side of a card is seen.
	NORMAL = normalize(FRONT_FACING ? NORMAL : -NORMAL);
	BACKLIGHT = c.rgb * dye * .2;
}
