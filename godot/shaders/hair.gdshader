shader_type spatial;
// Hair cards: strands shade each other, only their crests shine, and the ends thin out.
render_mode cull_disabled, depth_prepass_alpha, alpha_to_coverage_and_one, diffuse_burley, specular_schlick_ggx;
uniform sampler2D strands : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
uniform vec3 tint : source_color = vec3(.08, .05, .03);

void fragment() {
	vec4 s = texture(strands, UV);
	vec2 texel = 1.5 / vec2(textureSize(strands, 0));
	vec2 slope = vec2(texture(strands, UV + vec2(texel.x, 0.)).r, texture(strands, UV + vec2(0., texel.y)).r) - s.r;
	// Dark hair shows its strands by contrast, fair hair is even.
	float fair = smoothstep(.02, .16, dot(tint, vec3(.33)));
	ALBEDO = tint * mix(mix(.45, .62, fair), mix(2.1, 1.2, fair), s.r);
	ALPHA = s.a;
	ALPHA_SCISSOR_THRESHOLD = .42;
	ALPHA_ANTIALIASING_EDGE = .3;
	ALPHA_TEXTURE_COORDINATE = UV * vec2(textureSize(strands, 0));
	ROUGHNESS = mix(.85, .58, s.r);
	SPECULAR = mix(.28, .14, fair) * s.r;
	NORMAL = FRONT_FACING ? NORMAL : -NORMAL;
	NORMAL_MAP = vec3(clamp(.5 - slope * mix(1.6, .5, fair), 0., 1.), 1.);
	BACKLIGHT = tint * .25;
}
