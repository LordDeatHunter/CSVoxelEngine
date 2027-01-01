#version 460 core
layout (location = 0) in vec3 vPosition;
// Only the alpha is read: a swaying vertex's sway weight (Vertex.SwayWeight, see test-vertex.glsl).
layout (location = 1) in vec4 vColor;
layout (location = 2) in vec2 vTexCoord;
layout (location = 5) in uint vNormalBits; // Vertex.Normal + LightTint; sway is bit 5
layout (location = 7) in uint vLayer; // array-texture slice (Vertex.Layer)
layout (location = 8) in uint vWaterSurface; // Vertex.WaterSurface; read for a rooted plant's StemCode alone

#ifdef CHUNK_DRAW
// Pooled chunk draws: one glMultiDrawElementsIndirect per pass, per-draw data in the ChunkInfo
// SSBO picked by gl_DrawID (ChunkDrawBatch). Chunk model matrices are pure translations. The occupancy is the
// occlusion cull's (hiz-cull-compute.glsl).
struct ChunkDraw { vec4 originAndAlpha; uvec4 occupancy; };
layout (std430, binding = 0) readonly buffer ChunkInfo { ChunkDraw draws[]; };
uniform mat4 uViewProj;
uniform int uDrawBase;
#define TO_WORLD(p) ((p) + chunkOrigin)
#else
uniform mat4 uLightMVP;
uniform mat4 uModel;
// Instanced entity casters (EntityInstanceBatch): with uInstanced set, the light MVP comes from the draw's record at
// gl_BaseInstance + gl_InstanceID (its mvp) instead of uLightMVP, and with it how far the body has come apart (its
// dissolve, whose heights need its model). The same buffer and layout as test-vertex.glsl's.
// No entity vertex sways, so the sway block's TO_WORLD never needs the record's model.
struct EntityInstance { mat4 model; mat4 mvp; vec4 lightAlpha; vec4 statusTint; vec4 championAura; vec4 look; vec4 paint; vec4 wither; vec4 dissolve; vec4 edge; };
layout (std430, binding = 3) readonly buffer EntityInstances { EntityInstance instances[]; };
uniform int uInstanced;
flat out vec4 fDissolve;
out float fHeight;
#define TO_WORLD(p) ((uModel * vec4((p), 1.0)).xyz)
#endif
uniform float uTime;
uniform float uSwayStrength;
uniform vec2 uWind;       // downwind direction * WindLean (Wind.Direction)
uniform vec2 uWindOffset; // Wind.Offset(time, WindGustSpeed): how far the gusts have rolled

out vec2 fTexCoord;
flat out uint fLayer;

// Flora push (FloraPushField): the bodies whose plants lean away from them. uFloraPushAt = middle x, feet y, middle z,
// radius; uFloraPushBody = height, strength; uFloraPushBounds = the ground any of them reaches, lowest x and z then
// highest; uFloraPushShape = reach past the radius, fade over a gap above or below, lean and press as shares of the
// plant's height. Twin: FloraPush.Offset. Kept byte for byte in step between test-vertex.glsl and shadow-vertex.glsl.
const int MaxFloraPushes = 16;
uniform int uFloraPushCount;
uniform vec4 uFloraPushBounds;
uniform vec4 uFloraPushShape;
uniform vec4 uFloraPushAt[MaxFloraPushes];
uniform vec4 uFloraPushBody[MaxFloraPushes];

// How far a rooted plant's vertex at local moves; its mesh starts at origin in the world, kept apart so nothing is lost
// far out. code is its StemCode: the plant leans by where its stem stands, the middle of its cell, never by where the
// vertex is.
vec3 FloraPush(vec3 local, vec3 origin, float weight, uint code) {
    vec2 stem = floor(local.xz + vec2(code & 31u, (code >> 5u) & 31u) / 16.0 - 1.0) + 0.5;
    vec2 ground = origin.xz + stem;
    if (any(lessThan(ground, uFloraPushBounds.xy)) || any(greaterThan(ground, uFloraPushBounds.zw))) return vec3(0.0);
    float height = float(((code >> 10u) & 15u) + 1u) / 8.0;
    float root = origin.y + local.y - height * sqrt(weight);
    vec2 lean = vec2(0.0);
    float press = 0.0;
    for (int i = 0; i < uFloraPushCount; i++) {
        vec4 body = uFloraPushAt[i];
        vec2 away = (origin.xz - body.xz) + stem;
        float dist = length(away);
        if (dist >= body.w + uFloraPushShape.x) continue;
        float gap = max(max(body.y - (root + height), root - (body.y + uFloraPushBody[i].x)), 0.0);
        float share = (1.0 - smoothstep(body.w, body.w + uFloraPushShape.x, dist))
            * (1.0 - smoothstep(0.0, uFloraPushShape.y, gap)) * uFloraPushBody[i].y;
        // Inside the body the lean shrinks to nothing at its middle, so it turns over smoothly as the body passes
        lean += away / max(dist, body.w) * share;
        press = max(press, share);
    }
    lean /= max(length(lean), 1.0);
    return vec3(lean.x * uFloraPushShape.z, -press * uFloraPushShape.w, lean.y * uFloraPushShape.z) * (weight * height);
}

