#version 460 core
layout (location = 0) in vec3 vPosition;
// rgb: shade (times the biome tint on a bit-4 face). Alpha: on a swaying vertex (bit 5) its sway
// weight (Vertex.SwayWeight: 255 on canopy leaves, 0 at a plant's root up to 255 at its tip), except
// 253, which no weight encodes to: the opaque-foliage flag (Vertex.OpaqueFoliageAlpha) of a canopy leaf
// meshed in a closed (fast or balanced) leaf style, which sways at full weight; otherwise 254 flags water, 253 opaque
// foliage (far LOD crowns) and 255 everything else.
layout (location = 1) in vec4 vColor;
layout (location = 2) in vec2 vTexCoord;
layout (location = 3) in float vSun;
layout (location = 4) in float vBlock;
// Vertex.Normal (low byte) + Vertex.LightTint (high byte) as one integer ushort: face in
// bits 0-2, submerged 3, biome tint 4, leaf sway 5, the 10-bit block-light tint code in 6-15.
layout (location = 5) in uint vNormalBits;
layout (location = 7) in uint vLayer; // array-texture slice (Vertex.Layer)
layout (location = 8) in uint vWaterSurface; // Vertex.WaterSurface (on a rooted plant its StemCode)

#ifdef CHUNK_DRAW
// Pooled chunk draws: one glMultiDrawElementsIndirect per pass, per-draw data in the ChunkInfo
// SSBO picked by gl_DrawID (ChunkDrawBatch). Chunk model matrices are pure translations. The occupancy is the
// occlusion cull's (hiz-cull-compute.glsl).
struct ChunkDraw { vec4 originAndAlpha; uvec4 occupancy; };
layout (std430, binding = 0) readonly buffer ChunkInfo { ChunkDraw draws[]; };
uniform mat4 uViewProj;
uniform int uDrawBase;
#define TO_WORLD(p) ((p) + chunkOrigin)
// A battle tower trembling before it collapses (TowerTremble): xyz = its center column's x and z and its radius, w = the
// height it stands still at; the sway is how far it leans per block above that.
uniform vec4 uTrembleAt;
uniform vec2 uTrembleSway;

// Linear in the height, so quads of any size over one wall lean alike and no seam opens.
vec3 Tremble(vec3 p) {
    vec2 across = p.xz - uTrembleAt.xy;
    if (dot(across, across) > uTrembleAt.z * uTrembleAt.z) return vec3(0.0);
    vec2 lean = uTrembleSway * max(p.y - uTrembleAt.w, 0.0);
    return vec3(lean.x, 0.0, lean.y);
}
#else
uniform mat4 uMVP;
uniform mat4 uModel;
uniform float uAlpha;
// Entity meshes are static meshes drawn at many positions, so their light cannot be baked into
// the vertices: RenderManager.SetDrawUniforms sets it per draw from EntityLight.Sample.
uniform float uEntitySun;
uniform float uEntityBlock;
// Palette slot of the block light at the entity's cell (EntityLightSample.Tint).
uniform int uEntityTint;
// Per-draw tint of a standalone copy of a biome-tinted block (break debris): one cached mesh
// is drawn at many cells, so the tint cannot ride its rgb. White for every other draw
// (RenderManager.InitWorldProgram sets the default; the chunk program never reads it).
uniform vec3 uBiomeTint;
// The per-body look (RenderManager.SetDrawLook): hit flash, status tint and champion aura, handed to the fragment
// stage.
uniform float uHitFlash;
uniform vec4 uStatusTint;
uniform vec4 uChampionAura;
flat out float fHitFlash;
flat out vec4 fStatusTint;
flat out vec4 fChampionAura;
// A body's decay (BodyDecay), instanced draws alone; a plain draw has none.
flat out vec4 fWither;
flat out vec4 fDissolve;
flat out vec4 fEdge;
flat out float fOvergrowth;
out float fTip; // how far out from its part's pivot the vertex is, 1 at the part's reach
// Instanced entity draws (EntityInstanceBatch): with uInstanced set, the model and MVP matrices, the light, the alpha
// and the look above come from the draw's record at gl_BaseInstance + gl_InstanceID instead of the uniforms. The
// layout is EntityInstance's, byte for byte, and shadow-vertex.glsl declares the same buffer.
struct EntityInstance { mat4 model; mat4 mvp; vec4 lightAlpha; vec4 statusTint; vec4 championAura; vec4 look; vec4 paint; vec4 wither; vec4 dissolve; vec4 edge; };
layout (std430, binding = 3) readonly buffer EntityInstances { EntityInstance instances[]; };
uniform int uInstanced;
// 1 on what a wave spills onto the land and throws up a wall (ShoreSheetPass), which the fragment stage shapes
uniform int uShoreSheet;
#define TO_WORLD(p) ((entityModel * vec4((p), 1.0)).xyz)
#endif
#ifdef CHUNK_DRAW
const int uShoreSheet = 0;
#endif
uniform float uTime;
uniform float uSwayStrength;
uniform vec2 uWind;       // downwind direction * WindLean (Wind.Direction)
uniform vec2 uWindOffset; // Wind.Offset(time, WindGustSpeed): how far the gusts have rolled
uniform vec3 uCameraPos;
// Atlas slice of the lava tile (RenderManager.InitWorldProgram): picks lava's own swell.
uniform float uLavaLayer;
// The oil tile's layer (blocks/fluids/oil.json): its fluid quads take the calm OilWaveHeight swell
uniform float uOilLayer;
// Linear block-light colors by palette slot (BlockLightPalette.Linear); slot 0 is the default
// warm torch color.
uniform vec3 uBlockLightPalette[8];

