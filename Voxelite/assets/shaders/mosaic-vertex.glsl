#version 460 core

// One tile of the loading picture per instance (LoadingMosaicRenderer; which tile goes when is MosaicPattern's, in C#).
// A tile stays in its cell of the even grid and shrinks to its center; whole tiles share their edges exactly, so the
// picture shows no line between them.
layout (location = 0) in vec4 aTile; // column, row, scale, flash

uniform vec2 uGrid;
uniform float uFlash;

out vec2 vPicture;
flat out float vFlash;

void main()
{
    vec2 corner = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    // Top-left origin, 0..1 each way
    vec2 cell = (aTile.xy + corner) / uGrid;
    vec2 place = (aTile.xy + 0.5 + (corner - 0.5) * aTile.z) / uGrid;
    gl_Position = vec4(place.x * 2.0 - 1.0, 1.0 - place.y * 2.0, 0.0, 1.0);
    vPicture = vec2(cell.x, 1.0 - cell.y);
    vFlash = aTile.w * uFlash;
}
