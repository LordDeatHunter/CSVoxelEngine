#version 460 core
in vec2 fUv;
in vec4 fTint;
flat in int fShape;
flat in float fPhase;
uniform float uLean;
in float fDist;

uniform vec3 uFogColor;
uniform float uFogNear;
uniform float uFogFar;

out vec4 FragColor;
// The glow buffer the bloom blurs (RenderTargets.GlowTex): flames and embers put their own light
// there, smoke only fades what is behind it. Written with the color's alpha so the blend treats it
// like the color.
layout (location = 1) out vec4 FragGlow;

// Twin of ColorSpace.SrgbToLinear
vec3 SrgbToLinear(vec3 c) {
    return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

// A tongue is a tapered ribbon. Two traveling waves roll its edges at different
// speeds, pinching off small curls near the crest. Positive values are inside.
float tongue(vec2 p, float root, float width, float height, float t) {
    float y = p.y / height;
    float wave = 4.0 * t - 8.0 * y;
    float center = root * (1.0 - 0.42 * y)
                 + y * (0.085 * sin(wave) + 0.036 * sin(7.0*t - 13.0*y));
    float radius = width * (1.0 - y) * (0.67 + 0.50 * smoothstep(0.0, 0.23, y))
                 + 0.037 * sin(5.0*t - 15.0*y) * y;
    return radius - abs(p.x - center);
}

vec3 flame(vec2 uv) {
    vec2 p = (floor(uv * vec2(32, 40)) + 0.5) / 32.0 - vec2(0.5, 0.115);
    float t = fPhase * 6.2831853;
    p.x -= uLean * 0.14 * p.y * p.y;
    float foot = p.y + 0.104 - 0.75 * p.x * p.x;
    float body = tongue(p, 0.0, 0.275, 0.88 + 0.10*sin(3.0*t), t);
    float left = tongue(p, -0.245, 0.155, 0.51 + 0.12*cos(5.0*t), t + 1.8);
    float right = tongue(p, 0.238, 0.17, 0.57 + 0.15*sin(4.0*t), t - 1.3);
    float edge = min(foot, max(body, max(left, right)));
    // Small fragments lift free of alternate shoulders and cool on the way up.
    for (int i = 0; i < 2; i++) {
        float side = i == 0 ? -1.0 : 1.0;
        float age = fract(fPhase * 4.0 + float(i) * 0.5);
        vec2 q = p - vec2(side * (0.245 + 0.06*sin(6.0*t)), 0.27 + age * 0.68);
        edge = max(edge, (1.0 - age) * 0.074 - abs(q.x) - abs(q.y)*0.52);
    }
    if (edge < 0.0) discard;
    float heat = edge + 0.035 - 0.087*p.y + 0.018*sin(6.0*t - 15.0*p.y + 9.0*p.x);
    vec3 rgb = heat < 0.005 ? vec3(220, 49, 25)
             : heat < 0.045 ? vec3(255, 92, 19)
             : heat < 0.087 ? vec3(255, 150, 24)
             : heat < 0.128 ? vec3(255, 201, 46)
             : heat < 0.174 ? vec3(255, 235, 108)
                            : vec3(255, 251, 198);
    return SrgbToLinear(rgb / 255.0);
}

void main() {
    float f = clamp((fDist - uFogNear) / (uFogFar - uFogNear), 0.0, 1.0);
    float visibility = 1.0 - f*f;
    float alpha = fTint.a;
    vec3 col;
    vec3 glow = vec3(0.0);
    if (fShape == 2) {
        col = flame(fUv);
        glow = col * 0.48;
        alpha *= visibility;
    } else if (fShape == 4) {
        // A pickup glint: a pixel star on a 7x7 grid whose frame (FireParticle.GlintFrameAt) rides the phase:
        // 0 a dot, 1 a plus with dim tips, 2 the plus without its center, grown a texel, dim at the tips.
        ivec2 q = abs(ivec2(floor(fUv * 7.0)) - 3);
        int frame = int(round(fPhase * 3.0));
        int r = q.x + q.y;
        if (min(q.x, q.y) != 0 || r > frame + 1 || (frame == 0 && r > 0) || (frame == 2 && r == 0)) discard;
        float tip = frame > 0 && r == frame + 1 ? 0.5 : 1.0;
        col = SrgbToLinear(fTint.rgb);
        glow = col * 0.5;
        alpha *= visibility * tip;
    } else if (fShape == 5) {
        // A heal aura's plus on a 9x9 grid: a body three texels thick in two greens, lit from the upper left, inside
        // a one-texel darker edge so it reads on grass and on sand alike. Its own colors, like the flame.
        ivec2 c = ivec2(floor(fUv * 9.0)) - 4;
        ivec2 q = abs(c);
        bool body = (q.x <= 1 && q.y <= 3) || (q.y <= 1 && q.x <= 3);
        if (!body && !((q.x <= 2 && q.y <= 4) || (q.y <= 2 && q.x <= 4))) discard;
        vec3 rgb = !body ? vec3(24, 92, 50) : c.y - c.x >= 2 ? vec3(168, 240, 160) : vec3(74, 196, 98);
        col = SrgbToLinear(rgb / 255.0);
        glow = body ? col * 0.2 : vec3(0.0);
        alpha *= visibility;
    } else if (fShape == 1) {
        // A chipped, incandescent fleck.
        vec2 p = abs(fUv - 0.5);
        if (p.x + 0.55*p.y > 0.47) discard;
        col = SrgbToLinear(fTint.rgb) * 1.65;
        glow = col;
        alpha *= visibility;
    } else {
        if (fShape == 3) {
            // Three overlapping lobes on a coarse grid, with one darker underside.
            vec2 p = floor(fUv * 12.0) - 5.5;
            float d = min(length(p - vec2(-2, 0)), length(p - vec2(2, -1)));
            d = min(d, length(p - vec2(0, 2)));
            if (d > 3.5) discard;
            alpha *= p.y < -1.0 ? 0.55 : 0.36;
        } else {
            // Steam, status effects and other motes keep their soft falloff.
            alpha *= 1.0 - smoothstep(0.35, 1.0, length(fUv - 0.5) * 2.0);
        }
        // The mist of a sky fall (phase 1) stays white against the sky
        col = mix(uFogColor, SrgbToLinear(fTint.rgb) * mix(0.6, 1.1, fPhase), visibility);
    }
    if (alpha < 0.01) discard;
    FragColor = vec4(col, alpha);
    FragGlow = vec4(glow, alpha);
}
