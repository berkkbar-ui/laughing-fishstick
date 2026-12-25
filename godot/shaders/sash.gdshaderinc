// What the pictures behind the menus have in common: slanted bands like the sash on a shirt, on a picture of 1600 x 900 units.
const float LEAN = .36;

// How far a point is to the right, measured along the slant.
float across(vec2 p) {
	return p.x + (p.y - 450.) * LEAN;
}

// 1 between two edges, softened over a pixel or so.
float band(float x, float from, float to) {
	return smoothstep(from - .9, from + .9, x) - smoothstep(to - .9, to + .9, x);
}

// Fine noise, without which dark gradients show steps.
float grain(vec2 p) {
	return (fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453) - .5) / 170.;
}
