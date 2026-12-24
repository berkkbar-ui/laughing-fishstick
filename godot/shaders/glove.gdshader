shader_type spatial;
// Goalkeepers' gloves. UV2 holds the distance from the wrist (.25 is the wrist, a quarter of a metre per unit) and how
// much a point faces out from the back of the hand.
render_mode diffuse_burley, specular_schlick_ggx;
uniform vec3 colour : source_color = vec3(.1, .6, .4);

void fragment() {
	float along = (UV2.x - .25) * .25, back = 1. - UV2.y;
	vec3 latex = vec3(.80, .81, .78), dark = vec3(.022, .024, .030);
	// Coloured padding with ribs over the back of the hand, pale latex on the palm, a dark strap at the wrist.
	float rib = smoothstep(.35, .5, abs(fract(along / .016) - .5)) * step(.035, along);
	vec3 c = mix(latex, mix(colour, dark, rib * .8), smoothstep(.52, .60, back));
	float strap = 1. - smoothstep(.008, .010, along);
	c = mix(c, dark, strap);
	c = mix(c, colour, strap * step(-.030, along) * step(along, -.018));
	ALBEDO = c;
	ROUGHNESS = mix(.55, .85, smoothstep(.6, .5, back));
	SPECULAR = .3;
}
