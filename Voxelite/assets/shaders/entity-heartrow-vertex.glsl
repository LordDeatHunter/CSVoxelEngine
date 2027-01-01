#version 460 core
// The mobs' heart rows (EntityHealthbarRenderer), built here from the vertex id with no vertex buffer: one draw of
// 6 vertices per heart quad, every row's empty shells first and then every row's fills, rows far to near. Each row
// is (3 + uHearts) floats in the buffer: its center x, y, z, then each heart's fill (EntityHealthbarRenderer.HeartFills).
// The quad math is the one the CPU used to write per vertex, term for term. Drawn with entity-healthbar-fragment.glsl.
layout (std430, binding = 4) readonly buffer HeartRows { float rows[]; };

uniform mat4 uVP;
uniform vec3 uCameraPos;
// The camera-facing billboard basis (Vector3Utils.BillboardBasis)
uniform vec3 uRight;
uniform vec3 uUp;
// MobConfig.EntityHeartSizeBlocks
uniform float uSize;
uniform int uHearts;
uniform int uRowCount;
// The sprite's drawn u range (the 1px side padding cropped off, like the HUD hearts)
uniform vec2 uHeartU;

out vec2 fUv;
flat out uint fLayer;
out vec4 fTint;
out float fDist;

// The billboard batches' winding: bottom-left, top-left, top-right, bottom-right, as two triangles
const int CornerOfVertex[6] = int[6](0, 1, 2, 0, 2, 3);
const vec2 CornerSign[4] = vec2[4](vec2(-1.0, -1.0), vec2(-1.0, 1.0), vec2(1.0, 1.0), vec2(1.0, -1.0));

void main() {
    int quad = gl_VertexID / 6;
    vec2 corner = CornerSign[CornerOfVertex[gl_VertexID % 6]];
    int heart = quad % uHearts;
    int row = quad / uHearts;
    // 0: the empty shell (layer 0), 1: the fill over it (layer 1)
    int pass = row / uRowCount;
    int at = (row % uRowCount) * (3 + uHearts);
    vec3 center = vec3(rows[at], rows[at + 1], rows[at + 2]);
    vec3 heartCenter = center + uRight * ((float(heart) - float(uHearts - 1) * 0.5) * uSize);

    float width = uSize;
    float uMax = uHeartU.y;
    vec3 quadCenter = heartCenter;
    if (pass == 1) {
        // A left-aligned overlay cropped to the heart's fill; an empty heart has none, so its quad collapses
        float fill = rows[at + 3 + heart];
        if (fill <= 0.0) {
            gl_Position = vec4(2.0, 2.0, 2.0, 1.0);
            fUv = vec2(0.0);
            fLayer = 1u;
            fTint = vec4(1.0);
            fDist = 0.0;
            return;
        }
        width = uSize * fill;
        quadCenter = heartCenter + uRight * ((width - uSize) * 0.5);
        uMax = uHeartU.x + (uHeartU.y - uHeartU.x) * fill;
    }

    vec3 world = quadCenter + uRight * (corner.x * (width * 0.5)) + uUp * (corner.y * (uSize * 0.5));
    gl_Position = uVP * vec4(world, 1.0);
    // V=0 is the image top (rows upload top-first), so the quad top takes V=0, exactly like the HUD hearts
    fUv = vec2(corner.x < 0.0 ? uHeartU.x : uMax, corner.y < 0.0 ? 1.0 : 0.0);
    fLayer = uint(pass);
    fTint = vec4(1.0);
    fDist = distance(world, uCameraPos);
}
