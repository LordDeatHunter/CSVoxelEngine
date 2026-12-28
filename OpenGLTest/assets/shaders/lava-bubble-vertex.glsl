#version 460 core
// The lava's bubbles (LavaBubbleRenderer): one round mesh bent into a dome, the ring a burst leaves or a flung drop.
// The instance attributes mirror LavaBubbleInstance.
layout (location = 0) in vec2 vRound; // share of the turn, share of the way from the crown (0) to the foot (1) and past it
layout (location = 1) in vec4 iPlace; // world position, radius
layout (location = 2) in vec4 iShape; // height, strain, torn (a ring's progress), kind (LavaBubblePart)
layout (location = 3) in vec2 iLook;  // seed, glow

uniform mat4 uVP;
uniform vec3 uCameraPos;
uniform float uTime;

out vec2 fSkin;      // way along the skin from the crown, in blocks
out vec3 fWorld;
flat out vec2 fSize; // radius, height
flat out vec3 fState; // strain, torn, seed
flat out int fKind;
flat out float fGlow;

const float HalfPi = 1.5707963;
const float Foot = 1.25; // the mesh's outermost circle (LavaBubbleRenderer.Circles)

// test-vertex.glsl's, verbatim: the bubble rides the same swell
float LavaWaveHeight(vec2 p, float t) {
    return 0.040 * sin(dot(p, vec2(0.8, 0.6)) * 0.35 + t * 0.35)
         + 0.025 * sin(dot(p, vec2(-0.6, 0.8)) * 0.55 + t * 0.5)
         + 0.015 * sin(dot(p, vec2(0.2, -0.98)) * 0.9 + t * 0.7)
         + 0.008 * sin(dot(p, vec2(-0.9, -0.4)) * 1.5 + t * 0.9);
}

void main() {
    float turn = vRound.x * 6.2831853;
    float way = vRound.y;
    vec2 dir = vec2(cos(turn), sin(turn));
    float radius = iPlace.w;
    float height = iShape.x;
    float seed = iLook.x;
    vec3 p;
    fSkin = vec2(0.0);
    fKind = int(iShape.w + 0.5);
    if (fKind == 2) {
        // A whole ball
        float a = way / Foot * 2.0 * HalfPi;
        p = iPlace.xyz + radius * vec3(dir.x * sin(a), cos(a), dir.y * sin(a));
    } else if (fKind == 1) {
        // A low swell running outward, under the lava at both its edges
        float across = way / Foot;
        p = iPlace.xyz;
        p.xz += dir * (radius + (across - 0.5) * 0.3);
        p.y += LavaWaveHeight(p.xz, uTime) - 0.01 + 0.055 * sin(across * 2.0 * HalfPi) * (1.0 - iShape.z);
    } else {
        // Never quite round
        float lump = 1.0 + 0.05 * sin(2.0 * turn + seed * 17.0) + 0.035 * sin(3.0 * turn + seed * 41.0);
        float lip = min(0.06 * radius / 0.4, height * 0.3);
        float a = min(way, 1.0) * HalfPi;
        float past = max(way - 1.0, 0.0) / (Foot - 1.0);
        float out_ = radius * lump * (sin(a) + 0.28 * past);
        p = iPlace.xyz;
        p.xz += dir * out_;
        p.y += LavaWaveHeight(p.xz, uTime) + height * cos(a) + lip * (1.0 - past) * (1.0 - past) - 0.02;
        fSkin = dir * way * HalfPi * 0.5 * (radius + height);
    }
    fWorld = p;
    fSize = vec2(radius, height);
    fState = vec3(iShape.y, iShape.z, seed);
    fGlow = iLook.y;
    gl_Position = uVP * vec4(p, 1.0);
}
