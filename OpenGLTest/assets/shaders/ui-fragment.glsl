#version 460 core
in vec4 fColor;
in vec2 fTexCoord;
flat in uint fLayer;

// Every UI texture is an array: the block atlas (icons pick their tile through fLayer),
// and single-slice sprites, font and crosshair on layer 0.
uniform sampler2DArray uTex;
uniform vec4 uColor;
uniform bool uUseTexture;
// Alpha discard threshold for cutout draws (extruded item sprites, cutout block
// icons). 0 disables: without it the sprite's transparent front texels would still
// write depth and swallow the extrusion walls behind them whenever the slab turns.
uniform float uAlphaCutoff;
// The bound texture is SRGB8_ALPHA8 (the block atlas or an item-mesh texture shared with the
// lit world), so the sampler hands back decoded linear values. The UI draws after the tonemap
// into the gamma default framebuffer, so re-encode them to write today's bytes. UI-only
// textures (font, crosshair, HUD icons) are linear uploads and leave this false.
uniform bool uSrgbTex;
// Whether this icon is hot metal (HeatLook), and the clock of its shimmer; every other draw leaves it off.
uniform bool uHot;
uniform float uHotTime;
// Alpha multiplier for the whole draw: a panel's open/close fade (UIRenderer.SetOverlay). 1 otherwise.
uniform float uFade;
// The round minimap's clip (MinimapRenderer): (center x, center y, radius) in framebuffer pixels, gl_FragCoord's
// space; every fragment outside the circle is dropped. A radius of 0 clips nothing, and every other draw leaves it 0.
uniform vec3 uClipCircle;

// Rarity chrome (RarityChromeRenderer; GL-free twin RarityChrome, the formula not the bits). With uChrome 1 the
// quad is a list row or the tooltip box: fTexCoord runs 0..1 across it with y down, and the draw's color and
// texture are ignored. Every ordinary draw leaves uChrome 0.
uniform int uChrome;
// (size x, size y, sheen slant, sparkle density), sizes in canvas units
uniform vec4 uChromeBox;
// (r, g, b, opacity)
uniform vec4 uChromeColor;
// (wash, glow, sheen (0 while it rests), sparkle)
uniform vec4 uChromeLayers;
// (border width, glow reach, sheen half-width, sparkle cell size), in canvas units
uniform vec4 uChromeShape;
// (sheen center along p.x + slant * p.y, pulse factor, twinkle phase 0..1, wash lead: 0 left edge, 1 top edge)
uniform vec4 uChromeMotion;

// Pixel bevel (BevelRenderer; GL-free twin Bevel). With uBevel 1 the quad is a card, chip, field or scrollbar:
// fTexCoord runs 0..1 across it with y down, and the draw's color and texture are ignored.
uniform int uBevel;
// (size x, size y, pixel size, chamfer pixels), sizes in canvas units
uniform vec4 uBevelBox;
// (outline pixels, bevel pixels, 0, 0)
uniform vec4 uBevelShape;
uniform vec4 uBevelFillTop;
uniform vec4 uBevelFillBottom;
uniform vec4 uBevelOutline;
uniform vec4 uBevelLight;
uniform vec4 uBevelDark;

// Look pieces (SkinRenderer). With uBevel 2 the quad is a nine-slice piece of the look's sheet bound to uTex, over the same
// 0..1 fTexCoord and uBevelBox (size x, size y, pixel size) as the bevel.
// (piece width, piece height, corner side, blend toward the second piece), in sheet texels
uniform vec4 uSkinSlice;
// (first piece x, y, second piece x, y): the pieces' top-left texels
uniform vec4 uSkinFrom;
// (r, g, b, strength): colors the rim inside the outline and tints the face
uniform vec4 uSkinAccent;

// Liquid bar (LiquidBarRenderer; GL-free twin LiquidBar, which packs these). With uLiquid 1 the quad is a whole HUD
// bar, track and fill: fTexCoord runs 0..1 across it with y down, and the draw's color and texture are ignored.
uniform int uLiquid;
// (size x, size y, fill edge x, drain ghost edge x), in canvas units
uniform vec4 uLiquidBox;
// (r, g, b, bar opacity): the fill's dark body
uniform vec4 uLiquidDeep;
// (r, g, b, edge strength): the fill's lit color; the edge strength is 0 for a full or empty bar
uniform vec4 uLiquidBright;
uniform vec4 uLiquidTrack;
// (slow layer offset, fast layer offset, both in noise cells wrapped at LiquidPeriod; pulse factor; phase 0..1)
uniform vec4 uLiquidFlow;
// (art pixel size, noise cell size, edge glow reach, gloss strength), sizes in canvas units
uniform vec4 uLiquidShape;
// (ramp steps between the deep and the bright color, noise contrast)
uniform vec2 uLiquidRamp;

