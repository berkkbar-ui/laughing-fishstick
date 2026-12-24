shader_type spatial;
// LED boards and the light ribbon: eight adverts, shown in turn or running past. UV.x is metres along the board.
render_mode specular_schlick_ggx;
uniform sampler2D adverts : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float height = .92;
// Metres one advert covers, and seconds it is held; 0 lets the adverts run past.
uniform float span = 16.;
uniform float hold = 9.;
// Brightness: turned down as it gets dark.
uniform float glare = .7;
uniform vec3 wash : source_color = vec3(.05, .12, .5);

vec3 advert(float strip, vec2 at, vec2 dx, vec2 dy) {
	return textureGrad(adverts, vec2(at.x, (strip + clamp(at.y, .02, .98)) / 8.), dx, dy).rgb;
}

void fragment() {
	vec2 at = vec2(UV.x / span, fract(UV.y));
	// Gradients of the unbroken coordinates keep the joins between adverts sharp.
	vec2 even = vec2(UV.x / span, UV.y / 8.), dx = dFdx(even), dy = dFdy(even);
	vec3 c;
	if (hold > 0.) {
		// A wipe runs along the board between two adverts.
		float turn = TIME / hold, page = floor(turn);
		float wipe = smoothstep(.93, 1., fract(turn));
		c = mix(advert(mod(page * 3., 8.), at, dx, dy), advert(mod(page * 3. + 3., 8.), at, dx, dy), step(fract(at.x), wipe));
	} else {
		// The ribbon hangs facing the pitch, so it is laid out from right to left.
		float x = TIME * .035 - at.x;
		c = mix(wash * .8, advert(mod(floor(x), 8.), vec2(fract(x), at.y), dx, dy), .65);
	}
	vec2 lamp = fract(vec2(UV.x, UV.y * height) * 62.) - .5;
	float near = 1. - clamp(length(fwidth(UV * vec2(62., 62.))) * 1.2, 0., 1.);
	c *= mix(1., 1.5 * smoothstep(.52, .25, length(lamp)), near);
	ALBEDO = vec3(.02);
	EMISSION = c * glare;
	ROUGHNESS = .35;
	SPECULAR = .4;
}
