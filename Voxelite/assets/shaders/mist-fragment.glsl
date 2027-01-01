#version 460 core
// The near-player mist: the surface biome's ground mist and the weather's, one full-screen pass over the HDR scene,
// with the uniform veil (the inside of a cloud) laid over it in the same pass.
// GL-free twin: Mist.cs (Mist.Amount, Mist.VeilAmount, Mist.Compose) - keep the two in step.
//
// Drawn through the color-only HDR framebuffer with blend (SrcAlpha, OneMinusSrcAlpha), so the output is the mist's
// color and how much of the pixel it takes. It reads the HDR scene depth (never attached to that framebuffer, so
// there is no feedback loop) and reconstructs each pixel's view ray: an exponential height fog integrated along it,
// thick on the ground and thinning by e every uMistHeight blocks, the first uMistStart blocks left clear. The
// uMistPool share of it (the weather's) lies on the ground under the eye (uMistBaseY) and fills a valley below, capped
// at uBelowBaseCap times the base density; the rest (a biome's ground mist) lies on the lower of that ground and the
// ray's end, so a valley seen from a hill is no mistier than the ground at eye level. Sky pixels read as
// uSkyDistance blocks away. Looking toward the sun the mist glows with its light (uSunScatter). The veil is a constant
// density from the eye on (uVeilDensity, capped at uVeilMax, colored uVeilColor), composed over the height mist.
in vec2 fUv;
out vec4 FragColor;

uniform sampler2D uDepth;
uniform mat4 uInvViewProj;
uniform vec3 uCameraPos;
uniform float uMistDensity;
uniform float uMistHeight;
uniform float uMistBaseY;
uniform float uMistPool;
uniform vec3 uMistColor;
uniform float uMistMax;
uniform float uMistStart;
uniform float uSkyDistance;
uniform float uBelowBaseCap;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform float uSunScatter;
uniform float uSunExponent;
uniform float uVeilDensity;
uniform vec3 uVeilColor;
uniform float uVeilMax;

// The water pass's reconstruction, verbatim (test-fragment.glsl).
vec3 Reconstruct(vec2 uv, float depth) {
    vec4 p = uInvViewProj * vec4(uv * 2.0 - 1.0, depth * 2.0 - 1.0, 1.0);
    return p.xyz / p.w;
}

// Mist.HeightFog
float HeightFog(float d, float h0, float dirY, float b, float density, float cap) {
    float startDensity = density * exp(-max(h0, 0.0) * b);
    float k = dirY * b * d;
    float along = abs(k) < 1e-4 ? d : (1.0 - exp(-k)) / (dirY * b);
    return min(startDensity * along, density * cap * d);
}

// Mist.Amount
float MistAmount(float distance, float eyeY, float dirY) {
    float d = max(distance - uMistStart, 0.0);
    if (d <= 0.0) return 0.0;
    float b = 1.0 / max(uMistHeight, 0.01);
    float startY = eyeY + dirY * uMistStart;
    float ground = min(uMistBaseY, eyeY + dirY * distance);
    float pool = clamp(uMistPool, 0.0, 1.0);
    float depth = HeightFog(d, startY - ground, dirY, b, uMistDensity * (1.0 - pool), 1.0)
                + HeightFog(d, startY - uMistBaseY, dirY, b, uMistDensity * pool, uBelowBaseCap);
    return uMistMax * (1.0 - exp(-depth));
}

// Mist.VeilAmount
float VeilAmount(float distance) {
    return uVeilMax * (1.0 - exp(-uVeilDensity * max(distance, 0.0)));
}

void main() {
    float depth = texture(uDepth, fUv).r;
    vec3 far = Reconstruct(fUv, 1.0);
    vec3 dir = normalize(far - uCameraPos);
    float dist = uSkyDistance;
    if (depth < 1.0)
        dist = min(length(Reconstruct(fUv, depth) - uCameraPos), uSkyDistance);
    float amount = MistAmount(dist, uCameraPos.y, dir.y);
    float veil = VeilAmount(dist);
    // Mist.Compose: the veil over the height mist, as one color and share
    float total = 1.0 - (1.0 - amount) * (1.0 - veil);
    if (total <= 1e-6) discard;
    vec3 color = uMistColor + uSunColor * (uSunScatter * pow(max(dot(dir, uSunDir), 0.0), uSunExponent));
    FragColor = vec4((color * (amount * (1.0 - veil)) + uVeilColor * veil) / total, total);
}