out vec4 FragColor;

// Exact piecewise sRGB encode; GLSL twin of ColorSpace.LinearToSrgb (and of post-fragment.glsl's).
vec3 LinearToSrgb(vec3 c)
{
    c = max(c, vec3(0.0));
    return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), c));
}

// Hot metal (HeatLook is the twin; test-fragment.glsl and ui-fragment.glsl carry this block verbatim), in sRGB: the texel's
// own brightness picks its heat, dull red through orange to yellow, a slow shimmer creeps over the texels, and a share of
// the metal's hue stays, so copper and silver are told apart while they glow.
float HeatShimmer(vec2 texel, float time)
{
    return sin(time * 1.3 + texel.x * 0.35 + texel.y * 0.5) * 0.6 + sin(time * 2.1 - texel.x * 0.6 + texel.y * 0.27) * 0.4;
}

vec3 HeatRamp(float heat)
{
    const vec3 dull = vec3(0.30, 0.05, 0.03);
    const vec3 red = vec3(0.78, 0.17, 0.05);
    const vec3 orange = vec3(0.97, 0.50, 0.12);
    const vec3 yellow = vec3(1.0, 0.90, 0.52);
    if (heat < 0.35) return mix(dull, red, heat / 0.35);
    if (heat < 0.7) return mix(red, orange, (heat - 0.35) / 0.35);
    return mix(orange, yellow, (heat - 0.7) / 0.3);
}

vec3 HeatLook(vec3 srgb, vec2 texel, float time)
{
    float bright = dot(srgb, vec3(0.2126, 0.7152, 0.0722));
    float heat = clamp(bright + 0.06 * HeatShimmer(texel, time), 0.0, 1.0);
    vec3 hue = srgb / max(max(srgb.r, max(srgb.g, srgb.b)), 0.001);
    return HeatRamp(heat) * mix(vec3(1.0), hue, 0.3);
}

// The rarity chrome, one function per RarityChrome twin; p = uv * box size, in canvas units with y down.
// The sine hash of a sparkle cell: a fraction in [0, 1).
float ChromeHash(vec2 cell)
{
    return fract(sin(dot(cell, vec2(127.1, 311.7))) * 43758.5453);
}

// How far p is from the box's nearest edge.
float ChromeEdge(vec2 p)
{
    vec2 nearest = min(p, uChromeBox.xy - p);
    return min(nearest.x, nearest.y);
}

// The border band: 1 inside the border width, a half-unit soft step out of it.
float ChromeBorder(float edge)
{
    return 1.0 - smoothstep(uChromeShape.x - 0.5, uChromeShape.x + 0.5, edge);
}

// The inner glow: 1 on the edge, falling off over the glow reach.
float ChromeGlow(float edge)
{
    return exp(-edge / uChromeShape.y);
}

// The wash: strongest at the leading edge (left, or top for a lead of 1), quadratic to 0 at the far one.
float ChromeWash(vec2 uv)
{
    float t = 1.0 - mix(uv.x, uv.y, uChromeMotion.w);
    return t * t;
}

// The slanted sheen band: 1 on its center line, 0 a half-width away.
float ChromeSheen(vec2 p)
{
    return 1.0 - smoothstep(0.0, uChromeShape.z, abs(p.x + uChromeBox.z * p.y - uChromeMotion.x));
}

// A twinkling four-point star at a hashed spot in a share (the density) of the cells. A star's hash is below the
// density, so u rescales it to 0..1: its spot and twinkle phase spread evenly and the stars twinkle out of step.
float ChromeSparkle(vec2 p)
{
    vec2 q = p / uChromeShape.w;
    vec2 cell = floor(q);
    float h = ChromeHash(cell);
    if (h >= uChromeBox.w)
        return 0.0;
    float u = h / uChromeBox.w;
    vec2 d = abs(q - cell - 0.25 - 0.5 * vec2(fract(u * 17.0), fract(u * 31.0)));
    float core = max(0.0, 1.0 - length(d) * 5.0);
    float arms = max(0.0, 1.0 - d.x * 12.0) * max(0.0, 1.0 - d.y * 2.5)
               + max(0.0, 1.0 - d.y * 12.0) * max(0.0, 1.0 - d.x * 2.5);
    float twinkle = pow(max(0.0, 0.5 + 0.5 * sin(6.2831853 * (uChromeMotion.z + u))), 6.0);
    return min(1.0, core + arms) * twinkle;
}

