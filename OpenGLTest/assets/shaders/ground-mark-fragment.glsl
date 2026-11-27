#version 460 core
// A boss's ground telegraph (vertices from world-ribbon-vertex.glsl: x along the mark from its origin, y across, 0.5
// throughout a whole disc or ring), alpha-blended over the ground: a faint wash over the whole mark, a solid fill growing from
// the mark's origin to its far edge as the wind-up runs out (fTint.a, GroundMark.Fill01), a bright leading edge on that
// fill and a rim round the outside, all pulsing gently so the eye catches it. fTint.rgb is the sRGB tint.
in vec2 fUv;
in vec4 fTint;
in float fDist;

uniform float uTime;
uniform float uWash;
uniform float uFill;
uniform float uRim;
uniform float uRimWidth;
uniform float uFadeNear;
uniform float uFadeFar;

out vec4 FragColor;

// Twin of ColorSpace.SrgbToLinear
vec3 SrgbToLinear(vec3 c) {
    return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

void main() {
    float along = fUv.x;
    float across = fUv.y;
    float fill = fTint.a;

    float edge = min(1.0 - along, min(across, 1.0 - across));
    float rim = 1.0 - smoothstep(0.0, uRimWidth, edge);
    float filled = 1.0 - step(fill, along);
    float front = fill > 0.001 && fill < 0.999 ? exp(-pow((along - fill) / 0.035, 2.0)) : 0.0;
    float pulse = 0.85 + 0.15 * sin(uTime * 9.0);

    float alpha = (uWash + uFill * filled + uRim * rim + 0.5 * front) * pulse;
    float f = clamp((fDist - uFadeNear) / (uFadeFar - uFadeNear), 0.0, 1.0);
    alpha *= 1.0 - f * f;
    if (alpha < 0.004) discard;

    vec3 col = SrgbToLinear(fTint.rgb) * (1.0 + 0.8 * rim + front);
    FragColor = vec4(col, clamp(alpha, 0.0, 0.85));
}
