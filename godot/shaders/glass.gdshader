shader_type spatial;
// The glazed boxes between the tiers: dark glass, with warm light in some of the rooms. UV is in metres.
render_mode specular_schlick_ggx;

float hash(float n) { return fract(sin(n * 12.9898) * 43758.5453); }

void fragment() {
	float room = floor(UV.x / 4.2), x = fract(UV.x / 4.2);
	float lit = step(.55, hash(room)) * smoothstep(.02, .05, x) * smoothstep(.98, .95, x);
	vec3 warm = mix(vec3(1., .72, .42), vec3(.85, .92, 1.), step(.75, hash(room + 7.)));
	ALBEDO = vec3(.018, .024, .030);
	ROUGHNESS = .06;
	METALLIC = .35;
	SPECULAR = .9;
	EMISSION = warm * lit * (.03 + .10 * hash(room + 3.));
	AO = mix(.35, 1., COLOR.r);
}
