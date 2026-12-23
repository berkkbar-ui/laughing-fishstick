shader_type spatial;
render_mode cull_disabled, depth_prepass_alpha, alpha_to_coverage_and_one, specular_schlick_ggx;
uniform sampler2D strands : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
uniform vec3 tint : source_color = vec3(.08, .05, .03);

void fragment() {
	vec4 s = texture(strands, UV);
	ALBEDO = tint * mix(.35, 1.75, s.r);
	ALPHA = s.a;
	ALPHA_SCISSOR_THRESHOLD = .38;
	ALPHA_ANTIALIASING_EDGE = .3;
	ALPHA_TEXTURE_COORDINATE = UV * vec2(textureSize(strands, 0));
	ROUGHNESS = mix(.62, .42, s.r);
	SPECULAR = .35;
	ANISOTROPY = .55;
	NORMAL = FRONT_FACING ? NORMAL : -NORMAL;
}