// The chrome's straight-alpha color before uFade: the rarity tint (the brighter of the wash and the pulsing
// rim) under the white light of the sheen and the sparkles, its alpha scaled by the chrome's opacity.
vec4 RarityChrome(vec2 uv)
{
    vec2 p = uv * uChromeBox.xy;
    float edge = ChromeEdge(p);
    float rim = max(ChromeBorder(edge), uChromeLayers.y * ChromeGlow(edge)) * uChromeMotion.y;
    float tint = max(uChromeLayers.x * ChromeWash(uv), rim);
    float light = clamp(uChromeLayers.z * ChromeSheen(p) + uChromeLayers.w * ChromeSparkle(p), 0.0, 1.0);
    float a = light + tint * (1.0 - light);
    vec3 rgb = a > 0.0 ? (vec3(light) + uChromeColor.rgb * tint * (1.0 - light)) / a : vec3(0.0);
    return vec4(rgb, a * uChromeColor.a);
}

// The bevel, Bevel.Classify/Shade's twin: whole pixels in from each edge, an L1 staircase at the corners.
vec4 PixelBevel(vec2 uv)
{
    vec2 size = uBevelBox.xy;
    vec2 p = uv * size;
    float px = uBevelBox.z;
    float left = floor(p.x / px);
    float right = floor((size.x - p.x) / px);
    float top = floor(p.y / px);
    float bottom = floor((size.y - p.y) / px);
    float nearX = min(left, right);
    float nearY = min(top, bottom);
    float edge = min(nearX, nearY);
    float corner = nearX + nearY;
    float chamfer = uBevelBox.w;
    float outline = uBevelShape.x;
    float rim = outline + uBevelShape.y;

    if (corner < chamfer)
        return vec4(0.0);
    if (edge < outline || corner < chamfer + outline)
        return uBevelOutline;
    if (edge < rim || corner < chamfer + rim)
        return min(top, left) <= min(bottom, right) ? uBevelLight : uBevelDark;
    return mix(uBevelFillTop, uBevelFillBottom, uv.y);
}

// One axis of a piece: the pixel counted from the nearer edge inside a corner, the repeating run between the corners.
float SkinAxis(float near, float far, float extent, float corner)
{
    if (min(near, far) < corner)
        return near <= far ? near : extent - 1.0 - far;
    return corner + mod(near - corner, extent - 2.0 * corner);
}

vec4 SkinPiece(vec2 uv)
{
    vec2 size = uBevelBox.xy;
    vec2 near = floor(uv * size / uBevelBox.z);
    vec2 far = floor((size - uv * size) / uBevelBox.z);
    vec2 texel = vec2(SkinAxis(near.x, far.x, uSkinSlice.x, uSkinSlice.z), SkinAxis(near.y, far.y, uSkinSlice.y, uSkinSlice.z));
    vec4 c = texelFetch(uTex, ivec3(ivec2(uSkinFrom.xy + texel), 0), 0);
    if (uSkinSlice.w > 0.0)
        c = mix(c, texelFetch(uTex, ivec3(ivec2(uSkinFrom.zw + texel), 0), 0), uSkinSlice.w);
    float edge = min(min(near.x, far.x), min(near.y, far.y));
    if (edge >= 1.0)
        c.rgb = mix(c.rgb, uSkinAccent.rgb, uSkinAccent.a * (edge < 2.0 ? 1.0 : 0.2));
    return c;
}

// The liquid bar. Everything is evaluated at art pixel centers, so the flow moves in whole pixels of the UI's grain.
// Twin constant: LiquidBarConfig.NoisePeriodCells, where the CPU wraps the offsets it sends.
const float LiquidPeriod = 64.0;

