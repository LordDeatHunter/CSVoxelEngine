#version 460 core
layout (location = 0) in vec3 vPosition;
layout (location = 1) in vec4 vColor;
layout (location = 2) in vec2 vTexCoord;
layout (location = 3) in float vSun;
layout (location = 7) in uint vLayer;

uniform mat4 uVP;
uniform vec3 uCameraPos;

out vec2 fUv;
flat out uint fLayer;
out vec4 fTint;
out float fDist;
// A spell sprite's: how much of its color it lights the glow buffer with (SpellStrip.Glows). The bubbles ignore it
out float fGlow;

void main() {
    gl_Position = uVP * vec4(vPosition, 1.0);
    fUv = vTexCoord;
    fLayer = vLayer;
    fTint = vColor;
    fDist = distance(vPosition, uCameraPos);
    fGlow = vSun;
}