out vec4 fColor;
out vec2 fTexCoord;
flat out uint fLayer;
out float fSun;
out float fBlock;
// Linear color of the block light reaching this vertex (smooth: a corner blend of two slots).
out vec3 fBlockTint;
out vec3 fNormal;
// The tile's u and v directions in world space, for the reflective tiles' normal maps. Flat
// because they are constant per face, like the normal they complete.
flat out vec3 fTangent;
flat out vec3 fBitangent;
out vec3 fWorldPos;
out float fSubmerged;
flat out float fAlpha;
// BiomeTint.Gain on a biome-tinted face (Vertex.Normal bit 4), 1 everywhere else.
flat out float fTintGain;
// 1 on a leaf-sway face (Vertex.Normal bit 5: canopy leaves and rooted plants), 0 everywhere else.
// The fragment stage lights these through from behind (the leaf backlight).
flat out float fSwayFlag;
// World Y of the water surface above a submerged face (0 elsewhere, decoding far below any
// face).
flat out float fWaterSurfaceY;
// Water flow on fluid quads (Vertex.EncodeWaterFlow): xy = flow direction * strength, z = falling
// flag. Deliberately NOT flat: the mesher bakes one code per corner and neighboring cells share
// their corner codes (FluidFlow.Corner), so the interpolated flow is continuous across cells.
// On a fraying fall z is 2 (whole) to 3 (gone) instead.
out vec3 fWaterFlow;
#ifndef CHUNK_DRAW
// Fluid thrown up out of its surface (Vertex.Thrown): 1 + how far it has torn into foam, 0 on everything else
out float fThrown;
#endif

// Four directional sines: the sum stays under 0.09 blocks so a full cell's surface (8/9) never
// pokes out of its block. Duplicated verbatim in test-fragment.glsl's WaveSlope for the analytic normal.
float WaveHeight(vec2 p, float t) {
    return 0.035 * sin(dot(p, vec2(0.9, 0.4)) * 0.9 + t * 1.6)
         + 0.025 * sin(dot(p, vec2(-0.5, 0.85)) * 1.4 + t * 2.1)
         + 0.015 * sin(dot(p, vec2(0.3, -0.95)) * 2.6 + t * 2.9)
         + 0.010 * sin(dot(p, vec2(-0.8, -0.6)) * 4.1 + t * 3.7);
}

// Lava's swell: broader, lower-frequency and slower than water's so molten rock heaves in thick
// blobs instead of rippling. The amplitudes sum to 0.088, under the same 0.09 ceiling as
// WaveHeight. Its derivative is duplicated verbatim in test-fragment.glsl's LavaWaveSlope.
float LavaWaveHeight(vec2 p, float t) {
    return 0.040 * sin(dot(p, vec2(0.8, 0.6)) * 0.35 + t * 0.35)
         + 0.025 * sin(dot(p, vec2(-0.6, 0.8)) * 0.55 + t * 0.5)
         + 0.015 * sin(dot(p, vec2(0.2, -0.98)) * 0.9 + t * 0.7)
         + 0.008 * sin(dot(p, vec2(-0.9, -0.4)) * 1.5 + t * 0.9);
}

// Oil's swell: calm and heavy, two broad, slow, shallow sines that sum to 0.03 (well under WaveHeight's 0.09
// ceiling), so a pool lies nearly still. Its derivative is duplicated verbatim in test-fragment.glsl's OilWaveSlope.
float OilWaveHeight(vec2 p, float t) {
    return 0.018 * sin(dot(p, vec2(0.7, 0.71)) * 0.3 + t * 0.25)
         + 0.012 * sin(dot(p, vec2(-0.85, 0.53)) * 0.5 + t * 0.35);
}

