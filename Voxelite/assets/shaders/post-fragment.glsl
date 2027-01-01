#version 460 core
// The frame's resolve pass: reads the linear RGBA16F scene target RenderManager renders the
// world into and writes the gamma default framebuffer, in this order: exposure, a per-channel
// clamp to 0..1, the exact sRGB encode, then (after FXAA and the biome grade) the display grade and the
// frame's one half-LSB dither (the per-shader dithers are gone; everything before this pass is float).
// The clamp is what the old 8-bit target did to every over-bright channel, so sunlit snow and
// white sand still clip to white and lava to yellow; a hue-preserving max-channel shoulder was
// tried and kept those saturated (cream snow, orange sand, red lava), which read worse.
// C# twin: Tonemap.cs (Tonemap.Apply and Tonemap.Grade); keep the two in step.
// FXAA (SH-9) runs unconditionally between the tonemap and the dither, on display values:
// every tap goes through ToDisplay first, so the edge search and the blend see the image the
// way it will be shown.
in vec2 fUv;

uniform sampler2D uScene;
uniform float uExposure;
uniform vec2 uResolution;      // scene texture size in pixels; taps clamp to it
uniform float uFxaaReduceMin;  // PostProcessConfig.FxaaReduceMin
uniform float uFxaaReduceMul;  // PostProcessConfig.FxaaReduceMul
uniform float uFxaaSpanMax;    // PostProcessConfig.FxaaSpanMax, in pixels
uniform float uFxaaEdgeThreshold;     // PostProcessConfig.FxaaEdgeThreshold
uniform float uFxaaEdgeThresholdMin;  // PostProcessConfig.FxaaEdgeThresholdMin
// The biome color grade (BiomeGrade): a faint display-space multiplier over the finished image,
// warm over the desert and cool over the snow; (1, 1, 1) leaves the image alone.
uniform vec3 uGrade;
// The display grade (Grade below, Tonemap.Grade's twin): a contrast S-curve on the luma and a vibrance boost that
// saturates muted colors most and fades out toward white. The PostProcessConfig.Grade* constants; 0, 0 is no grade.
uniform float uGradeContrast;
uniform float uGradeVibrance;
uniform float uGradeWhiteStart;
// The damage chromatic fringe (DamageFringe): for a moment after a hit the screen edges split into
// red and blue, read up to uFringeShare of the screen height apart at the corners. 0 draws none.
uniform float uDamageFringe;
uniform float uFringeShare;
// The underwater wobble (UnderwaterWobble): with the eye under water every pixel is read from a point
// swayed by two slow waves across the screen, and FXAA reads around that same point. 0 draws none.
uniform float uUnderwater;
uniform float uTime;          // seconds, wrapped on the CPU
uniform float uWobbleShare;   // most a pixel sways, as a share of the screen height
uniform float uWobbleSpeed;
uniform float uWobbleWaves;   // waves across the screen

// The conquered-floor shockwaves (Shockwave): expanding cylindrical shells that bend the picture. Each pixel's
// world position is rebuilt from the scene depth (uDepth, unit 1), and one near a shell's radius, inside its
// height band, is read from a point pushed along the way out. 0 shells draws none.
uniform sampler2D uDepth;
uniform mat4 uViewProj;
uniform mat4 uInvViewProj;
uniform int uWaveCount;
uniform vec4 uWaveA[4];       // center xyz, current radius
uniform vec4 uWaveB[4];       // bottom y, top y, strength, half thickness
uniform float uWavePushBlocks; // JuiceConfig.FloorConqueredShockwavePushBlocks

// The view through a night vision visor (NightView), over the finished image: how far it has come on, 0 draws none.
// The rest is NightVisionConfig's.
uniform float uNightView;
uniform vec3 uNightDark;
uniform vec3 uNightMiddle;
uniform vec3 uNightPale;
uniform float uNightLift;
uniform float uNightColorShare;
uniform float uNightEdgeShade;
uniform vec2 uNightLines;      // lines over the height, how much they darken
uniform vec3 uNightGrain;      // spots over the height, changes a second, strength
uniform float uNightFlash;

out vec4 FragColor;

// Exact piecewise sRGB encode, the twin of ColorSpace.LinearToSrgb.
vec3 LinearToSrgb(vec3 c)
{
    c = max(c, 0.0);
    vec3 lo = c * 12.92;
    vec3 hi = 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055;
    return mix(hi, lo, lessThanEqual(c, vec3(0.0031308)));
}

