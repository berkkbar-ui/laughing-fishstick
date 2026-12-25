shader_type spatial;
// The marker of a shot (see Sight.cs): an ellipse with a line of even width and a dot in the middle, seen through whoever stands in front of it.
render_mode unshaded, depth_test_disabled, cull_disabled, shadows_disabled;

uniform vec3 tint : source_color = vec3(1, .82, .12);
// Half the size of the square and of the ellipse in metres.
uniform vec2 half_size = vec2(1);
uniform vec2 spread = vec2(.5);

void fragment() {
	vec2 at = (UV * 2.0 - 1.0) * half_size;
	// Metres to the ellipse, near enough for a line.
	float r = length(at / spread);
	float away = abs(r - 1.0) * length(at) / max(r, .001);
	float soft = max(fwidth(at.x), .004);
	float line = 1.0 - smoothstep(.028, .028 + soft, away);
	float middle = 1.0 - smoothstep(.05, .05 + soft, length(at));
	ALBEDO = tint;
	ALPHA = max(max(line, middle), .16 * step(r, 1.0));
}
