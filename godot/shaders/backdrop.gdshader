shader_type canvas_item;
// Behind the menus: the sash of the player's club across a dark cloth. open is 1 on the first page and 0 on the others, where the sash draws back
// to the right edge and into the dark, so that everything on it can be read.
#include "sash.gdshaderinc"
uniform vec3 shirt : source_color;
uniform vec3 trim : source_color;
uniform vec3 second : source_color;
uniform vec3 ink : source_color;
uniform float open = 1.;

void fragment() {
	vec2 p = UV * vec2(1600., 900.);
	float x = across(p) - (1. - open) * 460., sway = sin(TIME * .23) * 10.;
	vec3 c = mix(ink, mix(ink, trim, .55), smoothstep(0., 1500., p.x + p.y * .4));
	float light = mix(.10, .74 + .34 * smoothstep(900., 0., p.y), open), at = 880. + sway;
	c = mix(c, trim * mix(.45, .8, open), band(x, at - 120. + sway * .6, 4000.));
	float cloth = band(x, at, at + 560.);
	c = mix(c, mix(ink, shirt, light), cloth);
	c = mix(c, mix(ink, second, light), band(x, 1470. + sway * .6, 1494. + sway * .6));
	c = mix(c, mix(ink, second, light * .85), band(x, 1514. + sway * .6, 1522. + sway * .6));
	// The weave, and a sheen that passes over it now and then.
	c *= 1. + cloth * .035 * (step(.5, fract((p.x + p.y) / 9.)) - .5);
	float sheen = (p.x - p.y * .5 - mod(TIME * 260., 5200.) + 500.) / 120.;
	c += cloth * .08 * open * exp(-sheen * sheen);
	COLOR = vec4(c + grain(p), 1.);
}
