#version 460 core
// The light of a battle tower's end (TowerBeamRenderer; quads from TowerBeam through world-ribbon-vertex.glsl), drawn
// additively (SrcAlpha, One) on a coarse texel grid, with no soft falloff, so it sits with the pixel art. fTint is the
// sRGB with the strength in alpha; fLayer says what a quad is (TowerBeam.Kind*):
//   0 the beam: fUv.x runs up it in blocks from the altar, fUv.y 0..1 across. A white-hot core, a colored body with
//     bright bands racing up it and an outer veil torn into tongues.
//   1 a flare, 0..1 across: a hot heart in a stepped disc with long rays that flicker, at the altar and at the hit.
//   2, 3, 4 a mote of light on its way to the altar: a dot, a plus, a ring.
in vec2 fUv;
in vec4 fTint;
in float fDist;
flat in uint fLayer;

uniform float uTime;
uniform float uTexels;
uniform float uRows;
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

vec4 Beam(vec3 tint) {
    float row = floor(fUv.y * uRows);
    float side = (row + 0.5) / uRows * 2.0 - 1.0;
    float across = abs(side);
    float cell = floor(fUv.x * uTexels);
    float edge = step(0.0, side) * 37.0;
    float reach = 0.5 + 0.5 * max(Tongue(cell * 0.31 + edge, uTime * 26.0), Tongue(cell * 0.13 + edge + 11.0, uTime * 11.0));
    if (across > reach) return vec4(0.0);
    // Bands of light wound round the beam, racing up it
    float band = step(0.55, sin(cell * 0.16 - uTime * 24.0 + side * 2.2));
    if (across < 0.2) return vec4(mix(tint, vec3(1.0), 0.8) * 2.4, 1.0);
    if (across < 0.48) return vec4(tint * (1.3 + 0.9 * band), 0.85);
    return vec4(tint * (0.6 + 0.5 * band), 0.45);
}

vec4 Flare(vec3 tint) {
    const float grid = 41.0;
    vec2 texel = floor(fUv * grid) - floor(grid * 0.5);
    float r = length(texel) / (grid * 0.5);
    float beat = floor(uTime / 0.06);
    bool onAxis = texel.x == 0.0 || texel.y == 0.0;
    bool diagonal = abs(texel.x) == abs(texel.y);
    float ray = onAxis ? (texel.x == 0.0 ? 0.0 : 2.0) + step(0.0, texel.x + texel.y)
              : diagonal ? 4.0 + step(0.0, texel.x) + 2.0 * step(0.0, texel.y) : -1.0;
    float reach = ray < 0.0 ? 0.0 : (onAxis ? 0.7 : 0.45) + 0.3 * Hash(ray + beat * 7.0);
    if (r < 0.13) return vec4(mix(tint, vec3(1.0), 0.75) * 2.4, 1.0);
    if (r < 0.22) return vec4(tint * 1.9, 0.9);
    if (r < reach) return vec4(tint * 1.3, 0.7 * (1.0 - r));
    // The disc round it, in four steps
    float disc = floor(4.0 * (1.0 - r)) / 4.0;
    return vec4(tint * 0.8, max(disc, 0.0) * 0.4);
}

vec4 Mote(vec3 tint, uint frame) {
    vec2 texel = abs(floor(fUv * 7.0) - 3.0);
    float ring = texel.x + texel.y;
    vec3 pale = mix(tint, vec3(1.0), 0.12);
    if (frame == 2u) return ring <= 1.0 ? vec4(pale, 1.0) : vec4(0.0);
    if (frame == 3u) return min(texel.x, texel.y) == 0.0 && ring <= 2.0 ? vec4(ring == 0.0 ? pale * 1.1 : tint * 0.8, 1.0) : vec4(0.0);
    return ring == 3.0 ? vec4(tint, 0.8) : vec4(0.0);
}

void main() {
    vec3 tint = SrgbToLinear(fTint.rgb);
    vec4 light = fLayer == 0u ? Beam(tint) : fLayer == 1u ? Flare(tint) : Mote(tint, fLayer);
    float f = clamp((fDist - uFadeNear) / (uFadeFar - uFadeNear), 0.0, 1.0);
    float alpha = fTint.a * light.a * (1.0 - f * f);
    if (alpha < 0.004) discard;
    FragColor = vec4(light.rgb, alpha);
    FragGlow = vec4(light.rgb * 0.7, alpha);
}