// Value noise, periodic over LiquidPeriod cells along x so a wrapped scroll offset never pops.
float LiquidNoise(vec2 q)
{
    vec2 cell = floor(q);
    vec2 f = q - cell;
    f = f * f * (3.0 - 2.0 * f);
    float x0 = mod(cell.x, LiquidPeriod);
    float x1 = mod(cell.x + 1.0, LiquidPeriod);
    float a = ChromeHash(vec2(x0, cell.y));
    float b = ChromeHash(vec2(x1, cell.y));
    float c = ChromeHash(vec2(x0, cell.y + 1.0));
    float d = ChromeHash(vec2(x1, cell.y + 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

// The 4x4 ordered-dither threshold of an art pixel, in (0, 1).
float Bayer4(vec2 grid)
{
    ivec2 g = ivec2(mod(grid, 4.0));
    int b = ((g.x ^ g.y) & 1) * 8 + (g.y & 1) * 4 + ((g.x ^ g.y) & 2) + ((g.y & 2) >> 1);
    return (float(b) + 0.5) / 16.0;
}

// The bar's straight-alpha color before uFade: left of the fill edge a lit tube of flowing liquid (two noise
// layers drifting at different speeds, a gloss row), posterized to uLiquidRamp.x steps between the deep and the
// bright color with an ordered dither on the art pixel grid, so the flow shows as dither bands crawling toward
// the edge in a closed palette; a white-hot edge that ripples a pixel either way and spills its glow onto the
// track, a pale ghost where the bar just drained from, and the dark track beyond.
vec4 LiquidBar(vec2 uv)
{
    vec2 size = uLiquidBox.xy;
    float px = uLiquidShape.x;
    vec2 grid = floor(uv * size / px);
    vec2 p = (grid + 0.5) * px;
    float v = p.y / size.y;
    float edgeStrength = uLiquidBright.a;

    float edgeX = uLiquidBox.z + edgeStrength * px * sin(6.2831853 * (uLiquidFlow.w + 1.5 * v));
    float beyond = p.x - edgeX;
    float glow = edgeStrength * exp(-abs(beyond) / uLiquidShape.z);

    if (beyond > 0.0)
    {
        // The track is a recess: shaded under its top lip
        vec4 c = vec4(uLiquidTrack.rgb * mix(0.55, 1.0, v), uLiquidTrack.a);
        if (p.x < uLiquidBox.w)
            c = vec4(mix(uLiquidBright.rgb, vec3(1.0), 0.6), 0.85);
        float spill = 0.7 * glow;
        c.rgb = mix(c.rgb, uLiquidBright.rgb, spill);
        c.a = max(c.a, spill);
        return vec4(c.rgb, c.a * uLiquidDeep.a);
    }

    // A round tube lit from above: brightest a third of the way down, darkest along the bottom
    float tube = clamp(1.0 - abs(v - 0.35) * 1.5, 0.0, 1.0);
    vec2 q = vec2(p.x / (3.0 * uLiquidShape.y), p.y / uLiquidShape.y);
    float n = 0.6 * LiquidNoise(q - vec2(uLiquidFlow.x, 0.0))
            + 0.4 * LiquidNoise(q * 2.0 - vec2(uLiquidFlow.y, 3.7));
    float energy = (0.55 * tube + uLiquidRamp.y * (n - 0.5) + 0.2) * uLiquidFlow.z;
    // The gloss row and the shaded underside are ramp steps too, not a white wash on top of the palette
    energy += uLiquidShape.w * (1.0 - smoothstep(0.0, 0.2, abs(v - 0.25)));
    energy -= 0.35 * smoothstep(0.6, 1.0, v);
    float steps = uLiquidRamp.x - 1.0;
    float level = clamp(floor(clamp(energy, 0.0, 1.0) * steps + Bayer4(grid)), 0.0, steps) / steps;
    vec3 rgb = mix(uLiquidDeep.rgb, uLiquidBright.rgb, level);

    rgb = mix(rgb, vec3(1.0), 0.9 * clamp(glow, 0.0, 1.0));
    return vec4(min(rgb, vec3(1.0)), uLiquidDeep.a);
}

void main()
{
    if (uClipCircle.z > 0.0 && distance(gl_FragCoord.xy, uClipCircle.xy) > uClipCircle.z)
        discard;

    if (uBevel != 0)
    {
        FragColor = uBevel == 2 ? SkinPiece(fTexCoord) : PixelBevel(fTexCoord);
        FragColor.a *= uFade;
        return;
    }

    if (uLiquid != 0)
    {
        FragColor = LiquidBar(fTexCoord);
        FragColor.a *= uFade;
        return;
    }

    if (uChrome != 0)
    {
        FragColor = RarityChrome(fTexCoord);
        FragColor.a *= uFade;
        return;
    }

    // Vertex color bakes in per-face shading, uColor is the per-draw tint. Solid shapes skip
    // the sampler entirely so they don't need a texture bound.
    vec4 texel = vec4(1.0);

    if (uUseTexture)
    {
        texel = texture(uTex, vec3(fTexCoord, float(fLayer)));
        if (uAlphaCutoff > 0.0 && texel.a < uAlphaCutoff)
            discard;
        if (uSrgbTex)
            texel.rgb = LinearToSrgb(texel.rgb);
        if (uHot)
            texel.rgb = HeatLook(texel.rgb, floor(fTexCoord * vec2(textureSize(uTex, 0).xy)), uHotTime);
    }

    FragColor = fColor * uColor * texel;
    FragColor.a *= uFade;
}
