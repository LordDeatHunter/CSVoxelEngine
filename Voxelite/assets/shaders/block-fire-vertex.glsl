#version 460 core
// The burning blocks' batch (BlockFireRenderer). Layout mirrors FireVertex.
layout (location = 0) in vec3 vPosition;
layout (location = 1) in vec3 vUvLayer;
layout (location = 2) in vec4 vParams; // mode, seed, start, duration
layout (location = 3) in vec3 vShape;  // width, height, taper

uniform mat4 uVP;
uniform vec3 uCameraPos;
uniform float uNow;

out vec2 fUv;
flat out float fLayer;
flat out int fMode;
flat out float fSeed;
flat out float fElapsed;
flat out float fProgress;
flat out vec3 fShape;
out float fDist;

void main() {
    gl_Position = uVP * vec4(vPosition, 1.0);
    fUv = vUvLayer.xy;
    fLayer = vUvLayer.z;
    fMode = int(vParams.x + 0.5);
    fSeed = vParams.y;
    fElapsed = max(uNow - vParams.z, 0.0);
    fProgress = clamp(fElapsed / max(vParams.w, 0.001), 0.0, 1.0);
    fShape = vShape;
    fDist = distance(vPosition, uCameraPos);
}
