shader_type spatial;
render_mode cull_disabled, blend_mix, depth_draw_never, specular_disabled, shadows_disabled;
uniform sampler2D sheet : hint_default_black, filter_linear_mipmap_anisotropic, repeat_disable;
uniform vec4 cell = vec4(0., 0., 1., 1.);
uniform vec3 tint : source_color = vec3(.05, .03, .02);

void fragment() {
	ALBEDO = tint;
	ALPHA = clamp(texture(sheet, cell.xy + UV * cell.zw).r * 1.25, 0., 1.);
	ROUGHNESS = .8;
}
