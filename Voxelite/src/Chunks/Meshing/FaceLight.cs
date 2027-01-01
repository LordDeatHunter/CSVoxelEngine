using System;
using System.Numerics;
using VoxelEngine.Effects.Lighting;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The smooth corner light of one full cell face (see <see cref="ChunkLighting.SmoothCornerLight"/>),
/// bilinearly interpolated for geometry that sits inside the cell: tree wood, pebbles, branch
/// piles, snow layers and fluids light each vertex from where it lies on the cell face it takes
/// its light from, so a partial block blends into the full cubes beside it instead of stepping.
/// Each corner is a code <c>sunSum | blockSum &lt;&lt; 6 | tint &lt;&lt; 12</c> with both sums over
/// four samples (0..60) and <c>tint</c> the 10-bit <see cref="LightTint"/> code, in
/// <c>Chunk.CubeFaces[Face].face</c> corner order.
/// </summary>
internal readonly struct FaceLight
{
    /// <summary>The face whose corners the codes belong to; it picks the two in-plane axes.</summary>
    public readonly int Face;
    public readonly int C0, C1, C2, C3;

    // Per face and corner: bit 0 = the corner sits at 1 on the first in-plane axis, bit 1 = on
    // the second. Faces 0/1 span (X, Y), 2/3 (Z, Y), 4/5 (X, Z).
    private static readonly byte[] CornerBits = BuildCornerBits();

    private FaceLight(int face, int c0, int c1, int c2, int c3)
    {
        Face = face;
        C0 = c0;
        C1 = c1;
        C2 = c2;
        C3 = c3;
    }

    public static FaceLight FromCorners(int face, int c0, int c1, int c2, int c3) => new(face, c0, c1, c2, c3);

    /// <summary>Whether every point of the face has the same light.</summary>
    public bool IsUniform => C0 == C1 && C0 == C2 && C0 == C3;

    /// <summary>Uniform light of one cell: every corner holds four samples of the same level, so
    /// <see cref="Sample(Vector3, out float, out float)"/> returns exactly <c>level / 15</c>. <paramref name="block"/> is the lamp
    /// level alone; <paramref name="slot"/> is its color slot.</summary>
    public static FaceLight Flat(byte sun, byte block, byte slot = 0)
    {
        var code = 4 * sun | 4 * block << 6 | LightTint.Flat(block, slot) << 12;
        return new FaceLight(4, code, code, code, code);
    }

    /// <summary>Light at a cell-local position, interpolated between the face's four corners
    /// over its two in-plane axes (clamped to the cell).</summary>
    public void Sample(Vector3 local, out float sun, out float block) =>
        Sample(local, out sun, out block, out _);

    /// <summary>
    /// <see cref="Sample(Vector3, out float, out float)"/> plus the block-light tint code at the
    /// same point: when the four corners share one tint code it is returned exactly (a sun or
    /// level gradient does not change the color); otherwise each corner's two slots are weighted
    /// by the bilinear weight times its block level and <see cref="LightTint.FromWeights"/>
    /// resolves the mix, so an unlit corner contributes no color.
    /// </summary>
    public void Sample(Vector3 local, out float sun, out float block, out ushort tint)
    {
        // A uniform face is exact, with no float drift in the weights
        if (IsUniform)
        {
            sun = (C0 & 63) / 60f;
            block = ((C0 >> 6) & 63) / 60f;
            tint = (ushort)(C0 >> 12);
            return;
        }

        float u, v;
        switch (Face)
        {
            case 0 or 1: u = local.X; v = local.Y; break;
            case 2 or 3: u = local.Z; v = local.Y; break;
            default: u = local.X; v = local.Z; break;
        }
        u = Math.Clamp(u, 0f, 1f);
        v = Math.Clamp(v, 0f, 1f);

        var bits = Face * 4;
        float s = 0f, b = 0f;
        for (var j = 0; j < 4; j++)
        {
            var cb = CornerBits[bits + j];
            var w = ((cb & 1) != 0 ? u : 1f - u) * ((cb & 2) != 0 ? v : 1f - v);
            var c = j switch { 0 => C0, 1 => C1, 2 => C2, _ => C3 };
            s += w * (c & 63);
            b += w * ((c >> 6) & 63);
        }
        sun = s / 60f;
        block = b / 60f;

        // Equal tint codes on all four corners: exact, whatever the light gradient does
        var t0 = C0 >> 12;
        if (t0 == C1 >> 12 && t0 == C2 >> 12 && t0 == C3 >> 12)
        {
            tint = (ushort)t0;
            return;
        }

        Span<float> acc = stackalloc float[BlockLightPalette.MaxSlots];
        acc.Clear();
        for (var j = 0; j < 4; j++)
        {
            var cb = CornerBits[bits + j];
            var w = ((cb & 1) != 0 ? u : 1f - u) * ((cb & 2) != 0 ? v : 1f - v);
            var c = j switch { 0 => C0, 1 => C1, 2 => C2, _ => C3 };
            var bs = w * ((c >> 6) & 63);
            if (bs <= 0f) continue;
            var code = c >> 12;
            var t = (code >> 6) / (float)LightTint.WeightDivisor;
            acc[code & 7] += bs * (1f - t);
            acc[(code >> 3) & 7] += bs * t;
        }
        tint = (ushort)LightTint.FromWeights(acc);
    }

    /// <summary>
    /// Whether <see cref="Sample(Vector3, out float, out float, out ushort)"/> is linear over the face's plane: one tint
    /// code on every corner and no twist in the sun or block level (the two diagonals' corner sums match). A quad lit
    /// by such a light interpolates exactly what <see cref="Sample(Vector3, out float, out float, out ushort)"/> gives
    /// at every point, however it is split, so coplanar pieces of the face may merge into one quad.
    /// </summary>
    public bool IsLinear()
    {
        if (C0 == C1 && C0 == C2 && C0 == C3) return true;
        var t0 = C0 >> 12;
        if (t0 != C1 >> 12 || t0 != C2 >> 12 || t0 != C3 >> 12) return false;
        Span<int> byBits = stackalloc int[4];
        var bits = Face * 4;
        for (var j = 0; j < 4; j++)
            byBits[CornerBits[bits + j]] = j switch { 0 => C0, 1 => C1, 2 => C2, _ => C3 };
        return Twist(byBits, 0) == 0 && Twist(byBits, 6) == 0;
    }

    // One level's bilinear twist: the (0,0) and (1,1) corners against the (1,0) and (0,1) ones
    private static int Twist(ReadOnlySpan<int> byBits, int shift) =>
        (byBits[0] >> shift & 63) + (byBits[3] >> shift & 63) - (byBits[1] >> shift & 63) - (byBits[2] >> shift & 63);

    private static byte[] BuildCornerBits()
    {
        var bits = new byte[6 * 4];
        for (var f = 0; f < 6; f++)
        for (var j = 0; j < 4; j++)
        {
            var c = Chunk.CubeFaces[f].face[j];
            var (a, b) = f switch
            {
                0 or 1 => (c.X, c.Y),
                2 or 3 => (c.Z, c.Y),
                _ => (c.X, c.Z),
            };
            bits[f * 4 + j] = (byte)((a > 0.5f ? 1 : 0) | (b > 0.5f ? 2 : 0));
        }
        return bits;
    }
}
