#version 460 core

// A tile of the breaking loading picture: its piece of the picture with lit and shaded edges, a glowing seam while
// the crack runs through it, and a plain dark back when it has tumbled over.
in vec2 vPicture;
in vec2 vTile;
flat in vec2 vTileSize;
flat in vec3 vLook;
flat in float vShade;

uniform sampler2D uPicture;
// Width of a tile's edge in canvas units
uniform float uEdge;

out vec4 FragColor;

const vec3 SeamColor = vec3(1.0, 0.86, 0.56);
const vec3 BackColor = vec3(0.34, 0.31, 0.33);

void main()
{
    float seam = vLook.x;
    float edgeLight = vLook.y;
    bool back = vLook.z < 0.0;

    vec2 fromNear = vTile * vTileSize;
    vec2 fromFar = (1.0 - vTile) * vTileSize;
    float lit = max(step(fromNear.x, uEdge), step(fromNear.y, uEdge));
    float shaded = max(step(fromFar.x, uEdge), step(fromFar.y, uEdge)) * (1.0 - lit);
    float rim = max(lit, shaded);

    vec3 color = back ? BackColor : texture(uPicture, vPicture).rgb;
    color *= mix(1.0, vShade, edgeLight);
    color += lit * edgeLight * (back ? 0.08 : 0.16);
    color *= 1.0 - shaded * edgeLight * 0.4;
    color = mix(color, SeamColor, rim * seam * 0.9);
    FragColor = vec4(color, 1.0);
}
