#version 460 core
// The render-scale upscale (UpscaleRenderer): stretches the finished, display-space image the post pass wrote at
// the render size (RenderScales) over the whole window, before the HUD. Bilinear from the hardware, then AMD's
// contrast-adaptive sharpening (CAS) over the four neighbors one source texel away: the sharpening weight shrinks
// where the neighborhood is already near black or white, so it lifts the detail the stretch softened without
// ringing around hard edges. Runs only below 100%; at 100% the post pass writes the window directly.
in vec2 fUv;

uniform sampler2D uImage;   // the post pass's output at the render size, linear filtered
uniform vec2 uSourceSize;   // its size in pixels
uniform vec2 uOutputSize;   // the window's size in pixels
uniform float uSharpness;   // PostProcessConfig.UpscaleSharpness, 0..1

out vec4 FragColor;

void main()
{
    vec2 uv = gl_FragCoord.xy / uOutputSize;
    vec2 texel = 1.0 / uSourceSize;
    vec3 c = texture(uImage, uv).rgb;
    vec3 n = texture(uImage, uv + vec2(0.0, texel.y)).rgb;
    vec3 s = texture(uImage, uv - vec2(0.0, texel.y)).rgb;
    vec3 e = texture(uImage, uv + vec2(texel.x, 0.0)).rgb;
    vec3 w = texture(uImage, uv - vec2(texel.x, 0.0)).rgb;

    vec3 lo = min(c, min(min(n, s), min(e, w)));
    vec3 hi = max(c, max(max(n, s), max(e, w)));
    // CAS: the headroom to black or white against the local peak, softened by a square root
    vec3 amp = sqrt(clamp(min(lo, 1.0 - hi) / max(hi, vec3(1e-4)), 0.0, 1.0));
    vec3 weight = amp * (-1.0 / mix(8.0, 5.0, uSharpness));
    vec3 sharp = (c + (n + s + e + w) * weight) / (1.0 + 4.0 * weight);
    FragColor = vec4(clamp(sharp, 0.0, 1.0), 1.0);
}