vec3 ToDisplay(vec3 hdr)
{
    // RGBA16F can hold NaN and Inf, which the old 8-bit write clamped away; never let one
    // reach the tonemap (a NaN max channel would poison the whole pixel).
    hdr = any(isnan(hdr)) ? vec3(0.0) : clamp(hdr, 0.0, 64.0);
    return LinearToSrgb(clamp(hdr * uExposure, 0.0, 1.0)); // Tonemap.Apply's twin
}

// Cheap static value hash (vignette-fragment.glsl's Hash) for the output dither.
float Hash12(vec2 p)
{
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

// One scene texel, tonemapped and encoded; out-of-range taps clamp to the edge texel.
vec3 DisplayAt(ivec2 p)
{
    return ToDisplay(texelFetch(uScene, clamp(p, ivec2(0), ivec2(uResolution) - 1), 0).rgb);
}

// Manual bilinear filter at pixelPos (pixel units, texel centers at .5). Each of the four texels
// is converted to display space before they are mixed, so a filtered tap is an average of
// tonemapped, encoded values. A hardware bilinear sample of the HDR buffer would instead average
// a highlight far above 1 with its dark neighbors before the tonemap, and the clamp would
// turn that mix into a bright halo around the sun disc, lava and ore highlights.
vec3 DisplayBilinear(vec2 pixelPos)
{
    vec2 p = pixelPos - 0.5;
    vec2 i = floor(p);
    vec2 f = p - i;
    ivec2 b = ivec2(i);
    vec3 c00 = DisplayAt(b);
    vec3 c10 = DisplayAt(b + ivec2(1, 0));
    vec3 c01 = DisplayAt(b + ivec2(0, 1));
    vec3 c11 = DisplayAt(b + ivec2(1, 1));
    return mix(mix(c00, c10, f.x), mix(c01, c11, f.x), f.y);
}

float Luma(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }

// The display grade, the twin of Tonemap.Grade: the contrast curve moves every channel by the same amount (grays stay
// gray), then the vibrance pushes the channels away from the luma by less the more chroma the color already has and
// not at all near white, so snow and white sand still clip clean
vec3 Grade(vec3 c)
{
    float luma = Luma(c);
    float curved = mix(luma, luma * luma * (3.0 - 2.0 * luma), uGradeContrast);
    c = clamp(c + (curved - luma), 0.0, 1.0);
    luma = Luma(c);
    float chroma = max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b));
    float boost = uGradeVibrance * (1.0 - chroma) * (1.0 - smoothstep(uGradeWhiteStart, 1.0, luma));
    return clamp(luma + (c - luma) * (1.0 + boost), 0.0, 1.0);
}

