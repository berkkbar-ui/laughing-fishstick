shader_type spatial;
render_mode specular_disabled;
uniform vec3 contacts[23];
varying vec2 metre;
void vertex() {
    metre = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}
float grain(vec2 xy) {
    vec3 p = fract(xy.xyx * vec3(.1031,.1030,.0973));
    p += dot(p,p.yzx+33.33);
    return fract((p.x+p.y)*p.z);
}
void fragment() {
    vec2 p = metre;
    float closeup = 1. - smoothstep(.025,.14,length(fwidth(p)));
    float fibre = mix(.5,grain(floor(p*vec2(102.,36.))),closeup);
    float clump = grain(floor(p*vec2(6.,9.)));
    float band = step(1.,mod((p.x+52.5)/5.25,2.));
    float wear = length(vec2((abs(p.x)-50.4)*.84,p.y*.45));
    float worn = (1.-smoothstep(.25,4.,wear + (clump-.5)*1.9))*.7;
    vec3 turf = mix(vec3(.040,.135,.053),vec3(.046,.164,.065),band);
    turf = mix(turf,vec3(.20,.181,.062),worn);
    float shadow = 0.;
    for (int i=0; i<23; i++){
        vec2 gap = (p-contacts[i].xz) * (i==22 ? vec2(4.7) : vec2(1.56,2.1));
        shadow = max(shadow,(1.-smoothstep(0.,1.,dot(gap,gap)))*.62/(1.+contacts[i].y*2.));
    }
    vec3 c = turf*(.85+.16*fibre+.10*clump+.04*grain(floor(p*1.8)))*(1.-shadow);
    ALBEDO = OUTPUT_IS_SRGB ? pow(c,vec3(.68)) : c;
    ROUGHNESS = .73+.27*fibre;
}
