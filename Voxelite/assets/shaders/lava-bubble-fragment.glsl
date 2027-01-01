#version 460 core
// The skin of the lava's bubbles (LavaBubbleRenderer), in whole texels at the world's 32 a block. Opaque or not there.
in vec2 fSkin;
in vec3 fWorld;
flat in vec2 fSize;
flat in vec3 fState;
flat in int fKind;
flat in float fGlow;

// tools/generate-lava-bubble-texture.py: a row of 64-texel cells per variant, a column per shade (dark flank, middle, lit
// side); the alpha is when a texel tears away
uniform sampler2DArray uSkin;
uniform vec3 uCameraPos;
uniform float uTime;
uniform float uBloom;
uniform vec3 uFogColor;
uniform float uFogNear;
uniform float uFogFar;

out vec4 FragColor;
// The glow buffer the bloom blurs (RenderTargets.GlowTex)
layout (location = 1) out vec4 FragGlow;

const float Texels = 32.0;
const int Cell = 64;
const int Variants = 4;
const float HalfPi = 1.5707963;
// The lava's own palette, linear: #c75624, #f98a14, #ffc928
const vec3 Dark = vec3(0.571, 0.093, 0.018);
const vec3 Bright = vec3(0.947, 0.254, 0.007);
const vec3 Yellow = vec3(1.0, 0.584, 0.021);

float Hash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

vec3 Dome() {
    float strain = fState.x;
    float torn = fState.y;
    float seed = fState.z;
    vec2 texel = floor(fSkin * Texels);
    vec2 middle = (texel + 0.5) / Texels;
    float along = length(middle);
    float way = along / max(HalfPi * 0.5 * (fSize.x + fSize.y), 0.001);

    // Which skin, and which way round it lies
    int variant = int(seed * float(Variants)) % Variants;
    float flips = fract(seed * float(Variants) * 7.0);
    vec2 turned = vec2(flips < 0.5 ? texel.x : -1.0 - texel.x, fract(flips * 2.0) < 0.5 ? texel.y : -1.0 - texel.y);
    ivec2 at = clamp(ivec2(turned) + Cell / 2, ivec2(0), ivec2(Cell - 1)) + ivec2(0, variant * Cell);

    // The dome's own normal at the texel, so its shade falls in whole texels
    float a = min(way, 1.0) * HalfPi;
    vec2 dir = middle / max(along, 0.0001);
    vec3 normal = normalize(vec3(dir.x * fSize.y * sin(a), fSize.x * cos(a) + 0.001, dir.y * fSize.y * sin(a)));

    float rank = texelFetch(uSkin, ivec3(at, 0), 0).a;
    float open = torn * 1.1;
    if (torn > 0.0 && rank < open) discard;
    // The inside of a torn dome glows evenly
    if (dot(normal, uCameraPos - fWorld) < 0.0 && way < 1.0) return rank < open + 0.15 ? Yellow : Bright;
    // Torn edges, and the crown thinning before it gives
    if (torn > 0.0 && rank < open + 0.12) return Yellow;
    if (rank < (strain - 0.45) * 0.55) return Yellow;
    // Where the skin lifts off the lava
    if (way > 1.0) return way > 1.13 ? Dark : Yellow;

    float light = dot(normal, normalize(vec3(-0.5, 0.62, -0.38))) + 0.12 * strain * (1.0 - way);
    int shade = light > 0.88 ? 2 : light > 0.52 ? 1 : 0;
    return texelFetch(uSkin, ivec3(at + ivec2(shade * Cell, 0), 0), 0).rgb;
}

vec3 Ring() {
    float gone = fState.y;
    vec2 texel = floor(fWorld.xz * Texels);
    // It breaks up in clumps as it runs out
    float clump = 0.6 * Hash(floor(texel / 3.0) + fState.z * 61.0) + 0.4 * Hash(texel);
    if (clump < gone * 1.05) discard;
    return clump > gone + 0.45 ? Yellow : Bright;
}

void main() {
    vec3 col = fKind == 0 ? Dome() : fKind == 1 ? Ring() : fState.z < 0.4 ? Yellow : fState.z < 0.8 ? Bright : Dark;
    // The lava's fast shimmer (test-fragment.glsl), about its middle, over the slow breathing in fGlow
    float shimmer = (0.9 + 0.1 * sin(uTime * 2.0 + fWorld.x * 1.3 + fWorld.z * 1.7)) / 0.9;
    float molten = clamp((col.r - max(col.g, col.b)) * 4.0, 0.0, 1.0);
    col *= mix(1.0, pow(shimmer, 2.2), molten) * fGlow;

    float fog = clamp((distance(fWorld, uCameraPos) - uFogNear) / (uFogFar - uFogNear), 0.0, 1.0);
    fog *= fog;
    FragColor = vec4(mix(col, uFogColor, fog), 1.0);
    // Only the molten texels bloom, by the lava's own share
    FragGlow = vec4(col * molten * uBloom * (1.0 - fog), 1.0);
}
