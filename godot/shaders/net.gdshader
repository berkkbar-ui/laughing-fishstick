shader_type spatial;
render_mode cull_disabled;
uniform vec3 impact;
uniform float age = 3.;
void vertex() {
    float d = length(VERTEX.yz-impact.yz);
    float t = age - d*.062;
    float fade = smoothstep(52.55,54.3,abs(VERTEX.x))*smoothstep(0.,.3,VERTEX.y);
    if(t>0. && t<2. && VERTEX.x*impact.x>0.) {
        VERTEX.x += sign(impact.x)*fade*.85*sin(22.*t)*exp(-3.2*t-.52*d);
    }
}
void fragment() {
    ALBEDO = vec3(.82,.9,.98);
}