void main() {
    // Bit 5 flags a swaying vertex, whose alpha is then its sway weight: uniform on canopy
    // leaves, eased from nothing at a rooted plant's base to full at its tip (Vertex.SwayWeight).
    bool swaying = (vNormalBits & 32u) != 0u;
    // A closed-style canopy leaf's opaque-foliage flag (253) sways at full weight, as in test-vertex.glsl
    bool opaqueFoliage = int(vColor.a * 255.0 + 0.5) == 253;
    float vSway = swaying ? (opaqueFoliage ? 1.0 : vColor.a) : 0.0;
#ifdef CHUNK_DRAW
    vec3 chunkOrigin = draws[uDrawBase + gl_DrawID].originAndAlpha.xyz;
#endif
    // Canopy wind, shaderpack-style: broad sine waves rolling over world XZ breathe whole
    // crowns at once instead of jittering single blocks (per-block offsets would crack the
    // voxel seams). Wavelengths span many blocks, so neighboring verts shear by ~a texel
    // while the canopy visibly sways; amplitude peaks under a tenth of a block.
    // Kept byte for byte in step with test-vertex.glsl, or leaf shadows would drift away
    // from the leaves that cast them.
    vec3 displaced = vPosition;
    if (vSway > 0.001 && uSwayStrength > 0.001) {
        vec3 anchor = TO_WORLD(vPosition);
        // The gust wave is sampled at the anchor carried back by the wind's traveled offset
        // (Wind.Offset, bounded), so gusts roll downwind while the phase rate stays the same
        // anywhere in the world; Wind.GustPhase is the C# twin.
        vec2 ga = anchor.xz - uWindOffset;
        float gust = 0.6 + 0.4 * sin(uTime * 0.5 + ga.x * 0.08 + ga.y * 0.06);
        float w1 = sin(uTime * 1.6 + anchor.x * 0.45 + anchor.z * 0.28);
        float w2 = sin(uTime * 2.7 + anchor.z * 0.62 - anchor.x * 0.19 + 1.3);
        // TO_WORLD is a pure translation for chunks, so a world-space offset applies to local coords as-is.
        // uWind is the downwind direction scaled by WindLean, so its length is the lean at full gust.
        displaced += (vec3(w1 * 0.055 + w2 * 0.028, (w1 + w2) * 0.018, w2 * 0.055 - w1 * 0.028)
            + vec3(uWind.x, 0.0, uWind.y)) * (vSway * uSwayStrength * gust);
    }
    // A plant standing in the ground (Vertex.IsRooted: it sways, is not submerged and has a StemCode) leans away from bodies
    if (uFloraPushCount > 0 && (vNormalBits & 40u) == 32u && vWaterSurface != 0u && vSway > 0.0) {
        // TO_WORLD is a pure translation for chunks, as for the sway
        displaced += FloraPush(vPosition, TO_WORLD(vec3(0.0)), vSway, vWaterSurface);
    }
#ifdef CHUNK_DRAW
    gl_Position = uViewProj * vec4(TO_WORLD(displaced), 1.0);
#else
    mat4 lightMvp = uLightMVP;
    fDissolve = vec4(0.0);
    fHeight = 0.0;
    if (uInstanced != 0) {
        EntityInstance inst = instances[gl_BaseInstance + gl_InstanceID];
        lightMvp = inst.mvp;
        fDissolve = inst.dissolve;
        fHeight = (inst.model * vec4(displaced, 1.0)).y;
    }
    gl_Position = lightMvp * vec4(displaced, 1.0);
#endif
    fTexCoord = vTexCoord;
    fLayer = vLayer;
}
