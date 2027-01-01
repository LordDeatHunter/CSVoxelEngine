#version 460 core
// The world-space ribbons and decals drawn from CPU-built vertices: the slice trail (SliceTrailRenderer, from
// SliceTrailRibbon), a boss's ground marks (GroundMarkRenderer, from GroundMarkMesh) and a spell beam's laser
// (SpellBeamRenderer, from SpellBeamRibbon). The position, color and UV are shared. Ground marks also use
// the otherwise unused texture layer for shape flags.
layout (location = 0) in vec3 vPosition;
layout (location = 1) in vec4 vColor;
layout (location = 2) in vec2 vTexCoord;

layout (location = 7) in uint vLayer;
flat out uint fLayer;

uniform mat4 uVP;
uniform vec3 uCameraPos;

out vec2 fUv;
out vec4 fTint;
out float fDist;

void main() {
    gl_Position = uVP * vec4(vPosition, 1.0);
    fLayer = vLayer;
    fUv = vTexCoord;
    fTint = vColor;
    fDist = distance(vPosition, uCameraPos);
}
