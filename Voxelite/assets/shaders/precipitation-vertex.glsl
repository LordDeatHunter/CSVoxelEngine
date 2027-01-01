#version 460 core
// Falling rain, snow and blown dust (PrecipitationRenderer): no vertex buffer, every drop is generated from
// gl_VertexID. Six vertices a drop; drop i hashes to a fixed spot in a box of uBoxSize (x, z) by uBoxHeight
// around the eye, anchored to the world (positions wrap by world coordinates, so the drops do not swim with the
// eye), falling at uFallSpeed and drifting downwind by uDrift (the wind's offset, blocks). A rain drop is a streak
// along its velocity turned to face the eye; a flake or mote is a small eye-facing square that sways (uSway).
// A drop below the roof map's top at its column (uRoof: the y over the highest cell that stops rain, around the
// eye) is under cover and collapses to nothing, so nothing falls through a roof or into a cave.
uniform mat4 uViewProj;
uniform vec3 uCameraPos;
uniform vec3 uCameraRight;
uniform vec3 uCameraUp;
uniform float uTime;
uniform float uBoxSize;
uniform float uBoxHeight;
uniform float uFallSpeed;
uniform vec2 uDrift;          // downwind travel (blocks) since the clock's zero, wrapped on the CPU
uniform vec2 uWindVelocity;   // the drift's speed (blocks a second), which slants a rain streak
uniform vec2 uSize;           // streak: (width, length); square: (side, side)
uniform int uStreak;          // 1 rain, 0 snow or dust
uniform float uSway;          // blocks of side-to-side sway for snow and dust
uniform float uSeed;
uniform sampler2D uRoof;      // r: the lowest y a drop may fall to at that column
uniform vec2 uRoofOrigin;     // world x, z of the map's texel (0, 0)
uniform float uRoofSize;      // texels per side

out vec2 fUv;
out float fFade;

float Hash(float n) { return fract(sin(n * 12.9898 + uSeed * 78.233) * 43758.5453); }

// The world-anchored coordinate within a box of `size` centered on `eye` for a drop whose world phase is `p`
float Wrap(float p, float eye, float size) { return eye + (fract((p - eye) / size + 0.5) - 0.5) * size; }

void main() {
    int drop = gl_VertexID / 6;
    int corner = gl_VertexID % 6;
    float d = float(drop);
    float hx = Hash(d * 1.31 + 0.17);
    float hz = Hash(d * 2.17 + 0.71);
    float hy = Hash(d * 3.07 + 0.37);
    float hs = Hash(d * 4.11 + 0.53);

    // Each drop falls a little faster or slower than the next, and sways on its own phase
    float speed = uFallSpeed * (0.8 + 0.4 * hs);
    float sway = uSway * sin(uTime * (1.3 + hs) + hs * 6.2831);
    float x = Wrap(hx * uBoxSize + uDrift.x + sway, uCameraPos.x, uBoxSize);
    float z = Wrap(hz * uBoxSize + uDrift.y + sway * 0.7, uCameraPos.z, uBoxSize);
    float y = Wrap(hy * uBoxHeight - uTime * speed, uCameraPos.y, uBoxHeight);
    vec3 center = vec3(x, y, z);

    // Under cover: the roof map's floor at the drop's column
    vec2 texel = (center.xz - uRoofOrigin) / uRoofSize;
    float floorY = texture(uRoof, texel).r;
    bool covered = center.y - uSize.y * 0.5 < floorY;

    vec2 c = vec2(corner == 1 || corner == 2 || corner == 4 ? 1.0 : 0.0,
                  corner == 2 || corner == 4 || corner == 5 ? 1.0 : 0.0);
    vec3 pos;
    if (uStreak == 1) {
        vec3 fall = normalize(vec3(uWindVelocity.x, -speed, uWindVelocity.y));
        vec3 toEye = normalize(uCameraPos - center);
        vec3 side = normalize(cross(fall, toEye));
        pos = center + side * ((c.x - 0.5) * uSize.x) - fall * ((c.y - 0.5) * uSize.y);
    } else {
        pos = center + uCameraRight * ((c.x - 0.5) * uSize.x) + uCameraUp * ((c.y - 0.5) * uSize.y);
    }

    // Thin out near the box's edges so its bounds never show, and right at the eye so nothing smears the lens
    vec3 rel = center - uCameraPos;
    float edge = 1.0 - smoothstep(0.35, 0.5, max(abs(rel.x), abs(rel.z)) / uBoxSize);
    float vertical = 1.0 - smoothstep(0.35, 0.5, abs(rel.y) / uBoxHeight);
    float near = smoothstep(0.4, 1.6, length(rel));
    fFade = covered ? 0.0 : edge * vertical * near;
    fUv = c;
    gl_Position = covered ? vec4(2.0, 2.0, 2.0, 1.0) : uViewProj * vec4(pos, 1.0);
}
