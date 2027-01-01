#version 460 core

// The frost crystals on the screen's border (FrostLayout lays them out once; FrostVignetteRenderer draws them inside the
// UI pass, under the HUD). Every vertex carries its element's root, axis, full length and width and its growth window;
// this shader grows it to the current intensity: FrostLayout.Growth and FrostLayout.WidthShare are the C# twins of the
// two lines marked below. A facet vertex sits at its local point a; a line vertex is widened here, in pixels, across the
// segment a..b, so the lines stay crisp at any growth.

layout (location = 0) in vec4 aRootAxis;     // root.xy, axis.xy (screen heights, origin bottom-left)
layout (location = 1) in vec4 aSize;         // length, width, width exponent, growth start
layout (location = 2) in vec4 aLocal;        // local point a (u along, v across), local point b
layout (location = 3) in vec4 aLine;         // duration, along a..b, side, half width in pixels (0: a facet)
layout (location = 4) in vec4 aColor;        // rgb, alpha

uniform vec2 uResolution;
uniform float uIntensity;

out vec3 vColor;
out float vAlpha;
out float vSidePixels;
flat out float vHalfWidth;

void main()
{
    vec2 root = aRootAxis.xy;
    vec2 axis = aRootAxis.zw;
    vec2 across = vec2(-axis.y, axis.x);
    // Twin of FrostLayout.Growth and FrostLayout.WidthShare
    float growth = clamp((uIntensity - aSize.w) / aLine.x, 0.0, 1.0);
    float len = aSize.x * growth;
    float wid = aSize.y * pow(growth, aSize.z);

    vec2 a = root + axis * (aLocal.x * len) + across * (aLocal.y * wid);
    vec2 b = root + axis * (aLocal.z * len) + across * (aLocal.w * wid);
    vec2 p = mix(a, b, aLine.y);
    vSidePixels = 0.0;
    vHalfWidth = aLine.w;
    if (aLine.w > 0.0)
    {
        vec2 d = b - a;
        float dl = length(d);
        vec2 dir = dl > 1e-6 ? d / dl : axis;
        // Half a pixel more each side for the soft edge the fragment shader fades over
        float halfWidth = (aLine.w + 0.5) / uResolution.y;
        p += vec2(-dir.y, dir.x) * aLine.z * halfWidth;
        // A collapsed (ungrown) line draws nothing
        if (dl <= 1e-6)
            p = a;
        vSidePixels = aLine.z * (aLine.w + 0.5);
    }

    float aspect = uResolution.x / uResolution.y;
    gl_Position = vec4(p.x / aspect * 2.0 - 1.0, p.y * 2.0 - 1.0, 0.0, 1.0);
    vColor = aColor.rgb;
    // An element fades in over the first stretch of its growth, so it appears out of nothing and melts away
    vAlpha = aColor.a * smoothstep(0.0, 0.15, growth);
}
