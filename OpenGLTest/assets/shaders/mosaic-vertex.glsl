#version 460 core

// One tile of the breaking loading picture per instance (LoadingMosaicRenderer; the motion is LoadingMosaic's, in C#).
// The four corners are the tile's place in the picture, 0..1 with Y down; the strip's vertex picks one.
layout (location = 0) in vec4 aCornersTop;    // top-left.xy, top-right.xy
layout (location = 1) in vec4 aCornersBottom; // bottom-left.xy, bottom-right.xy
layout (location = 2) in vec4 aMove;          // offset.xy in canvas units, scale, seam glow
layout (location = 3) in vec4 aTurn;          // spin, tumble, tumble axis (radians), edge light

uniform vec2 uCanvas;
// Canvas units from the eye to the picture: how strongly a tumbling tile's near edge grows
uniform float uFocal;

out vec2 vPicture;
out vec2 vTile;
flat out vec2 vTileSize;
// seam glow, edge light, facing (negative: the tile shows its back)
flat out vec3 vLook;
flat out float vShade;

void main()
{
    vec2 corners[4] = vec2[4](aCornersTop.xy, aCornersTop.zw, aCornersBottom.xy, aCornersBottom.zw);
    vec2 corner = corners[gl_VertexID];
    vec2 middle = (corners[0] + corners[1] + corners[2] + corners[3]) * 0.25;
    vec2 local = (corner - middle) * uCanvas;

    // Tumble about an axis lying in the picture, then spin in the picture's plane
    vec2 axis = vec2(cos(aTurn.z), sin(aTurn.z));
    vec2 across = vec2(-axis.y, axis.x);
    float side = dot(local, across);
    float tumbleCos = cos(aTurn.y);
    float tumbleSin = sin(aTurn.y);
    vec3 turned = vec3(axis * dot(local, axis) + across * (side * tumbleCos), side * tumbleSin);
    mat2 spin = mat2(cos(aTurn.x), sin(aTurn.x), -sin(aTurn.x), cos(aTurn.x));
    turned.xy = spin * turned.xy;
    turned *= aMove.z;

    vec2 place = middle * uCanvas + aMove.xy + turned.xy * (uFocal / (uFocal + turned.z));
    gl_Position = vec4(place.x / uCanvas.x * 2.0 - 1.0, 1.0 - place.y / uCanvas.y * 2.0, 0.0, 1.0);

    vPicture = vec2(corner.x, 1.0 - corner.y);
    vTile = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    vTileSize = vec2(length((corners[1] - corners[0]) * uCanvas) + length((corners[3] - corners[2]) * uCanvas),
                     length((corners[2] - corners[0]) * uCanvas) + length((corners[3] - corners[1]) * uCanvas)) * 0.5 * aMove.z;

    // The light comes from the upper left: a face leaning toward it brightens, one leaning away darkens
    vec2 lean = spin * (across * -tumbleSin) * sign(tumbleCos);
    vShade = clamp(1.0 + 0.55 * dot(lean, vec2(-0.55, -0.83)), 0.5, 1.5);
    vLook = vec3(aMove.w, aTurn.w, tumbleCos);
}
