shader_type spatial;
render_mode cull_disabled, depth_draw_opaque, specular_schlick_ggx;
uniform vec3 impact;
uniform float age = 3.;
varying vec3 world;
void vertex() {
    world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float d = length(VERTEX.yz-impact.yz);
    float t = age - d*.062;
    float fade = smoothstep(52.55,54.3,abs(VERTEX.x))*smoothstep(0.,.3,VERTEX.y);
    if(t>0. && t<2. && VERTEX.x*impact.x>0.) {
        VERTEX.x += sign(impact.x)*fade*.85*sin(22.*t)*exp(-3.2*t-.52*d);
    }
}
void fragment() {
    vec2 uv = abs(world.x) > 53.9 ? world.yz : vec2(world.x, world.z > 2.2 ? world.y : world.y);
    if (abs(world.z) > 3.5) uv = vec2(world.x, world.y);
    vec2 cell = abs(fract(uv * 22.0) - .5);
    float cord = min(cell.x, cell.y);
    float mesh = 1.0 - smoothstep(.028, .058, cord);
    if (mesh < .16) discard;
    float knot = 1.0 - smoothstep(.0, .08, length(cell));
    ALBEDO = mix(vec3(.78, .86, .94), vec3(.94, .97, 1.), knot);
    ROUGHNESS = .34;
    SPECULAR = .48;
    RIM = .18;
}
