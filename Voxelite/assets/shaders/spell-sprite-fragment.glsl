#version 460 core
// A spell sprite (SpellSpriteRenderer, through bubble-particle-vertex.glsl): one frame of an arcana effect strip on a
// camera-facing quad. The strips have hard alpha, so a texel is drawn or not; fTint is an sRGB multiplier with the
// sprite's opacity in alpha.
//   uAdditive 0: a solid thing (a boulder, a flame): alpha blended and fogged; one that glows (fGlow 1) lights the
//                glow buffer with its color too, faded out with the fog.
//   uAdditive 1: light (a particle's glint): added, faded out with the fog, and written to the glow buffer.
in vec2 fUv;
flat in uint fLayer;
in vec4 fTint;
in float fDist;
in float fGlow;

uniform sampler2DArray uSprite;
uniform vec3 uFogColor;
uniform float uFogNear;
uniform float uFogFar;
uniform int uAdditive;
uniform float uGlow;

out vec4 FragColor;
// The glow buffer the bloom blurs (RenderTargets.GlowTex)
layout (location = 1) out vec4 FragGlow;

// Twin of ColorSpace.SrgbToLinear
vec3 SrgbToLinear(vec3 c) {
    return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

void main() {
    vec4 tex = texture(uSprite, vec3(fUv, float(fLayer)));
    if (tex.a < 0.5) discard;

    vec3 col = tex.rgb * SrgbToLinear(fTint.rgb);
    float f = clamp((fDist - uFogNear) / (uFogFar - uFogNear), 0.0, 1.0);
    f *= f;

    if (uAdditive == 1) {
        float alpha = fTint.a * (1.0 - f);
        // Many puffs overlap in a stream, so each adds only part of its light
        FragColor = vec4(col, alpha * 0.6);
        FragGlow = vec4(col * uGlow, alpha);
    } else {
        FragColor = vec4(mix(col, uFogColor, f), fTint.a);
        FragGlow = vec4(col * uGlow * fGlow * (1.0 - f), fTint.a);
    }
}
