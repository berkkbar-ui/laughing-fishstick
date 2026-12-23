shader_type spatial;
uniform sampler2D iris : source_color, filter_linear_mipmap_anisotropic;
uniform float shift = 0.;

void fragment() {
	// The lids shade the upper part of the eyeball.
	ALBEDO = texture(iris, vec2(shift + UV.x * .25, UV.y)).rgb * .82;
	ROUGHNESS = .08;
	SPECULAR = .6;
	CLEARCOAT = 1.;
	CLEARCOAT_ROUGHNESS = .03;
}
