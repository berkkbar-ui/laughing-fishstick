shader_type spatial;
// Match-kit fabric: tonal hoops / stripes / sash in object space plus a fine weave and a soft sheen.
uniform vec3 base_color : source_color = vec3(.1, .3, .8);
uniform vec3 accent_color : source_color = vec3(.05, .2, .6);
uniform int pattern = 0;
varying vec3 local_pos;
void vertex() { local_pos = VERTEX; }
float weave(vec2 p) { return .5 + .5 * sin(p.x * 520.) * sin(p.y * 520.); }
void fragment() {
    float mask = 0.;
    if (pattern == 1) mask = step(.5, fract(local_pos.y * 8.5));
    else if (pattern == 2) mask = step(.5, fract(local_pos.x * 11. + .5));
    else if (pattern == 3) mask = smoothstep(-.04, .04, local_pos.y * .9 - local_pos.x * .7 - .02) * (1. - smoothstep(.1, .18, local_pos.y * .9 - local_pos.x * .7));
    vec3 c = mix(base_color, accent_color, mask);
    c *= .93 + .07 * weave(UV * vec2(1.8, .85));
    ALBEDO = c;
    ROUGHNESS = .62;
    SPECULAR = .42;
    RIM = .22;
    RIM_TINT = .55;
    METALLIC = .02;
}
