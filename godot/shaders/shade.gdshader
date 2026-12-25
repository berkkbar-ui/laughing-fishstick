shader_type spatial;
// What a sphere above the grass hides of the sky, see Shade.cs. Custom data: r²h, h², how far it reaches.
render_mode unshaded, blend_mul, depth_draw_never, shadows_disabled, fog_disabled;
varying flat vec3 sphere;
varying vec2 at;

void vertex() {
	sphere = INSTANCE_CUSTOM.xyz;
	at = VERTEX.xz * sphere.z;
}

void fragment() {
	float hidden = sphere.x * pow(sphere.y + dot(at, at), -1.5) - .02;
	ALBEDO = vec3(1. - .8 * clamp(hidden, 0., 1.));
}
