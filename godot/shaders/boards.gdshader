shader_type spatial;
render_mode specular_schlick_ggx;
varying vec3 p;
void vertex() { p = VERTEX; }
void fragment() {
    float a = abs(p.x) > 57.08 && abs(p.z)<37.1 ? p.z : p.x;
    float phase = mod(a - TIME*2.6 - p.y*.65,24.);
    float stripe = step(.52,fract(phase*.7))*step(phase,5.4);
    vec3 col = mix(vec3(.012,.02,.07),vec3(.10,.028,.20),step(12.,phase));
    col = mix(col,vec3(.72,1.,.18),stripe);
    vec2 led = fract(vec2(a, p.y) * vec2(28., 36.));
    float pixel = step(.18, led.x) * step(.18, led.y);
    ALBEDO = col * (.55 + .45 * pixel);
    EMISSION = col * (.35 + .55 * pixel);
    ROUGHNESS = .22;
    SPECULAR = .55;
    METALLIC = .08;
}
