#version 460 core
// A spell beam's laser (SpellBeamRenderer; vertices from world-ribbon-vertex.glsl via SpellBeamRibbon), drawn
// additively (SrcAlpha, One). fUv.x runs along the beam in flicker wavelengths, fUv.y 0..1 across it; fTint is the
// element's sRGB with the beam's fade in alpha. A white-hot core down the middle inside a colored body that falls off to
// the edges, rippling along its length; uGlow (the element's, 0..1) is the share of it written to the glow buffer the
// bloom blurs, so a fire beam blooms and a nature beam does not.
in vec2 fUv;
in vec4 fTint;
in float fDist;

uniform float uTime;
uniform float uGlow;
uniform float uCoreWidth;
uniform float uFadeNear;
uniform float uFadeFar;

out vec4 FragColor;
// The glow buffer the bloom blurs (RenderTargets.GlowTex)
layout (location = 1) out vec4 FragGlow;

// Twin of ColorSpace.SrgbToLinear
vec3 SrgbToLinear(vec3 c) {
    return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

void main() {
    float across = abs(fUv.y * 2.0 - 1.0);
    float body = pow(1.0 - across, 1.6);
    float core = exp(-pow(across / uCoreWidth, 2.0));
    float ripple = 0.8 + 0.2 * sin((fUv.x - uTime * 6.0) * 6.2831853);

    vec3 tint = SrgbToLinear(fTint.rgb);
    vec3 col = mix(tint * (1.5 * body), vec3(1.0), core * 0.85) * (1.0 + 1.5 * core) * ripple;
    float alpha = fTint.a * max(body, core) * ripple;

    float f = clamp((fDist - uFadeNear) / (uFadeFar - uFadeNear), 0.0, 1.0);
    alpha *= 1.0 - f * f;
    if (alpha < 0.004) discard;
    FragColor = vec4(col, alpha);
    FragGlow = vec4(col * uGlow, alpha * uGlow);
}
