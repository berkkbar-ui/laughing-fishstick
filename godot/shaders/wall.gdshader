shader_type spatial;
render_mode unshaded, shadows_disabled, fog_disabled, cull_disabled;
// The wall of the studio: a half for each club, in its dark colour, with its shirt's colour glowing behind whoever stands there.
#include "sash.gdshaderinc"
uniform vec3 shirt[2] : source_color;
uniform vec3 trim[2] : source_color;
uniform vec3 second[2] : source_color;
uniform vec3 ink : source_color;
// How much of each half is lit. The place of somebody who has not come yet is dark.
uniform vec2 lit = vec2(1.);

void vertex() {
	// As far away as can be.
	POSITION = vec4(VERTEX.xy * 2., 1e-6, 1.);
}

void fragment() {
	vec2 p = SCREEN_UV * vec2(1600., 900.);
	float x = across(p) - 800. + sin(TIME * .23) * 6.;
	int side = x < 0. ? 0 : 1;
	float s = abs(x), on = lit[side];
	vec3 c = mix(ink, trim[side], .5 * on);
	vec2 from = (p - vec2(side == 0 ? 600. : 1000., 380.)) / vec2(420., 520.);
	c = mix(c, shirt[side], .62 * on * exp(-dot(from, from) * 1.6));
	c = mix(c, mix(ink, shirt[side], .7), band(s, 390., 520.) * on * .8);
	c = mix(c, second[side], band(s, 540., 548.) * on * .7);
	c = mix(c, ink, band(s, -1., 7.));
	ALBEDO = c + grain(p);
}
