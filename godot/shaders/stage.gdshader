shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;
// The floor of the studio: dark and smooth, with the colour of each half on it, and lost in the dark further away.
uniform vec3 shirt[2] : source_color;
uniform vec3 ink : source_color;
uniform vec2 lit = vec2(1.);
varying vec2 at;

void vertex() {
	at = VERTEX.xz;
}

void fragment() {
	float side = smoothstep(-.25, .25, at.x);
	ALBEDO = mix(ink, mix(shirt[0] * lit.x, shirt[1] * lit.y, side), .35);
	ROUGHNESS = .42;
	SPECULAR = .4;
	ALPHA = smoothstep(3.4, .9, length(at * vec2(.8, 1.)));
}
