#version 460 core
// Up to four levels of the max-depth pyramid the opaque chunk pass culls against (ChunkOcclusionCuller), in one dispatch:
// each texel is the max of its 2x2 source texels, every tap clamped to the source's last row and column. Compiled twice:
// with FROM_DEPTH the source is the HDR scene's depth texture (its first level is half the frame), without it the last
// level the dispatch before wrote. A group makes 8x8 texels of the first level and reduces them in shared memory.
// Only the texels that cover a pixel of the frame are written: the lookup never reads past them.
// C# twin: HizPyramid.Build; keep them in step (shader-sync).
layout(local_size_x = 8, local_size_y = 8) in;

#ifdef FROM_DEPTH
uniform sampler2D uDepth;
#else
layout(r32f, binding = 0) readonly uniform image2D uSrc;
#endif
layout(r32f, binding = 1) writeonly uniform image2D uDst[4];

uniform ivec2 uSrcSize;   // the source texels that cover a pixel
uniform int uDstLevels;   // how many of uDst are bound

shared float gTexels[8][8];

float Tap(ivec2 p) {
    p = min(p, uSrcSize - 1);
#ifdef FROM_DEPTH
    return texelFetch(uDepth, p, 0).r;
#else
    return imageLoad(uSrc, p).r;
#endif
}

void main() {
    ivec2 size = (uSrcSize + 1) / 2;
    ivec2 t = ivec2(gl_GlobalInvocationID.xy);
    ivec2 l = ivec2(gl_LocalInvocationID.xy);
    // Outside the frame: 0 is the nearest depth, so it never raises a coarser texel's max
    float m = 0.0;
    if (t.x < size.x && t.y < size.y) {
        ivec2 s = 2 * t;
        m = max(max(Tap(s), Tap(s + ivec2(1, 0))), max(Tap(s + ivec2(0, 1)), Tap(s + ivec2(1, 1))));
        imageStore(uDst[0], t, vec4(m, 0.0, 0.0, 0.0));
    }
    gTexels[l.y][l.x] = m;

    // Level i keeps its texels every 2^i cells of gTexels, so no cell is read and written by two invocations of one level
    for (int i = 1; i < uDstLevels; i++) {
        memoryBarrierShared();
        barrier();
        int stride = 1 << (i - 1);
        size = (size + 1) / 2;
        if (((l.x | l.y) & (2 * stride - 1)) == 0) {
            m = max(max(gTexels[l.y][l.x], gTexels[l.y][l.x + stride]),
                    max(gTexels[l.y + stride][l.x], gTexels[l.y + stride][l.x + stride]));
            gTexels[l.y][l.x] = m;
            ivec2 at = t >> i;
            if (at.x < size.x && at.y < size.y) imageStore(uDst[i], at, vec4(m, 0.0, 0.0, 0.0));
        }
    }
}
