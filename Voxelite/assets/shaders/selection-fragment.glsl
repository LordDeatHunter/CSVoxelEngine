#version 460 core

uniform vec3 uColor;
uniform float uOpacity;

// Face highlight only (uDisplayMix 1): uColor is sRGB and the mix happens in display space, the
// way it looked before the scene went linear. Blending it into the linear HDR target instead
// lifts a dark face far more (15% of a pale gray over coal read as a flat gray slab). uScene is
// the HDR target this pass is drawing into, read texel-for-texel after a glTextureBarrier, so
// blending is off for this draw. The outline (uDisplayMix 0) stays an ordinary linear blend.
uniform int uDisplayMix;
uniform sampler2D uScene;

// The outline breathes (SelectionPulse is the GL-free twin): its opacity dips by uPulseDepth on a
// sine of uTime, one breath every uPulsePeriod seconds. uPulseDepth 0 (the default, and what the
// renderer sends while the block is being mined) holds it steady.
uniform float uTime;
uniform float uPulseDepth;
uniform float uPulsePeriod;

// The outline draws after the translucent pass, which writes depth, so there the GL depth test is
// off and uSceneDepthTest 1 tests each fragment against uSceneDepth instead: the scene's depth
// copied just before the water drew (window depth 0..1, same size as this target). Solid terrain
// in front still hides the outline, a water or glass surface in front no longer does.
uniform int uSceneDepthTest;
uniform sampler2D uSceneDepth;

out vec4 FragColor;

// Exact piecewise sRGB encode, the twin of ColorSpace.LinearToSrgb (and post-fragment.glsl's).
vec3 LinearToSrgb(vec3 c)
{
    c = max(c, 0.0);
    vec3 lo = c * 12.92;
    vec3 hi = 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055;
    return mix(hi, lo, lessThanEqual(c, vec3(0.0031308)));
}

// Twin of ColorSpace.SrgbToLinear
vec3 SrgbToLinear(vec3 c)
{
    vec3 lo = c / 12.92;
    vec3 hi = pow((c + 0.055) / 1.055, vec3(2.4));
    return mix(hi, lo, lessThanEqual(c, vec3(0.04045)));
}

void main() {
    if (uDisplayMix == 0) {
        if (uSceneDepthTest == 1 && gl_FragCoord.z > texelFetch(uSceneDepth, ivec2(gl_FragCoord.xy), 0).r) discard;
        float breathe = 1.0;
        if (uPulseDepth > 0.0 && uPulsePeriod > 0.0)
            breathe = 1.0 - uPulseDepth * (0.5 + 0.5 * sin(uTime / uPulsePeriod * 6.2831853));
        FragColor = vec4(uColor, uOpacity * breathe);
        return;
    }
    vec3 dst = texelFetch(uScene, ivec2(gl_FragCoord.xy), 0).rgb;
    // The tonemap is the identity below its knee at exposure 1, so the encode alone is the
    // display value there; anything over 1 keeps its overflow, faded like the rest.
    vec3 body = min(dst, vec3(1.0));
    vec3 mixed = SrgbToLinear(mix(LinearToSrgb(body), uColor, uOpacity));
    FragColor = vec4(mixed + (dst - body) * (1.0 - uOpacity), 1.0);
}
