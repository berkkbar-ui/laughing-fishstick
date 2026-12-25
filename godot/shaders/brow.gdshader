shader_type spatial;
// Eyebrows and lashes. The lashes have a U above 2 and a picture of their own in the lowest row.
render_mode cull_disabled, blend_mix, depth_draw_never, specular_disabled, shadows_disabled;
uniform sampler2D sheet : hint_default_black, filter_linear_mipmap_anisotropic, repeat_disable;
uniform vec3 tint : source_color = vec3(.05, .03, .02);

void fragment() {
	bool lash = UV.x > 1.5;
	vec2 at = lash ? vec2(0., 2. / 3.) + vec2(UV.x - 2., UV.y) * vec2(.25, 1. / 3.) : UV;
	ALBEDO = lash ? vec3(.012, .009, .008) : tint;
	// Between the painted hairs lie finer ones: a blurred copy of the picture stands for them.
	float hairs = texture(sheet, at).r, soft = textureLod(sheet, at, 2.6).r;
	ALPHA = lash ? hairs * .8 : clamp(max(hairs * 1.7, smoothstep(.05, .38, soft) * .92), 0., 1.);
	ROUGHNESS = .8;
}