// Classic single-pass FXAA (Lottes, PC/console variant) in pixel units, with FXAA 3.11's
// contrast early-out: the four half-pixel
// corner taps are 2x2 averages that find the local edge direction, then the pixel is blended
// along it from two (rgbA) or four (rgbB) filtered taps, falling back to the narrower blend
// when the wider one overshoots the neighborhood's luma range (it crossed another edge).
vec3 Fxaa(vec2 pos)
{
    // The four corner taps DisplayBilinear(pos +- 0.5) land exactly between texel centers, so
    // each is the plain mean of a 2x2 block, and together they cover just the 3x3 neighborhood:
    // fetch those nine once instead of sixteen times (same result, fewer ToDisplay calls).
    ivec2 c = ivec2(pos);
    vec3 t00 = DisplayAt(c + ivec2(-1, -1)), t10 = DisplayAt(c + ivec2(0, -1)), t20 = DisplayAt(c + ivec2(1, -1));
    vec3 t01 = DisplayAt(c + ivec2(-1,  0)), rgbM = DisplayAt(c),              t21 = DisplayAt(c + ivec2(1,  0));
    vec3 t02 = DisplayAt(c + ivec2(-1,  1)), t12 = DisplayAt(c + ivec2(0,  1)), t22 = DisplayAt(c + ivec2(1,  1));
    vec3 rgbNW = 0.25 * (t00 + t10 + t01 + rgbM);
    vec3 rgbNE = 0.25 * (t10 + t20 + rgbM + t21);
    vec3 rgbSW = 0.25 * (t01 + rgbM + t02 + t12);
    vec3 rgbSE = 0.25 * (rgbM + t21 + t12 + t22);

    float lumaNW = Luma(rgbNW);
    float lumaNE = Luma(rgbNE);
    float lumaSW = Luma(rgbSW);
    float lumaSE = Luma(rgbSE);
    float lumaM  = Luma(rgbM);
    float lumaMin = min(lumaM, min(min(lumaNW, lumaNE), min(lumaSW, lumaSE)));
    float lumaMax = max(lumaM, max(max(lumaNW, lumaNE), max(lumaSW, lumaSE)));

    // FXAA 3.11's local-contrast early-out: a neighborhood whose luma range is below the
    // threshold holds no edge worth smoothing, so it keeps its own pixel and skips the sixteen
    // direction-tap fetches. Most of a frame (sky, flat faces, fog) takes this branch, which is
    // what keeps the pass near a millisecond at 1080p; it also stops low-contrast texture
    // detail from being blurred along a false edge.
    // A swayed point (the underwater wobble) sits between texel centers, so it keeps its exact
    // filtered color instead of the nearest texel's, or the sway would step a whole pixel at a time
    if (lumaMax - lumaMin < max(uFxaaEdgeThresholdMin, lumaMax * uFxaaEdgeThreshold))
        return uUnderwater > 0.0 ? DisplayBilinear(pos) : rgbM;

    vec2 dir;
    dir.x = -((lumaNW + lumaNE) - (lumaSW + lumaSE));
    dir.y =  ((lumaNW + lumaSW) - (lumaNE + lumaSE));

    float dirReduce = max((lumaNW + lumaNE + lumaSW + lumaSE) * (0.25 * uFxaaReduceMul),
                          uFxaaReduceMin);
    float rcpDirMin = 1.0 / (min(abs(dir.x), abs(dir.y)) + dirReduce);
    dir = clamp(dir * rcpDirMin, vec2(-uFxaaSpanMax), vec2(uFxaaSpanMax));

    vec3 rgbA = 0.5 * (DisplayBilinear(pos + dir * (1.0 / 3.0 - 0.5)) +
                       DisplayBilinear(pos + dir * (2.0 / 3.0 - 0.5)));
    vec3 rgbB = rgbA * 0.5 + 0.25 * (DisplayBilinear(pos + dir * -0.5) +
                                     DisplayBilinear(pos + dir * 0.5));
    float lumaB = Luma(rgbB);
    return (lumaB < lumaMin || lumaB > lumaMax) ? rgbA : rgbB;
}

