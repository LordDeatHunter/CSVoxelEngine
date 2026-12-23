#version 460 core
// Boss warnings from GroundMarkMesh. The alpha channel carries attack progress.
flat in uint fLayer;
in vec2 fUv;
in vec4 fTint;
in float fDist;

uniform float uTime;
uniform float uWash;
uniform float uFill;
uniform float uRim;
uniform float uRimWidth;
uniform float uFadeNear;
uniform float uFadeFar;

out vec4 FragColor;

// Twin of ColorSpace.SrgbToLinear
vec3 SrgbToLinear(vec3 c) {
    return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

// An antialiased line around a signed distance. Keep a subpixel line from sparkling at grazing angles.
float line(float d, float width, float aa) {
    return 1.0 - smoothstep(max(0.0, width - aa), width + aa, abs(d));
}

// Distance from the nearest repeat, continuous even across a circle's closing spoke.
float repeatDistance(float t) {
    return abs(fract(t + 0.5) - 0.5);
}

void main() {
    // GroundMarkMesh.Lane, Closed and Hollow travel in the unused texture layer.
    bool lane = (fLayer & 1u) != 0u;
    bool closed = (fLayer & 2u) != 0u;
    bool hollow = (fLayer & 4u) != 0u;
    float r = fUv.x;
    float v = lane || hollow ? fUv.y : fUv.y / max(r, 0.0001);
    float side = min(v, 1.0 - v);
    float fill = fTint.a;
    float late = smoothstep(0.68, 1.0, fill);
    float pulse = 0.5 + 0.5 * sin(uTime * 6.0);
    float ar = clamp(fwidth(r) * 0.65, 0.001, 0.06);
    float av = clamp(fwidth(v) * 0.65, 0.001, 0.06);

    // A continuous boundary stays put. Highlight both lips of a ring, and the long sides of a lane.
    float edge = hollow || lane ? min(r, 1.0 - r) : 1.0 - r;
    float width = uRimWidth * (hollow ? 2.0 : lane ? 0.35 : 0.68);
    float rim = line(edge, width, ar);
    float key = line(edge, width * 0.30, ar);
    float halo = 1.0 - smoothstep(0.0, width * 4.5, edge);
    if (!closed) {
        rim = max(rim, line(side, uRimWidth, av));
        key = max(key, line(side, uRimWidth * 0.32, av));
        halo = max(halo, 1.0 - smoothstep(0.0, uRimWidth * 4.0, side));
    }

    // The line reaches the exact outer edge on impact. The glow trails behind the moving front.
    float gap = fill - r;
    float filled = smoothstep(-ar, ar, gap);
    float front = line(gap, lane ? 0.009 : 0.016, ar) * smoothstep(0.0, 0.06, fill);
    float wake = filled * (1.0 - smoothstep(0.0, 0.15, gap));
    float ornament;
    if (lane) {
        // Traveling arrowheads point down the strike. Short rail marks give the lane a fixed frame.
        float phase = r * 6.0 + abs(v - 0.5) * 0.86 - fill * 2.0;
        float arrow = line(repeatDistance(phase), 0.066, ar * 6.0 + av)
                    * smoothstep(0.15, 0.24, side);
        float rail = line(side - 0.11, 0.014, av) * (1.0 - smoothstep(0.31, 0.36, repeatDistance(r * 12.0)));
        ornament = max(arrow * (0.65 + 0.25 * filled), rail);
    } else {
        // Inlaid diamonds break up a fine inner band. The moving dashes stay inside the hit area.
        float angle = v * (closed ? (hollow ? 24.0 : 8.0) : 3.0);
        float cell = repeatDistance(angle);
        float inset = hollow ? 0.5 : 0.885;
        float jewel = abs(r - inset) / (hollow ? 0.33 : 0.082) + cell / (hollow ? 0.22 : 0.105);
        float diamond = 1.0 - smoothstep(0.75, 1.12, jewel);
        float band = line(r - inset, hollow ? 0.052 : 0.009, ar) * smoothstep(0.13, 0.19, cell);
        float dashes = hollow ? 0.0 : line(r - 0.805, 0.012, ar)
                     * (1.0 - smoothstep(0.21, 0.3, repeatDistance(angle * 3.0 - uTime * 0.55)));
        ornament = max(diamond, max(band * 0.8, dashes * 0.58));
        if (!closed) ornament *= smoothstep(0.04, 0.1, side);
    }

    // Retain the mark's own hue (including summon green and dark lava warnings).
    vec3 tint = SrgbToLinear(fTint.rgb);
    vec3 hot = tint * 1.55 + tint.gbr * 0.10 + tint.brg * 0.36;
    float flare = max(front, max(ornament, rim * (0.20 + 0.24 * late)));
    vec3 color = mix(tint * (0.45 + 0.32 * filled + 0.38 * halo), hot, flare);
    color += tint * (0.68 * wake + 0.28 * late + 0.09 * pulse);
    color = mix(color, tint * 0.26, key * 0.91);
    color += vec3(dot(tint, vec3(0.38))) * max(front, ornament * 0.47);
    float alpha = uWash + uFill * filled + 0.14 * halo + 0.12 * wake + 0.08 * late;
    alpha += uRim * max(rim, max(ornament, front)) + 0.04 * pulse;
    float fade = clamp((fDist - uFadeNear) / (uFadeFar - uFadeNear), 0.0, 1.0);
    alpha = min(alpha, 0.97) * (1.0 - fade * fade);
    if (alpha < 0.004) discard;
    FragColor = vec4(color, alpha);
}
