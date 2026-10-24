// Desatura un Control e lo attenua: usato per i personaggi deceduti.
shader_type canvas_item;

uniform float amount : hint_range(0.0, 1.0) = 1.0;
uniform float dim : hint_range(0.0, 1.0) = 0.45;

void fragment() {
    vec4 c = texture(TEXTURE, UV);
    float g = dot(c.rgb, vec3(0.299, 0.587, 0.114));
    c.rgb = mix(c.rgb, vec3(g), amount) * mix(1.0, dim, amount);
    COLOR = c * COLOR;
}
