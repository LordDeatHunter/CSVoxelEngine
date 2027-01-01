#version 460 core
layout (location = 0) in vec3 vPosition;
layout (location = 1) in vec2 vTexCoord;

uniform mat4 uMVP;
uniform vec2 uUvOffset;
uniform vec2 uUvScale;
// Above 0 the sprite lies over the model seen from above (track pieces), not on its faces' own uvs
uniform float uPlanar;

out vec2 vUv;

void main() {
    vUv = uUvOffset + (uPlanar > 0.0 ? vPosition.xz : vTexCoord) * uUvScale;
    gl_Position = uMVP * vec4(vPosition, 1.0);
}
