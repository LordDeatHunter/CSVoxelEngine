#version 460 core
// One step up the bloom chain (BloomRenderer): a 9-tap tent (Bloom.TentWeights) over the smaller
// level, blended additively (One, One) into the next larger one, so every level adds its blur to
// the one above it. The last step adds mip 0 onto the HDR scene color itself at uScale
// (Bloom.CompositeWeight: the setting's strength over the mip count). C# twin: Bloom.cs.
in vec2 fUv;

uniform sampler2D uSource;
uniform vec2 uSourceTexel;  // 1 / source size
uniform float uRadius;      // PostProcessConfig.BloomUpsampleRadius, in source texels
uniform float uScale;       // 1 inside the chain, Bloom.CompositeWeight onto the scene

out vec4 FragColor;

vec3 Tap(vec2 offset) { return texture(uSource, fUv + offset * uSourceTexel * uRadius).rgb; }

void main()
{
    vec3 sum = Tap(vec2(0.0)) * 4.0;
    sum += (Tap(vec2(-1.0, 0.0)) + Tap(vec2(1.0, 0.0)) + Tap(vec2(0.0, -1.0)) + Tap(vec2(0.0, 1.0))) * 2.0;
    sum += Tap(vec2(-1.0, -1.0)) + Tap(vec2(1.0, -1.0)) + Tap(vec2(-1.0, 1.0)) + Tap(vec2(1.0, 1.0));
    FragColor = vec4(sum * (uScale / 16.0), 1.0);
}
