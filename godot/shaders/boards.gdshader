shader_type spatial;
render_mode unshaded;
varying vec3 p;
void vertex() { p = VERTEX; }
void fragment() {
    float a = abs(p.x) > 57.08 && abs(p.z)<37.1 ? p.z : p.x;
    float phase = mod(a - TIME*2.6 - p.y*.65,24.);
    float stripe = step(.52,fract(phase*.7))*step(phase,5.4);
    vec3 col = mix(vec3(.018,.028,.092),vec3(.12,.034,.24),step(12.,phase));
    col = mix(col,vec3(.76,1.,.22),stripe);
    ALBEDO = col*(.8+.2*step(.38,fract(p.y*30.)));
}
