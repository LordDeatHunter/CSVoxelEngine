#version 460 core
// A spell's flare (SpellBeamRenderer; a camera-facing quad from SpellFlare.Build through world-ribbon-vertex.glsl),
// drawn additively (SrcAlpha, One). fUv is 0..1 across the quad, fTint the sRGB with the flare's opacity in alpha.
// Drawn on a coarse texel grid, with no soft falloff, so it sits with the pixel art.
//   uKind 0 (a staff's tip): a mark that turns from a dot through a plus to a ring and back, never a lone white
//     pixel: its heart is a pale tint of the color.
//   uKind 1 (where a held channel lands): a hot heart inside a ring of rays that flicker in and out.
in vec2 fUv;
in vec4 fTint;
in float fDist;

uniform float uTime;
uniform float uGlow;
uniform int uKind;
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

void main() {
    // An odd grid, so one texel is the center
    const float grid = 11.0;
    vec2 texel = floor(fUv * grid) - floor(grid * 0.5);
    float ring = max(abs(texel.x), abs(texel.y));
    float diamond = abs(texel.x) + abs(texel.y);
    bool onAxis = texel.x == 0.0 || texel.y == 0.0;

    vec3 tint = SrgbToLinear(fTint.rgb);
    vec3 pale = mix(tint, vec3(1.0), 0.6);
    vec3 col = tint;
    float level = 0.0;

    if (uKind == 0) {
        // dot -> plus -> ring -> plus, a step every 0.22 s
        int phase = int(mod(floor(uTime / 0.22), 4.0));
        float arm = phase == 0 ? 1.0 : phase == 2 ? 2.0 : 3.0;
        if (diamond <= 1.0) { col = pale * 1.8; level = 1.0; }
        else if (onAxis && ring <= arm) { col = tint * 1.4; level = 0.8; }
        else if (phase == 2 && diamond == 4.0) { col = tint; level = 0.55; }
        else if (diamond <= 3.0) { col = tint * 0.6; level = 0.3; }
    } else {
        float beat = floor(uTime / 0.07);
        // Eight rays, each lit on some beats, reaching a different length
        float ray = onAxis ? (texel.x == 0.0 ? (texel.y > 0.0 ? 0.0 : 1.0) : (texel.x > 0.0 ? 2.0 : 3.0))
                  : abs(texel.x) == abs(texel.y) ? 4.0 + step(0.0, texel.x) + 2.0 * step(0.0, texel.y)
                  : -1.0;
        float reach = ray < 0.0 ? 0.0 : 2.0 + floor(Hash(ray + beat * 7.0) * 4.0);
        if (diamond <= 1.0) { col = pale * 2.4; level = 1.0; }
        else if (diamond <= 2.0) { col = tint * 1.8; level = 0.9; }
        else if (ray >= 0.0 && ring <= reach) { col = tint * 1.3; level = 0.7; }
        else if (diamond <= 4.0) { col = tint * 0.6; level = 0.3; }
    }

    float alpha = fTint.a * level;
    float f = clamp((fDist - uFadeNear) / (uFadeFar - uFadeNear), 0.0, 1.0);
    alpha *= 1.0 - f * f;
    if (alpha < 0.004) discard;
    FragColor = vec4(col, alpha);
    FragGlow = vec4(col * uGlow, alpha * uGlow);
}
