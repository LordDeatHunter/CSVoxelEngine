#version 460 core
// The near-player mist: the surface biome's ground mist and the weather's, one full-screen pass over the HDR scene.
// GL-free twin: Mist.cs (Mist.Amount) - keep the two in step.
//
// Drawn through the color-only HDR framebuffer with blend (SrcAlpha, OneMinusSrcAlpha), so the output is the mist's
// color and how much of the pixel it takes. It reads the HDR scene depth (never attached to that framebuffer, so
// there is no feedback loop) and reconstructs each pixel's view ray: an exponential height fog integrated along it,
// thick on the ground under the eye (uMistBaseY) and thinning by e every uMistHeight blocks, a valley below capped
// at uBelowBaseCap times the base density, and the first uMistStart blocks left clear. Sky pixels read as
// uSkyDistance blocks away. Looking toward the sun the mist glows with its light (uSunScatter).
in vec2 fUv;
out vec4 FragColor;

uniform sampler2D uDepth;
uniform mat4 uInvViewProj;
uniform vec3 uCameraPos;
uniform float uMistDensity;
uniform float uMistHeight;
uniform float uMistBaseY;
uniform vec3 uMistColor;
uniform float uMistMax;
uniform float uMistStart;
uniform float uSkyDistance;
uniform float uBelowBaseCap;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform float uSunScatter;
uniform float uSunExponent;

// The water pass's reconstruction, verbatim (test-fragment.glsl).
vec3 Reconstruct(vec2 uv, float depth) {
    vec4 p = uInvViewProj * vec4(uv * 2.0 - 1.0, depth * 2.0 - 1.0, 1.0);
    return p.xyz / p.w;
}

// Mist.Amount
float MistAmount(float distance, float eyeY, float dirY) {
    float d = max(distance - uMistStart, 0.0);
    if (d <= 0.0) return 0.0;
    float b = 1.0 / max(uMistHeight, 0.01);
    float h0 = eyeY + dirY * uMistStart - uMistBaseY;
    float startDensity = uMistDensity * exp(-max(h0, 0.0) * b);
    float k = dirY * b * d;
    float along = abs(k) < 1e-4 ? d : (1.0 - exp(-k)) / (dirY * b);
    float depth = min(startDensity * along, uMistDensity * uBelowBaseCap * d);
    return uMistMax * (1.0 - exp(-depth));
}

void main() {
    float depth = texture(uDepth, fUv).r;
    vec3 far = Reconstruct(fUv, 1.0);
    vec3 dir = normalize(far - uCameraPos);
    float dist = uSkyDistance;
    if (depth < 1.0)
        dist = min(length(Reconstruct(fUv, depth) - uCameraPos), uSkyDistance);
    float amount = MistAmount(dist, uCameraPos.y, dir.y);
    if (amount <= 0.0) discard;
    vec3 color = uMistColor + uSunColor * (uSunScatter * pow(max(dot(dir, uSunDir), 0.0), uSunExponent));
    FragColor = vec4(color, amount);
}
