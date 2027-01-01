#version 460 core
layout (location = 0) in vec3 vPos;
layout (location = 1) in vec4 vColor;
layout (location = 2) in vec2 vTex;
layout (location = 5) in uint vNormalBits; // Vertex.Normal: the face index in bits 0-2, 6 = off the axes
layout (location = 7) in uint vLayer; // array-texture slice (Vertex.Layer)
layout (location = 8) in uint vNormalOct; // Vertex.SetModelNormal: the octahedral normal of face 6

uniform mat4 uModel;
uniform mat4 uProjection;
// A figure's light (CharacterFigureRenderer): the direction toward it on the canvas (y down, z toward the viewer) and how
// much a face turned away loses. All 0 on every other draw, which stays unlit.
uniform vec4 uLight;

out vec4 fColor;
out vec2 fTexCoord;
flat out uint fLayer;

// Chunk.CubeFaces' normals, and Vertex.SetModelNormal's unfolded (test-vertex.glsl has the same).
vec3 ModelNormal()
{
    int face = int(vNormalBits & 7u);
    if (face != 6)
        return face == 0 ? vec3(0.0, 0.0, -1.0)
            : face == 1 ? vec3(0.0, 0.0, 1.0)
            : face == 2 ? vec3(-1.0, 0.0, 0.0)
            : face == 3 ? vec3(1.0, 0.0, 0.0)
            : face == 4 ? vec3(0.0, 1.0, 0.0) : vec3(0.0, -1.0, 0.0);
    vec2 p = vec2(vNormalOct & 255u, vNormalOct >> 8u) / 127.5 - 1.0;
    vec3 n = vec3(p, 1.0 - abs(p.x) - abs(p.y));
    if (n.z < 0.0)
        n.xy = (1.0 - abs(p.yx)) * sign(p);
    return n;
}

void main()
{
    gl_Position = uProjection * uModel * vec4(vPos, 1.0);
    fColor = vColor;
    if (uLight.w > 0.0)
    {
        // The figure's depth is squeezed, so its normals need the inverse transpose
        vec3 n = normalize(transpose(inverse(mat3(uModel))) * ModelNormal());
        fColor.rgb *= 1.0 - uLight.w * (0.5 - 0.5 * dot(n, uLight.xyz));
    }
    fTexCoord = vTex;
    fLayer = vLayer;
}
