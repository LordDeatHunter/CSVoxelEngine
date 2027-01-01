#version 460 core
// A burning block: mode 0 chars its faces texel by texel with a glowing front, mode 1 is a sheet of pixel flames.
// Hard pixels on the blocks' own 32-texel grid, the hearth flame's six-color ramp (fire-particle-fragment.glsl).
in vec2 fUv;
flat in float fLayer;
flat in int fMode;
flat in float fSeed;
flat in float fElapsed;
flat in float fProgress;
flat in vec3 fShape;
in float fDist;

uniform sampler2DArray uAtlas;
uniform float uNow;
uniform vec3 uFogColor;
uniform float uFogNear;
uniform float uFogFar;

out vec4 FragColor;
layout (location = 1) out vec4 FragGlow;

const float Texels = 32.0;
// Animation runs in steps, like the hearth's flame frames
const float Fps = 12.0;

// Twin of ColorSpace.SrgbToLinear
vec3 SrgbToLinear(vec3 c) {
    return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

float hash(vec2 p) {
    return fract(sin(dot(p + fSeed * 61.0, vec2(12.9898, 78.233))) * 43758.5453);
}

vec3 ramp(float heat) {
    vec3 rgb = heat < 0.10 ? vec3(220, 49, 25)
             : heat < 0.26 ? vec3(255, 92, 19)
             : heat < 0.46 ? vec3(255, 150, 24)
             : heat < 0.66 ? vec3(255, 201, 46)
             : heat < 0.84 ? vec3(255, 235, 108)
                           : vec3(255, 251, 198);
    return SrgbToLinear(rgb / 255.0);
}

void main() {
    float fog = clamp((fDist - uFogNear) / (uFogFar - uFogNear), 0.0, 1.0);
    float visibility = 1.0 - fog * fog;
    float frame = floor(uNow * Fps);

    if (fMode == 0) {
        // The face's own cutout: no char in a leaf's holes
        if (texture(uAtlas, vec3(fUv, fLayer)).a < 0.5) discard;
        vec2 texel = floor(fUv * Texels);
        // Blotches four texels wide broken up texel by texel: the char creeps in from scattered seeds
        float order = 0.55 * hash(floor(texel / 4.0)) + 0.45 * hash(texel + 7.0);
        float front = fProgress * 1.25 - 0.05;
        float d = front - order;
        if (d < -0.10) discard;
        vec3 col;
        float alpha;
        vec3 glow = vec3(0.0);
        if (d < -0.03) {
            // Scorched: the wood browns ahead of the fire
            col = SrgbToLinear(vec3(54, 33, 24) / 255.0);
            alpha = 0.55;
        } else if (d < 0.07) {
            // The burning front, flickering between three embers
            float flick = hash(texel + frame * 0.37);
            col = ramp(0.12 + 0.5 * flick);
            glow = col * 0.7;
            alpha = 1.0;
        } else {
            // Charred through, with a crack of ember left glowing here and there
            bool crack = hash(texel * 1.7 + 3.0) > 0.93 && hash(texel + floor(frame / 4.0)) > 0.35;
            col = crack ? ramp(0.2) : SrgbToLinear(vec3(26, 22, 22) / 255.0);
            if (crack) glow = col * 0.5;
            alpha = crack ? 1.0 : 0.9;
        }
        FragColor = vec4(mix(uFogColor, col, visibility), alpha);
        FragGlow = vec4(glow * visibility, alpha);
        return;
    }

    float width = fShape.x;
    float height = fShape.y;
    vec2 p = (floor(fUv * Texels) + 0.5) / Texels;
    float t = frame / Fps;
    float a = fSeed * 6.2831853;
    // The fire takes a moment to stand up and sinks as the block gives out
    float envelope = clamp(fElapsed / 0.7, 0.15, 1.0) * (1.0 - smoothstep(0.86, 1.0, fProgress) * 0.7);
    float u = p.x / max(width, 0.001);
    float window = mix(1.0, 1.0 - pow(abs(2.0 * u - 1.0), 2.5), fShape.z);
    // Tongues: three rolling waves and a per-column jitter that changes a few times a second
    float column = floor(p.x * Texels);
    float tongues = 0.60
                  + 0.24 * sin(p.x * 9.0 + t * 4.3 + a)
                  + 0.17 * sin(p.x * 21.0 - t * 7.1 + a * 2.0)
                  + 0.10 * sin(p.x * 37.0 + t * 11.0 + a * 3.0)
                  + 0.16 * (hash(vec2(column, floor(frame / 2.0))) - 0.5);
    // A sheet on a side leaves the upper face showing: low tongues with a few that reach its top
    float reach = mix(0.62, 1.0, fShape.z);
    float h = height * reach * max(tongues, 0.08) * window * envelope;
    float depth = h - p.y;
    if (depth < 0.0) {
        // Flecks torn off the tips, rising and cooling
        float rise = p.y * Texels * 0.5 - frame * 0.5;
        float fleck = hash(vec2(column * 0.5, floor(rise)));
        if (fleck < 0.955 || p.y > h + height * 0.3 + 0.08 || window * envelope < 0.3) discard;
        vec3 ember = ramp(0.05 + 0.2 * fract(fleck * 31.0));
        FragColor = vec4(mix(uFogColor, ember, visibility), 1.0);
        FragGlow = vec4(ember * 0.6 * visibility, 1.0);
        return;
    }
    float heat = clamp(depth / max(height * reach * 0.75, 0.05), 0.0, 1.0)
               + 0.06 * sin(t * 6.0 + p.x * 19.0 - p.y * 15.0);
    vec3 col = ramp(heat);
    FragColor = vec4(mix(uFogColor, col, visibility), 1.0);
    FragGlow = vec4(col * 0.48 * visibility, 1.0);
}
