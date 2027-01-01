#version 460 core
// One step down the bloom chain (BloomRenderer): the 13-tap downsample (Jimenez, "Next Generation
// Post Processing in Call of Duty: Advanced Warfare") from the source level into the next, half the
// size. The source of the first step is the glow buffer, which only emissive texels write, so the
// scene's own brightness never blooms. The first step averages its five tap groups with Karis
// weights (Bloom.KarisAverage), so a one-pixel flame cannot flicker the halo as it crawls.
// C# twin: Bloom.cs.
in vec2 fUv;

uniform sampler2D uSource;
uniform vec2 uSourceTexel;  // 1 / source size
uniform int uKaris;         // 1 on the first step

out vec4 FragColor;

float Luma(vec3 c) { return dot(c, vec3(0.2126, 0.7152, 0.0722)); }
float KarisWeight(vec3 c) { return 1.0 / (1.0 + Luma(c)); }

vec3 Tap(vec2 offset) { return texture(uSource, fUv + offset * uSourceTexel).rgb; }

void main()
{
    vec3 a = Tap(vec2(-2.0,  2.0)), b = Tap(vec2(0.0,  2.0)), c = Tap(vec2(2.0,  2.0));
    vec3 d = Tap(vec2(-2.0,  0.0)), e = Tap(vec2(0.0,  0.0)), f = Tap(vec2(2.0,  0.0));
    vec3 g = Tap(vec2(-2.0, -2.0)), h = Tap(vec2(0.0, -2.0)), i = Tap(vec2(2.0, -2.0));
    vec3 j = Tap(vec2(-1.0,  1.0)), k = Tap(vec2(1.0,  1.0));
    vec3 l = Tap(vec2(-1.0, -1.0)), m = Tap(vec2(1.0, -1.0));

    vec3 inner = (j + k + l + m) * 0.25;
    vec3 tl = (a + b + d + e) * 0.25;
    vec3 tr = (b + c + e + f) * 0.25;
    vec3 bl = (d + e + g + h) * 0.25;
    vec3 br = (e + f + h + i) * 0.25;

    vec3 result;
    if (uKaris == 1) {
        float wi = 0.5 * KarisWeight(inner);
        float w0 = 0.125 * KarisWeight(tl);
        float w1 = 0.125 * KarisWeight(tr);
        float w2 = 0.125 * KarisWeight(bl);
        float w3 = 0.125 * KarisWeight(br);
        result = (inner * wi + tl * w0 + tr * w1 + bl * w2 + br * w3) / max(wi + w0 + w1 + w2 + w3, 1e-6);
    } else {
        result = inner * 0.5 + (tl + tr + bl + br) * 0.125;
    }
    result = max(result, vec3(0.0));
    // Nothing glows here: writing nothing (the level is cleared) lets the caller skip the rest of a dark chain
    if (uKaris == 1 && result == vec3(0.0)) discard;
    FragColor = vec4(result, 1.0);
}
