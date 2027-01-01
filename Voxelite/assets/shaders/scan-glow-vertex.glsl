#version 460 core
layout (location = 0) in vec3 vPosition; // a unit cube's corner
layout (location = 1) in vec3 vNormal;

uniform mat4 uVP;
uniform vec3 uCell;   // the scanned cell's corner in the world
uniform vec3 uBoxMin; // one box of the object, local to the cell
uniform vec3 uBoxMax;

out vec3 vLocal;
flat out vec3 vFace;

void main() {
    vLocal = mix(uBoxMin, uBoxMax, vPosition);
    vFace = vNormal;
    gl_Position = uVP * vec4(uCell + vLocal + vNormal * 0.006, 1.0);
}
