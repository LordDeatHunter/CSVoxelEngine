#version 460 core
layout (location = 0) in vec3 vPosition;
layout (location = 1) in vec4 vColor;
layout (location = 2) in vec2 vTexCoord;
layout (location = 3) in float vSun;
layout (location = 4) in float vBlock;

uniform mat4 uVP;
uniform vec3 uCameraPos;

out vec2 fUv;
out vec4 fTint;
flat out int fShape;
flat out float fPhase;
out float fDist;

void main() {
    gl_Position = uVP * vec4(vPosition, 1.0);
    fUv = vTexCoord;
    fTint = vColor;
    fShape = int(round(vSun * 5.0));
    fPhase = vBlock;
    fDist = distance(vPosition, uCameraPos);
}