// The shores round the eye (ShoreField) and the waves that run up them, one definition for the fluid and for the ground: the
// block down to ShoreEnd is byte for byte the same in test-vertex.glsl and test-fragment.glsl.
//   Shore s = ShoreAt(p.xz);                      where the shore is; nothing there when s.strength is 0
//   ShoreWave w = ShoreWaveAt(s, p.xz, 0.0);      the wave running now (1.0 the one before it, and so on)
// A point has the wave over it while s.dist > w.front. Everything is a function of the world's x and z and of uTime.
const int MaxShoreFluids = 8;
const float ShoreSize = 256.0;                // ShoreField.Size
const float ShoreMostClimb = 1.95;            // within the two blocks of wall ShoreSheetPass covers
const float ShoreUp = 0.34;                   // the share of its time on the land a wave runs up, the rest it slides back
uniform sampler2D uShoreMap;                  // a texel a column, wrapping: distance, strength, spill
uniform sampler2D uShoreLevel;                // level * 8 + fluid of the nearest surface
uniform vec4 uShoreEye;                       // the eye's x and z, and where the waves fade out from it
uniform float uShoreSwell;                    // 1, and more in bad weather
uniform vec4 uShoreWaves[MaxShoreFluids];     // seconds from wave to wave, blocks out it rises, blocks in it spills, crest height
uniform vec4 uShoreWash[MaxShoreFluids];      // the shares of that time by which it is at the edge and back again, foam, blocks up a wall
uniform vec4 uShoreBody[MaxShoreFluids];      // x: how thick the sheet it spills lies, blocks; 0 a film
uniform float uShoreSheetLift;                // how far over the land the sheet a wave spills lies

struct Shore {
    float dist;      // blocks to the edge: above 0 out on the fluid, under 0 in on the land; the corners rounded
    float strength;  // 0 none .. 1, by the size of the body and the distance from the eye
    float spill;     // 1 where the land is level with the fluid, so a wave washes over it, 0 where it washes up a wall
    float level;     // the row of the surface's cells: the fluid stands 8/9 into it, level land ends at level + 1
    int fluid;       // its number (ShoreFluids)
};

struct ShoreWave {
    float front;     // where its front is, in blocks to the edge as Shore.dist
    float reach;     // how far in it gets, blocks
    float climb;     // how far up a wall it gets, blocks over the surface (ShoreSurface)
    float up;        // how much of its reach and climb it has now, 0..1: up and back again
    float power;     // how strong it is, 0..1 (more in bad weather)
    float height;    // how much of its height stands, 0..1
    float phase;     // its time, 0..1; at the edge at uShoreWash.x, back at .y
    float age;       // seconds since it was back at the edge, under 0 before that
    float number;    // which wave it is
};

float ShoreHash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float ShoreNoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(ShoreHash(i), ShoreHash(i + vec2(1.0, 0.0)), f.x),
               mix(ShoreHash(i + vec2(0.0, 1.0)), ShoreHash(i + vec2(1.0, 1.0)), f.x), f.y);
}

Shore ShoreAt(vec2 p) {
    Shore s = Shore(0.0, 0.0, 0.0, 0.0, 0);
    float fade = 1.0 - smoothstep(uShoreEye.z, uShoreEye.w, distance(p, uShoreEye.xy));
    if (fade <= 0.0) return s;
    // No waves here, or too far out for any
    vec2 near = textureLod(uShoreMap, p / ShoreSize, 0.0).rg;
    if (near.g <= 0.0 || near.r > 8.5) return s;
    // A cubic B-spline of the columns in four taps: a staircase of blocks becomes one loose curve
    vec2 at = p - 0.5;
    vec2 f = fract(at);
    at -= f;
    vec2 g = 1.0 - f;
    vec2 w0 = g * g * g / 6.0;
    vec2 w1 = 2.0 / 3.0 - 0.5 * f * f * (2.0 - f);
    vec2 w2 = 2.0 / 3.0 - 0.5 * g * g * (2.0 - g);
    vec2 w3 = f * f * f / 6.0;
    vec2 low = w0 + w1;
    vec2 high = w2 + w3;
    vec2 a = (at - 0.5 + w1 / low) / ShoreSize;
    vec2 b = (at + 1.5 + w3 / high) / ShoreSize;
    vec3 v = (textureLod(uShoreMap, a, 0.0).rgb * low.x + textureLod(uShoreMap, vec2(b.x, a.y), 0.0).rgb * high.x) * low.y
           + (textureLod(uShoreMap, vec2(a.x, b.y), 0.0).rgb * low.x + textureLod(uShoreMap, b, 0.0).rgb * high.x) * high.y;
    float surface = texelFetch(uShoreLevel, ivec2(floor(p)) & (int(ShoreSize) - 1), 0).r;
    s.dist = v.r;
    s.strength = v.g * fade;
    s.spill = v.b;
    s.level = floor(surface / float(MaxShoreFluids));
    s.fluid = int(surface - s.level * float(MaxShoreFluids));
    return s;
}

