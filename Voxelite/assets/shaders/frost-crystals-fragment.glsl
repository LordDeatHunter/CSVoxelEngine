#version 460 core

// The frost crystals' flat facets and crisp lines (see frost-crystals-vertex.glsl). Colors are display-encoded, like
// the rest of the UI pass, blended straight-alpha over the frame.

in vec3 vColor;
in float vAlpha;
in float vSidePixels;
flat in float vHalfWidth;

// 0..1 red flash of a cold hit (FrostVignette.Flash): the ice runs angry red and a little more opaque while it fades
uniform float uDamageFlash;

out vec4 FragColor;

const vec4 DamageColor = vec4(1.0, 0.28, 0.3, 0.5);
const float DamageAlphaGain = 1.35;

void main()
{
    // A line covers its half width each side with a one-pixel ramp at its edges; a facet (no half width) is flat
    float coverage = vHalfWidth > 0.0 ? clamp(vHalfWidth + 0.5 - abs(vSidePixels), 0.0, 1.0) : 1.0;
    float alpha = vAlpha * coverage;
    vec3 color = mix(vColor, DamageColor.rgb, uDamageFlash * DamageColor.a);
    alpha *= mix(1.0, DamageAlphaGain, uDamageFlash);
    FragColor = vec4(color, clamp(alpha, 0.0, 1.0));
}