// One moment of the grain, a random share per cell; the moments repeat after 64
float GrainCell(vec2 cell, float moment)
{
    vec3 p = fract(vec3(cell.xyx + mod(moment, 64.0) * vec3(37.0, 17.0, 37.0)) * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return fract((p.x + p.y) * p.z);
}

// Soft spots that slowly turn into others, -1..1
float NightGrain(vec2 pixel)
{
    vec2 at = pixel / max(uResolution.y / uNightGrain.x, 2.0);
    vec2 cell = floor(at), f = smoothstep(0.0, 1.0, fract(at));
    float clock = uTime * uNightGrain.y, moment = floor(clock), turn = fract(clock);
    vec4 spots;
    for (int i = 0; i < 4; i++) {
        vec2 corner = cell + vec2(i & 1, i >> 1);
        spots[i] = mix(GrainCell(corner, moment), GrainCell(corner, moment + 1.0), turn);
    }
    return mix(mix(spots.x, spots.y, f.x), mix(spots.z, spots.w, f.x), f.y) * 2.0 - 1.0;
}

// A display color as a night vision visor shows it: its brightness on a green ramp with a little of its own color left,
// under faint scan lines and grain, darker in the corners. It switches on from the top down behind a soft bright line.
vec3 NightView(vec3 c)
{
    vec2 uv = gl_FragCoord.xy / uResolution;
    float luma = Luma(c);
    float level = pow(luma, uNightLift);
    vec3 seen = level < 0.5 ? mix(uNightDark, uNightMiddle, level * 2.0) : mix(uNightMiddle, uNightPale, level * 2.0 - 1.0);
    seen += (c - luma) * uNightColorShare;
    seen += vec3(0.4, 1.0, 0.45) * (NightGrain(gl_FragCoord.xy) * uNightGrain.z);

    // Lines of whole pixels, or they would beat against the pixels' own rows
    float line = max(3.0, floor(uResolution.y / uNightLines.x + 0.5));
    seen *= 1.0 - uNightLines.y * (0.5 + 0.5 * cos(6.2831853 * gl_FragCoord.y / line));
    vec2 rim = pow(abs(uv * 2.0 - 1.0), vec2(3.0));
    seen *= 1.0 - uNightEdgeShade * smoothstep(0.78, 1.27, pow(rim.x + rim.y, 1.0 / 3.0));

    float down = 1.0 - uv.y, reached = uNightView * 1.25;
    float flash = 4.0 * uNightView * (1.0 - uNightView);
    float front = (down - reached + 0.1) / 0.05;
    seen = seen * (1.0 + uNightFlash * flash) + uNightMiddle * (0.4 * flash * exp(-front * front));
    return mix(c, clamp(seen, 0.0, 1.0), smoothstep(down, down + 0.25, reached));
}

void main()
{
    // The underwater wobble moves the point this pixel shows (UnderwaterWobble.Offset); everything
    // below, FXAA included, reads around that point
    vec2 pos = gl_FragCoord.xy;
    if (uUnderwater > 0.0) {
        vec2 uv = gl_FragCoord.xy / uResolution;
        pos += vec2(sin(uv.y * uWobbleWaves * 6.2831853 + uTime * uWobbleSpeed),
                    cos(uv.x * uWobbleWaves * 6.2831853 + uTime * uWobbleSpeed * 0.83))  // VerticalSpeedShare
             * (uUnderwater * uWobbleShare * uResolution.y);
    }
    float glow = 0.0;
    if (uWaveCount > 0) {
        vec2 uv = gl_FragCoord.xy / uResolution;
        float depth = texture(uDepth, uv).r;
        if (depth < 1.0) {
            vec4 h = uInvViewProj * vec4(uv * 2.0 - 1.0, depth * 2.0 - 1.0, 1.0);
            vec3 world = h.xyz / h.w;
            for (int i = 0; i < uWaveCount; i++) {
                vec2 off = world.xz - uWaveA[i].xz;
                float dist = length(off);
                float edge = (dist - uWaveA[i].w) / uWaveB[i].w;
                float band = smoothstep(uWaveB[i].x - 0.5, uWaveB[i].x + 0.5, world.y)
                           * (1.0 - smoothstep(uWaveB[i].y, uWaveB[i].y + 0.5, world.y));
                float env = exp(-edge * edge) * band * uWaveB[i].z;
                if (env < 0.003) continue;
                // A lens (the pull to the shell's middle) with a shimmer running along it
                float shimmer = sin(edge * 4.0 + world.y * 1.9 + dist * 0.7 - uTime * 12.0);
                vec3 outward = vec3(off.x, 0.0, off.y) / max(dist, 1e-3);
                vec4 a = uViewProj * vec4(world, 1.0);
                vec4 b = uViewProj * vec4(world + outward * uWavePushBlocks, 1.0);
                if (a.w <= 0.0 || b.w <= 0.0) continue;
                vec2 shift = (b.xy / b.w - a.xy / a.w) * 0.5 * uResolution;
                pos += shift * env * (-edge * 0.9 + shimmer * 0.35);
                glow += env;
            }
        }
    }
    vec3 c = Fxaa(pos);
    c += vec3(1.0, 0.86, 0.5) * min(glow, 1.0) * 0.1;
    // The damage fringe: red and blue read from either side of the pixel along the line from the
    // screen center, nothing in the middle and the most at the corners (DamageFringe.EdgeWeight)
    if (uDamageFringe > 0.0) {
        vec2 fromCenter = gl_FragCoord.xy / uResolution - 0.5;
        float d = length(fromCenter);
        vec2 shift = fromCenter / max(d, 1e-4)
                   * (uDamageFringe * smoothstep(0.2, 0.7, d) * uFringeShare * uResolution.y);
        c.r = DisplayBilinear(pos + shift).r;
        c.b = DisplayBilinear(pos - shift).b;
    }
    // The grade after the anti-aliasing, so FXAA keeps judging edges on the image itself
    c = Grade(min(c * uGrade, vec3(1.0)));
    if (uNightView > 0.0) c = NightView(c);
    // Half-LSB dither before the 8-bit write, so long fog, sky and lighting gradients break up
    // instead of banding. Static per pixel (no time term), so it never crawls. It runs after
    // FXAA so the blur never smooths the dither away.
    c += (Hash12(gl_FragCoord.xy) - 0.5) / 255.0;
    FragColor = vec4(c, 1.0);
}
