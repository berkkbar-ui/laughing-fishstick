shader_type spatial;
// Corner flags in a light wind. UV.x runs from the pole to the free edge.
render_mode cull_disabled;

void vertex() {
	float phase = NODE_POSITION_WORLD.x + VERTEX.x * .7 + VERTEX.z;
	VERTEX.z += sin(TIME * 7. + UV.x * 5. + phase) * .055 * UV.x;
	VERTEX.y -= .05 * UV.x * UV.x + sin(TIME * 4.3 + phase) * .015 * UV.x;
}

void fragment() {
	ALBEDO = mix(vec3(.90, .52, .02), vec3(.78, .06, .05), step(.5, fract(floor(UV.x * 2.) * .5 + floor(UV.y * 2.) * .5) * 2.));
	ROUGHNESS = .8;
	BACKLIGHT = ALBEDO * .5;
}