// The way from the shore out onto the fluid at p, unit length or 0
vec2 ShoreOut(vec2 p) {
    const vec2 e = vec2(1.0, 0.0);
    vec2 d = vec2(textureLod(uShoreMap, (p + e.xy) / ShoreSize, 0.0).r - textureLod(uShoreMap, (p - e.xy) / ShoreSize, 0.0).r,
                  textureLod(uShoreMap, (p + e.yx) / ShoreSize, 0.0).r - textureLod(uShoreMap, (p - e.yx) / ShoreSize, 0.0).r);
    float l = length(d);
    return l > 1e-3 ? d / l : vec2(0.0);
}

// The wave at p that is `back` waves older than the one running. They come at other times and strengths along the shore, and no
// two alike; a wave begins and ends with nothing of it standing, so the change from one to the next never shows.
ShoreWave ShoreWaveAt(Shore s, vec2 p, float back) {
    vec4 waves = uShoreWaves[s.fluid];
    vec4 wash = uShoreWash[s.fluid];
    float turn = uTime / waves.x + 0.9 * ShoreNoise(p * 0.02) + 0.12 * ShoreNoise(p * 0.1 + 40.0);
    float number = floor(turn) - back;
    ShoreWave w;
    w.phase = fract(turn);
    w.age = (fract(turn) + back - wash.y) * waves.x;
    w.number = mod(number, 4096.0);
    float own = ShoreHash(vec2(w.number, 7.0));
    w.power = s.strength * uShoreSwell * mix(0.5, 1.0, own)
            * mix(0.55, 1.0, ShoreNoise(p * 0.11 + vec2(mod(number, 64.0) * 7.3, 3.1)));
    w.reach = waves.z * w.power * s.spill * mix(0.7, 1.15, ShoreNoise(p * 0.6 + vec2(3.7, mod(number, 64.0) * 5.9)));
    // An uneven edge: tongues within the slower rise and fall of the wave along the wall
    w.climb = (1.0 - s.spill) * min(ShoreMostClimb, wash.w * w.power
            * mix(0.5, 1.2, 0.6 * ShoreNoise(p * 0.8 + vec2(11.3, mod(number, 64.0) * 4.7)) + 0.4 * ShoreNoise(p * 2.7 + mod(number, 64.0))));
    w.up = 0.0;
    if (back > 0.5) {
        w.front = 0.0;
        w.height = 0.0;
    } else if (w.phase < wash.x) {
        float t = w.phase / wash.x;
        w.front = waves.y * (1.0 - t * mix(0.75, 1.0, t));
        w.height = smoothstep(0.0, 0.55, t);
    } else {
        // Up fast and slowing, then back slowly at first
        float t = clamp((w.phase - wash.x) / (wash.y - wash.x), 0.0, 1.0);
        float up = min(t / ShoreUp, 1.0);
        float down = smoothstep(ShoreUp, 1.0, t);
        w.up = (1.0 - (1.0 - up) * (1.0 - up)) * (1.0 - down);
        w.front = -w.reach * w.up;
        w.height = 1.0 - down;
    }
    return w;
}

// The height of the still surface. A wall is wet by the wave up to ShoreSurface(s) + w.climb * w.up
float ShoreSurface(Shore s) {
    return s.level + 8.0 / 9.0;
}

// How far in over the top of a wall that ends at height y the wave stands, blocks; under 0 when it does not get up there
float ShoreOver(Shore s, ShoreWave w, float y) {
    return (ShoreSurface(s) + w.climb * w.up - y) * 0.9;
}

// How far the wave lifts the fluid at dist from the edge, blocks: steep before the crest, a long back behind it
float ShoreLift(ShoreWave w, Shore s, float dist) {
    float behind = dist - w.front;
    float across = behind / (behind < 0.0 ? 0.45 : 1.3);
    return uShoreWaves[s.fluid].w * w.power * w.height * exp(-across * across);
}

// How far behind the wave's front p is, blocks, under 0 before it: on the fluid and level land, on a wall's top or up its face
float ShoreBehind(Shore s, ShoreWave w, vec3 p, bool onWall) {
    if (onWall) return ShoreSurface(s) + w.climb * w.up - p.y;
    if (p.y - s.level > 1.7) return ShoreOver(s, w, floor(p.y)) + s.dist;
    return s.dist - w.front;
}

