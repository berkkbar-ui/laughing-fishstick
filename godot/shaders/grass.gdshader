shader_type spatial;
render_mode specular_schlick_ggx, diffuse_burley;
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
    float closeup = 1. - smoothstep(.015,.09,length(fwidth(p)));
    float blade = mix(.5,grain(floor(p*vec2(220.,72.))),closeup);
    float fibre = mix(.5,grain(floor(p*vec2(140.,48.))),closeup);
    float clump = grain(floor(p*vec2(5.2,8.4)));
    float band = step(1.,mod((p.x+52.5)/5.25,2.));
    float wear = length(vec2((abs(p.x)-50.4)*.84,p.y*.45));
    float worn = (1.-smoothstep(.25,4.,wear + (clump-.5)*1.9))*.7;
    vec3 turf = mix(vec3(.022,.142,.044),vec3(.038,.198,.066),band);
    float crosscut=step(.5,fract((p.y+.025*sin(p.x))/9.));
    turf*=.94+.08*crosscut+.07*(grain(floor(p*vec2(.9,5.)))-.5);
    worn+=.23*(1.-smoothstep(.2,3.,length(p)+clump));
    worn+=.17*(1.-smoothstep(.3,2.,abs(abs(p.y)-33.)+clump));
    turf = mix(turf,vec3(.22,.16,.06),worn);
    float shadow = 0.;
    for (int i=0; i<23; i++){
        vec2 gap = (p-contacts[i].xz) * (i==22 ? vec2(4.7) : vec2(1.56,2.1));
        shadow = max(shadow,(1.-smoothstep(0.,1.,dot(gap,gap)))*.62/(1.+contacts[i].y*2.));
    }
    vec3 c = turf*(.78+.14*fibre+.10*blade+.12*clump+.05*grain(floor(p*1.8)))*(1.-shadow);
    ALBEDO = c;
    ROUGHNESS = .58+.28*fibre+.08*blade;
    SPECULAR = .28;
    NORMAL = normalize(vec3((blade-.5)*.18*closeup, 1., (fibre-.5)*.14*closeup));
}
