#version 460 core
// Falling rain, snow and blown dust (PrecipitationRenderer): a rain streak fades toward its ends and its sides, a
// snowflake or dust mote is a soft round dot. The color is the form's, already lit by the sky on the CPU (linear),
// and the alpha its strength times the vertex fade.
in vec2 fUv;
in float fFade;
out vec4 FragColor;

uniform vec4 uColor;          // rgb linear, a the form's opacity
uniform int uStreak;

void main() {
    vec2 p = fUv * 2.0 - 1.0;
    float shape = uStreak == 1
        ? (1.0 - p.x * p.x) * (1.0 - smoothstep(0.2, 1.0, abs(p.y)))
        : 1.0 - smoothstep(0.35, 1.0, length(p));
    float a = uColor.a * shape * fFade;
    if (a <= 0.003) discard;
    FragColor = vec4(uColor.rgb, a);
}
