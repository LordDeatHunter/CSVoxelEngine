#version 460 core
// A spell beam's laser (SpellBeamRenderer; vertices from world-ribbon-vertex.glsl via SpellBeamRibbon), drawn
// additively (SrcAlpha, One). fUv.x runs along the beam in blocks from its start, fUv.y 0..1 across it; fTint is the
// element's sRGB with the beam's strength in alpha. Three layers, cut in texel steps so it sits with the pixel art: a
// white-hot core down the middle, a steady colored body round it, and an outer layer of ragged tongues that stream
// away from the staff (uTime). uGlow (the element's, 0..1) is the share of it written to the glow buffer the bloom
// blurs, so a fire beam blooms and a nature beam does not.
in vec2 fUv;
in vec4 fTint;
in float fDist;

uniform float uTime;
uniform float uGlow;
uniform float uCoreWidth;
uniform float uTexels;
uniform float uFadeNear;
uniform float uFadeFar;

out vec4 FragColor;
// The glow buffer the bloom blurs (RenderTargets.GlowTex)
layout (location = 1) out vec4 FragGlow;

// Twin of ColorSpace.SrgbToLinear
vec3 SrgbToLinear(vec3 c) {
    return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

float Hash(float n) {
    return fract(sin(n * 127.1) * 43758.5453);
}

// A stepped 0..1 value per texel along the beam, eased between whole steps of the stream so it flows, not flickers
float Tongue(float cell, float stream) {
    float at = cell - stream;
    float whole = floor(at);
    return mix(Hash(whole), Hash(whole + 1.0), smoothstep(0.0, 1.0, at - whole));
}

void main() {
    // Rows across the ribbon and texels along it, both snapped
    const float rows = 9.0;
    float row = floor(fUv.y * rows);
    float across = abs((row + 0.5) / rows * 2.0 - 1.0);
    float cell = floor(fUv.x * uTexels);

    // The outer layer: two streams of tongues at different speeds, the upper and lower edge out of step
    float side = step(0.5, fUv.y) * 37.0;
    float reach = 0.55 + 0.45 * max(Tongue(cell * 0.5 + side, uTime * 22.0), Tongue(cell * 0.23 + side + 11.0, uTime * 9.0));

    float core = step(across, uCoreWidth);
    float body = step(across, 0.5);
    float outer = step(across, reach);
    if (outer < 0.5) discard;

    vec3 tint = SrgbToLinear(fTint.rgb);
    vec3 col = core > 0.5 ? mix(tint, vec3(1.0), 0.85) * 2.6
             : body > 0.5 ? tint * 1.7
             : tint * 0.75;
    float alpha = fTint.a * (core > 0.5 ? 1.0 : body > 0.5 ? 0.85 : 0.5);

    float f = clamp((fDist - uFadeNear) / (uFadeFar - uFadeNear), 0.0, 1.0);
    alpha *= 1.0 - f * f;
    if (alpha < 0.004) discard;
    FragColor = vec4(col, alpha);
    FragGlow = vec4(col * uGlow, alpha * uGlow);
}