// How thick the sheet lies at p, blocks: round at its front and at the ends of the land it can lie on
float ShoreThick(Shore s, ShoreWave w, vec3 p, bool onWall) {
    float t = clamp(ShoreBehind(s, w, p, onWall) / 0.45, 0.0, 1.0);
    float ends = onWall ? 1.0 : p.y - s.level > 1.7 ? smoothstep(0.0, 0.3, -s.dist) : smoothstep(0.5, 0.9, s.spill);
    return uShoreBody[s.fluid].x * sqrt(t * (2.0 - t)) * ends * smoothstep(0.0, 0.3, w.up);
}
// ShoreEnd

#ifndef CHUNK_DRAW
// Where a corner of a drop that a strong wave throws off a wall is, from the drop's place at the foot of the wall: up out of the
// climbing sheet and back into the fluid. No size while it does not fly.
vec3 ShoreDrop(vec3 at, float seed, vec2 corner) {
    Shore s = ShoreAt(at.xz);
    if (s.strength <= 0.0) return vec3(0.0);
    ShoreWave w = ShoreWaveAt(s, at.xz, 0.0);
    vec4 r = vec4(ShoreHash(vec2(seed * 97.0, w.number)), ShoreHash(vec2(seed * 57.0 + 3.0, w.number)),
                  ShoreHash(vec2(seed * 31.0 + 5.0, w.number)), ShoreHash(vec2(seed * 73.0 + 9.0, w.number)));
    // A fluid that does not break into foam is too lazy to splash
    float strong = smoothstep(0.4, 0.8, w.power) * (1.0 - s.spill) * uShoreWash[s.fluid].z;
    float t = (w.phase - uShoreWash[s.fluid].x) * uShoreWaves[s.fluid].x - 0.1 - 0.4 * r.x;
    if (t <= 0.0 || r.y > strong) return vec3(0.0);
    vec2 away = ShoreOut(at.xz);
    float height = 0.4 * w.climb + (1.6 + 2.4 * r.z) * strong * t - 4.5 * t * t;
    if (height < 0.0) return vec3(0.0);
    vec3 offset = vec3(away.x, 0.0, away.y) * (0.06 + (0.3 + 0.9 * r.w) * t) + vec3(-away.y, 0.0, away.x) * ((r.y - 0.4) * t)
                + vec3(0.0, height, 0.0);
    vec3 toEye = normalize(uCameraPos - at - offset);
    vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), toEye) + vec3(1e-4, 0.0, 0.0));
    return offset + (side * corner.x + cross(toEye, side) * corner.y) * (0.04 + 0.05 * r.w);
}
#endif

// Lava stirs (LavaStirField): what moves in the lava heaves its surface. uLavaStirShape = center x, surface y, center
// z, radius; uLavaStirFlow.w = the heave in blocks; uLavaStirHeat.yz = a ring's radius and half width (0 = a disc).
// The same uniforms shade it in test-fragment.glsl.
const int MaxLavaStirs = 16;
uniform int uLavaStirCount;
uniform vec4 uLavaStirShape[MaxLavaStirs];
uniform vec4 uLavaStirFlow[MaxLavaStirs];
uniform vec4 uLavaStirHeat[MaxLavaStirs];
uniform float uLavaStirLevel;
uniform float uLavaStirCeiling; // how far under its cell's top a lifted surface stops

