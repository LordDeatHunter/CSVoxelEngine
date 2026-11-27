#version 460 core
// A boss's ground telegraph (GroundMarkRenderer): world-space quads built by GroundMarkMesh. Only locations 0, 1 and 2
// are read: the position, the mark's sRGB with its wind-up fill in alpha, and x along the mark (0 at its origin, 1 at
// its far edge) with y across it (0..1; 0.5 everywhere on a whole disc or ring, which has no side edges).
layout (location = 0) in vec3 vPosition;
layout (location = 1) in vec4 vColor;
layout (location = 2) in vec2 vTexCoord;

uniform mat4 uVP;
uniform vec3 uCameraPos;

out vec2 fUv;
out vec4 fTint;
out float fDist;

void main() {
    gl_Position = uVP * vec4(vPosition, 1.0);
    fUv = vTexCoord;
    fTint = vColor;
    fDist = distance(vPosition, uCameraPos);
}
