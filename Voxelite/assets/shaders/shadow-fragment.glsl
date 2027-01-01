#version 460 core
in vec2 fTexCoord;
flat in uint fLayer;
#ifndef CHUNK_DRAW
flat in vec4 fDissolve;
in float fHeight;
#endif

uniform sampler2DArray uTextureAtlas;
// LOD foliage is drawn opaque in the world pass (the uLodLeafColor fallback), so it must cast
// solid, or a crown magnified over a 2-8 block cell casts a sieve. The plain shadowShader never
// sets this, and its default of 0 keeps the cutout test for every other caster.
uniform int uOpaqueCasters;

// A body coming apart (BodyDecay is the twin): each texel of its skin goes once the front that sinks from the body's top
// has passed it, the ragged ones first. x of dissolve is how far that is (0 whole, 1 gone), y and z the heights it sinks
// between. Kept byte for byte in step between test-fragment.glsl and shadow-fragment.glsl.
const float DissolveRagged = 0.35;
float DecayHash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}
// Crumbs of three texels, each with a frayed rim, 0..1
float DecayNoise(vec2 texel) {
    return mix(DecayHash(floor(texel / 3.0) + 71.0), DecayHash(texel), 0.22);
}
// Over 0 the texel is gone; just under it, it is about to go
float DissolveDepth(vec4 dissolve, float height, float noise) {
    float down = clamp((dissolve.z - height) / max(dissolve.z - dissolve.y, 0.01), 0.0, 1.0);
    return dissolve.x * (1.0 + DissolveRagged) - down - noise * DissolveRagged;
}

void main() {
    // Depth-only pass: the depth buffer is the shadow map, no color output needed.
    // Cutout tiles (leaves) still have to punch their holes here, or a crown would
    // cast the shadow of a solid box.
    if (uOpaqueCasters == 0 && texture(uTextureAtlas, vec3(fTexCoord, float(fLayer))).a < 0.5) discard;
#ifndef CHUNK_DRAW
    if (fDissolve.x > 0.0
        && DissolveDepth(fDissolve, fHeight, DecayNoise(floor(fTexCoord * vec2(textureSize(uTextureAtlas, 0).xy)))) > 0.0)
        discard;
#endif
}