// A stir's weight 0..1 at dist blocks from its center. Twin: LavaStir.Weight, and the copy in test-fragment.glsl.
float LavaStirWeight(float dist, vec4 shape, vec4 heat) {
    if (heat.y > 0.0) {
        float t = clamp(1.0 - abs(dist - heat.y) / heat.z, 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
    float t = clamp(1.0 - dist * dist / (shape.w * shape.w), 0.0, 1.0);
    return t * t;
}

// The summed heave of every stir at world point p, in blocks. Twin: LavaStir.HeightAt.
float LavaStirHeight(vec3 p) {
    float h = 0.0;
    for (int i = 0; i < uLavaStirCount; i++) {
        vec4 shape = uLavaStirShape[i];
        if (abs(p.y - shape.y) > uLavaStirLevel) continue;
        h += uLavaStirFlow[i].w * LavaStirWeight(distance(p.xz, shape.xz), shape, uLavaStirHeat[i]);
    }
    return h;
}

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
    // A closed-style canopy leaf keeps the opaque-foliage flag (253) through to the fragment stage
    bool opaqueFoliage = int(vColor.a * 255.0 + 0.5) == 253;
    float vSway = swaying ? (opaqueFoliage ? 1.0 : vColor.a) : 0.0;
#ifdef CHUNK_DRAW
    vec4 chunkDraw = draws[uDrawBase + gl_DrawID].originAndAlpha;
    vec3 chunkOrigin = chunkDraw.xyz;
    fAlpha = chunkDraw.w;
#else
    mat4 entityModel = uModel;
    mat4 entityMvp = uMVP;
    vec4 entityLight = vec4(uEntitySun, uEntityBlock, float(uEntityTint), uAlpha);
    vec3 paint = vec3(1.0);
    fHitFlash = uHitFlash;
    fStatusTint = uStatusTint;
    fChampionAura = uChampionAura;
    vec3 biomeTint = uBiomeTint;
    fWither = vec4(0.0);
    fDissolve = vec4(0.0);
    fEdge = vec4(0.0);
    fOvergrowth = 0.0;
    fTip = 1.0;
    if (uInstanced != 0) {
        EntityInstance inst = instances[gl_BaseInstance + gl_InstanceID];
        entityModel = inst.model;
        entityMvp = inst.mvp;
        entityLight = inst.lightAlpha;
        fHitFlash = inst.look.x;
        biomeTint = inst.look.yzw + 1.0;
        paint += inst.paint.xyz; // a mob's leaves in the local foliage tint (FoliagePaint)
        fStatusTint = inst.statusTint;
        fChampionAura = inst.championAura;
        fWither = inst.wither;
        fDissolve = inst.dissolve;
        fEdge = inst.edge;
        fOvergrowth = inst.paint.w;
        if (inst.dissolve.w > 0.0) fTip = length(vPosition) / inst.dissolve.w;
    }
    fAlpha = entityLight.w;
#endif
    // Canopy wind, shaderpack-style: broad sine waves rolling over world XZ breathe whole
    // crowns at once instead of jittering single blocks (per-block offsets would crack the
    // voxel seams). Wavelengths span many blocks, so neighboring verts shear by ~a texel
    // while the canopy visibly sways; amplitude peaks under a tenth of a block.
    vec3 displaced = vPosition;
    // ponytail: water flag rides in vColor.a (254 = water, 255 = everything else); fColor.a is unused otherwise.
    // A swaying vertex's alpha is its sway weight instead, and water never sways. The other flags
    // (253 opaque foliage, 252 one-sided ice) are not water.
    bool isWater = !swaying && int(vColor.a * 255.0 + 0.5) == 254;
    bool isLava = isWater && abs(float(vLayer) - uLavaLayer) < 0.5;
    bool isOil = isWater && abs(float(vLayer) - uOilLayer) < 0.5;
    // Only true surface vertices move: skirt bottoms, the tops of stacked columns and the
    // integer-height tops of falling water all sit at whole numbers, and displacing those
    // would crack the skin against the floor and against the cell above.
#ifdef CHUNK_DRAW
    const bool thrown = false;
#else
    // Thrown fluid has a normal where other fluid has its flow (face code 6), and is off the surface, so no wave moves it
    bool thrown = isWater && (vNormalBits & 7u) == 6u;
#endif
    if (isWater && !thrown && uShoreSheet == 0 && fract(vPosition.y) > 0.01) {
        // Y-only waves as a pure function of world XZ, so verts sharing an XZ (sloped-top
        // corners, side-face top edges) displace identically and the skin never cracks.
        // Faded out by ~160 blocks: the far LOD sheets sample different XZs, so any
        // displacement there would seam against the chunk water and between LOD levels.
        vec3 anchorW = TO_WORLD(vPosition);
        float wFade = 1.0 - smoothstep(64.0, 160.0, distance(anchorW, uCameraPos));
        displaced.y += (isLava ? LavaWaveHeight(anchorW.xz, uTime)
                      : isOil ? OilWaveHeight(anchorW.xz, uTime) : WaveHeight(anchorW.xz, uTime)) * wFade;
        // A wave coming in to a shore lifts the surface. At the edge it ends level with the sheet that spills over the land
        Shore shore = ShoreAt(anchorW.xz);
        if (shore.strength > 0.0 && abs(anchorW.y - shore.level - 1.0) < 0.5) {
            ShoreWave wave = ShoreWaveAt(shore, anchorW.xz, 0.0);
            float crest = ShoreLift(wave, shore, shore.dist);
            // At a wall it has nowhere to go and piles up
            crest *= 1.0 + 0.8 * wave.up * (1.0 - shore.spill) * (1.0 - smoothstep(0.0, 2.0, shore.dist));
            float top = shore.level + 1.0 + uShoreSheetLift - (anchorW.y - vPosition.y);
            float edge = shore.spill * (1.0 - smoothstep(0.5, 1.5, shore.dist));
            // A thick sheet comes out of a surface that has risen to it
            bool thick = uShoreBody[shore.fluid].x > 0.0;
            if (thick) top += ShoreThick(shore, wave, vec3(anchorW.x, shore.level + 1.0, anchorW.z), false);
            displaced.y = mix(displaced.y + crest, min(displaced.y + crest, top), edge);
            if (thick) displaced.y = mix(displaced.y, top, edge * smoothstep(0.0, 0.3, wave.up));
        }
        // A stir's heave is a function of world XZ too, so the skin holds; a lift stops just short of the cell's top,
        // where footing level with the cell would otherwise show a seam
        if (isLava && uLavaStirCount > 0) {
            float lift = LavaStirHeight(anchorW) * wFade;
            if (lift != 0.0) displaced.y = min(displaced.y + lift, floor(vPosition.y) + 1.0 - uLavaStirCeiling);
        }
    }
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
#ifndef CHUNK_DRAW
    bool drop = uShoreSheet != 0 && vColor.b < 0.5;
    if (drop) displaced += ShoreDrop(TO_WORLD(vPosition), vColor.r, vTexCoord - 0.5);
    else if (uShoreSheet != 0) {
        // A thick sheet stands off what it lies on; its red byte is the share of its thickness here (ShoreSheetPass.AddSheet)
        vec3 at = TO_WORLD(vPosition);
        Shore s = ShoreAt(at.xz);
        if (s.strength > 0.0 && uShoreBody[s.fluid].x > 0.0) {
            uint side = vNormalBits & 7u;
            vec3 off = side == 0u ? vec3(0.0, 0.0, -1.0) : side == 1u ? vec3(0.0, 0.0, 1.0)
                : side == 2u ? vec3(-1.0, 0.0, 0.0) : side == 3u ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0);
            displaced += off * (vColor.r * ShoreThick(s, ShoreWaveAt(s, at.xz, 0.0), at, side < 4u));
        }
    }
#endif
    fWorldPos = TO_WORLD(displaced);
#ifdef CHUNK_DRAW
    // Only where it is drawn: light, shadow and patterns stay on the block
    gl_Position = uViewProj * vec4(fWorldPos + Tremble(fWorldPos), 1.0);
#else
    gl_Position = entityMvp * vec4(displaced, 1.0);
#endif
    // The sway weight is spent here: the fragment stage decodes the exact alpha byte as the
    // water / LOD-foliage flag, so a swaying vertex hands it a plain 255.
    fColor = vec4(vColor.rgb, swaying && !opaqueFoliage ? 1.0 : vColor.a);
    // Vertex.Normal bit 4: biome-tinted face. Mirrors BiomeTint.Gain (4): the gray textureless
    // tiles need a multiplier above 1 to reach grass green, so the vertex rgb carries tint/4 and
    // the fragment scales it back.
    bool biomeTinted = (vNormalBits & 16u) != 0u;
    fTintGain = biomeTinted ? 4.0 : 1.0;
    fSwayFlag = swaying ? 1.0 : 0.0;
#ifndef CHUNK_DRAW
    if (biomeTinted) fColor.rgb *= biomeTint;
    fColor.rgb *= paint;
#endif
    fTexCoord = vTexCoord;
    fLayer = vLayer;
    // Mirrors Vertex.DecodeWaterSurface: must change with Vertex.WaterSurfaceStepsPerBlock and
    // Vertex.WaterSurfaceOffset. Only chunk faces are ever submerged, so the entity path's
    // value is never read.
    fWaterSurfaceY = float(vWaterSurface) / 4.0 - 4096.0;
    // On a fluid quad the same ushort carries the per-corner flow code instead. Mirrors
    // Vertex.EncodeWaterFlow / Vertex.WaterFlowSteps (63): 7-bit two's complement X in bits 0-6,
    // Z in bits 7-13, falling in bit 14; 0 is still water. The wave DISPLACEMENT above stays
    // flow-free on purpose (it must agree across every vertex sharing an XZ); only the fragment
    // normal reads the flow.
    if (isWater) {
        uint c = vWaterSurface;
        int fx = int(c & 127u);
        int fz = int((c >> 7) & 127u);
        if (fx >= 64) fx -= 128;
        if (fz >= 64) fz -= 128;
        fWaterFlow = vec3(float(fx) / 63.0, float(fz) / 63.0, float((c >> 14) & 1u));
        // A fraying fall (Vertex.EncodeWaterVeil, bit 15): no flow, and z = 2 + how thin the water is
        if ((c & 32768u) != 0u) fWaterFlow = vec3(0.0, 0.0, 2.0 + float(c & 127u) / 63.0);
    } else {
        fWaterFlow = vec3(0.0);
    }
#ifndef CHUNK_DRAW
    fThrown = 0.0;
    if (thrown) {
        // It runs like a fall; its red byte is its foam, never a shade
        fWaterFlow = vec3(0.0, 0.0, 1.0);
        fThrown = 1.0 + vColor.r;
        fColor.rgb = vec3(1.0);
    }
#endif
#ifdef CHUNK_DRAW
    fSun = vSun;
    fBlock = vBlock;
    // Mirrors LightTint.Decode / LightTint.WeightDivisor (30): slot A in bits 0-2, slot B in
    // 3-5 and B's share q/30 in 6-9 of the tint code.
    uint tc = vNormalBits >> 6u;
    fBlockTint = mix(uBlockLightPalette[tc & 7u], uBlockLightPalette[(tc >> 3u) & 7u], float(tc >> 6u) / 30.0);
#else
    // Per-draw (or per-instance) light sampled from the world at the entity's anchor (see uEntitySun above).
    fSun = entityLight.x;
    fBlock = entityLight.y;
    fBlockTint = uBlockLightPalette[int(entityLight.z)];
    if (uShoreSheet != 0) {
        // The sheet lies over many cells, each with its own light (ShoreSheetMesh)
        fSun = vSun;
        fBlock = vBlock;
        fBlockTint = uBlockLightPalette[(vNormalBits >> 6u) & 7u];
        fColor.rgb = vec3(1.0);
        if (drop) {
            // Lit and colored as a splash's skin
            fWaterFlow = vec3(0.0, 0.0, 1.0);
            fThrown = 1.0;
        }
    }
#endif
    // uModel is a pure translation for chunks/LOD, so the normal is unchanged.
    // The mesher packs the face as a 0..5 index (Chunk.CubeFaces order) in bits 0-2 and
    // "this face looks into water" in bit 3 (bit 4 is the biome tint and bit 5 sway, both read above); a
    // nested ternary keeps the decode branchless without relying on dynamic array indexing.
    int nIdx = int(vNormalBits & 63u);
    int face = nIdx & 7;
    fSubmerged = (nIdx & 8) != 0 ? 1.0 : 0.0;
    vec3 vNormal = face == 0 ? vec3(0.0, 0.0, -1.0)
        : face == 1 ? vec3(0.0, 0.0, 1.0)
        : face == 2 ? vec3(-1.0, 0.0, 0.0)
        : face == 3 ? vec3(1.0, 0.0, 0.0)
        : face == 4 ? vec3(0.0, 1.0, 0.0) : vec3(0.0, -1.0, 0.0);
    // The tangent frame a normal map is read in has to agree with the UVs the mesher wrote, or
    // the relief comes out rotated or mirrored per face. Chunk.TiledUv is the one definition of
    // that orientation: u runs along X on -Z/+Z (mirrored on +Z) and along Z on -X/+X (mirrored
    // on -X), and along X on both caps; v runs bottom-to-top on every side, and along Z on the
    // caps. Same nested-ternary shape as the normal above, for the same reason.
    vec3 vTangent = face == 0 ? vec3(1.0, 0.0, 0.0)
        : face == 1 ? vec3(-1.0, 0.0, 0.0)
        : face == 2 ? vec3(0.0, 0.0, -1.0)
        : face == 3 ? vec3(0.0, 0.0, 1.0)
        : vec3(1.0, 0.0, 0.0);
    vec3 vBitangent = face == 4 ? vec3(0.0, 0.0, -1.0)
        : face == 5 ? vec3(0.0, 0.0, 1.0)
        : vec3(0.0, -1.0, 0.0);
    // Vertex.SetModelNormal uses the water word for two octahedral coordinates on faces off the axes (sloped entity
    // models, crystal facets). Their texture runs up the slope, so the tangents follow the side faces' convention.
    if (face == 6) {
        vec2 p = vec2(vWaterSurface & 255u, vWaterSurface >> 8u) / 127.5 - 1.0;
        vNormal = vec3(p, 1.0 - abs(p.x) - abs(p.y));
        if (vNormal.z < 0.0)
            vNormal.xy = (1.0 - abs(p.yx)) * sign(p);
        vNormal = normalize(vNormal);
        vTangent = abs(vNormal.y) > 0.999 ? vec3(1.0, 0.0, 0.0) : normalize(cross(vNormal, vec3(0.0, 1.0, 0.0)));
        vBitangent = cross(vNormal, vTangent);
    }
#ifdef CHUNK_DRAW
    fNormal = vNormal;
    fTangent = vTangent;
    fBitangent = vBitangent;
#else
    fNormal = mat3(entityModel) * vNormal;
    fTangent = mat3(entityModel) * vTangent;
    fBitangent = mat3(entityModel) * vBitangent;
    if (drop) fNormal = normalize(uCameraPos - fWorldPos);
#endif
}
