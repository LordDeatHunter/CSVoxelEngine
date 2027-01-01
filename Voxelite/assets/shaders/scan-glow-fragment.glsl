#version 460 core

// The Codex Arcana's shimmer over a block it has not studied (ScanGlowPass): veins of light creeping over every face, a rim
// round the whole object, a slow band of light rising up it and a sigil on each large face, all on the 32 px texel grid of the
// block tiles. Additive, into the linear HDR target.

uniform vec3 uEye;       // local to the scanned cell, like vLocal
uniform vec3 uBoundsMin; // the whole object's bounds: a multiblock wears one rim and one sigil a side
uniform vec3 uBoundsMax;
uniform vec3 uSeed;      // sets one spot's veins apart from the next's
uniform float uTime;
uniform float uShow;     // 0..1, as it fades in and out
uniform float uFill;     // 0..1, the scan's hold

in vec3 vLocal;
flat in vec3 vFace;
out vec4 FragColor;

const float TAU = 6.2831853;
const float TEXELS = 32.0;
const vec3 VIOLET = vec3(0.26, 0.09, 0.95);
const vec3 TEAL = vec3(0.03, 0.40, 0.46);
const vec3 GOLD = vec3(1.0, 0.62, 0.16);

float hash(vec3 p) {
    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return fract((p.x + p.y) * p.z);
}

float noise(vec3 p) {
    vec3 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
               mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

float line(float distance, float width) { return 1.0 - smoothstep(width * 0.5, width, abs(distance)); }

// Two rings, a turning hexagram between them and six runes' ticks, drawn round as it appears; on a single block only a
// ring and a turning square, which is what its texels have room for. q is in sigil radii
float sigil(vec2 q, float texel, float drawn) {
    float r = length(q);
    if (r > 1.1) return 0.0;
    float angle = atan(q.y, q.x);
    float turn = uTime * 0.35;
    bool small = texel > 0.05;
    float ink = line(r - 0.94, texel * 0.8);
    if (small) ink = max(ink, 0.7 * line(r * cos(mod(angle + turn, TAU / 4.0) - TAU / 8.0) - 0.5, texel * 0.75) * step(r, 0.75));
    else ink = max(ink, 0.8 * line(r - 0.74, texel * 0.8));
    for (int k = 0; k < 2 && !small; k++) {
        // One triangle of the star: the distance to its nearest side
        float a = angle + turn + float(k) * TAU / 6.0;
        float side = mod(a, TAU / 3.0) - TAU / 6.0;
        ink = max(ink, line(r * cos(side) - 0.37, texel * 0.8) * step(r, 0.76));
    }
    float tick = abs(mod(angle - turn * 1.6, TAU / 6.0) - TAU / 12.0) * r;
    if (!small) ink = max(ink, step(tick, texel * 1.2) * step(0.79, r) * step(r, 0.91));
    // The hold fills the outer band round with light
    float about = fract(angle / TAU + 0.25);
    ink = max(ink, step(about, uFill) * step(small ? 0.84 : 0.79, r) * step(r, 0.98));
    return ink * step(about, drawn);
}

void main() {
    // Only the sides that face the eye: a see-through plant would show the far ones too
    if (dot(vFace, uEye - vLocal) <= 0.0) discard;

    vec3 p = (floor(vLocal * TEXELS) + 0.5) / TEXELS;
    p = mix(p, vLocal, abs(vFace)); // the face's own axis stays exact
    vec3 size = uBoundsMax - uBoundsMin;
    vec3 along = 1.0 - abs(vFace);

    // Veins: the ridges of a noise that is itself pushed about by another
    vec3 n = p * 2.6 + uSeed;
    vec3 push = vec3(noise(n + vec3(0.0, uTime * 0.22, 7.0)), noise(n + vec3(uTime * 0.18, 3.0, 0.0)), noise(n + vec3(5.0, 0.0, -uTime * 0.2)));
    float ridge = 1.0 - abs(2.0 * noise(n * 1.3 + push * 2.4) - 1.0);
    float veins = 0.8 * smoothstep(0.9, 0.99, ridge) + 0.07 * smoothstep(0.6, 0.95, ridge);

    // The rim, by the distance to the nearest edge of the whole object
    vec3 toEdge = min(p - uBoundsMin, uBoundsMax - p) + (1.0 - along) * 100.0;
    float edge = min(toEdge.x, min(toEdge.y, toEdge.z));
    float rim = exp(-max(edge, 0.0) * 17.0) * (0.7 + 0.3 * noise(n * 3.0 + uTime));

    // A band of light climbing the object
    float height = (p.y - uBoundsMin.y) / max(size.y, 0.05);
    float band = fract(uTime * 0.32) * 1.6 - 0.3;
    float sweep = exp(-pow((height - band) * 6.0, 2.0)) * (abs(vFace.y) > 0.5 ? 0.25 : 1.0);

    // The sigil in the middle of the object's side
    vec3 mid = p - (uBoundsMin + uBoundsMax) * 0.5;
    vec2 q = abs(vFace.x) > 0.5 ? vec2(mid.z * vFace.x, mid.y) : abs(vFace.y) > 0.5 ? vec2(mid.x, mid.z * vFace.y) : vec2(-mid.x * vFace.z, mid.y);
    vec2 span = abs(vFace.x) > 0.5 ? size.zy : abs(vFace.y) > 0.5 ? size.xz : size.xy;
    float radius = min(span.x, span.y) * 0.4;
    float mark = radius < 0.2 ? 0.0 : sigil(q / radius, 1.0 / (TEXELS * radius), uShow * 1.05);

    float pulse = 0.85 + 0.15 * sin(uTime * 2.1);
    vec3 hue = mix(VIOLET, TEAL, smoothstep(0.35, 0.65, noise(n * 0.7 + uTime * 0.15)));
    vec3 light = hue * (veins * (0.45 + 0.9 * sweep) + rim * 0.75 + sweep * 0.12) + mix(hue, GOLD, 0.3 + 0.6 * uFill) * mark * 0.7;
    light *= pulse * (1.0 + 0.4 * uFill);

    // It comes and goes grain by grain instead of dimming flat
    float grain = hash(floor(vLocal * TEXELS) + 17.0);
    FragColor = vec4(light * smoothstep(grain * 0.7, grain * 0.7 + 0.3, uShow), 1.0);
}
