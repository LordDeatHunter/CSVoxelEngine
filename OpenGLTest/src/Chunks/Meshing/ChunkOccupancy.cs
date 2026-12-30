using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using VoxelEngine.Config;
using VoxelEngine.Data;
using VoxelEngine.Effects.Flora;
using VoxelEngine.Rendering;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Where in its cell a chunk's camera geometry lies, for the occlusion cull (<see cref="HizOcclusion"/>): the bounds of
/// all of it, and for each part of the index list (the solid part's six face buckets and everything after them) which of
/// <see cref="Grid"/> cubed equal boxes of those bounds hold any. The cull tests only those boxes, so the air of a chunk
/// never keeps its draws alive. Both are conservative: a swaying vertex counts with all the ground the wind can move it
/// over and a plant's also with all a body can push it over, and a quad marks every box its own box touches.
/// </summary>
public readonly struct ChunkOccupancy
{
    /// <summary>Boxes per axis; its cube is the bits of a mask.</summary>
    public const int Grid = PostProcessConfig.ChunkOcclusionSubBoxes;

    /// <summary>The mask of a draw that may lie anywhere in its bounds.</summary>
    public const ulong Everywhere = ulong.MaxValue;

    // The bounds are bytes of 1/8 block from 4 blocks outside the chunk, past anything a mesh reaches
    internal const float Unit = 1f / 8f;
    internal const float Origin = -4f;

    private const int RestPart = FaceBucketEnds.Count;
    // How far a box is grown for the float steps between here and the shader's own cut of the bounds, in blocks
    private const float Slack = 1f / 256f;

    [InlineArray(RestPart + 1)]
    private struct Masks
    {
        private ulong _mask;
    }

    private readonly Masks _masks;

    /// <summary>The low corner of the bounds, one byte per axis (<see cref="Corner"/>).</summary>
    public uint PackedMin { get; }

    /// <summary>The high corner of the bounds, one byte per axis (<see cref="Corner"/>).</summary>
    public uint PackedMax { get; }

    private ChunkOccupancy(uint packedMin, uint packedMax, in Masks masks)
    {
        PackedMin = packedMin;
        PackedMax = packedMax;
        _masks = masks;
    }

    /// <summary>A packed corner in the chunk's own space.</summary>
    internal static Vector3 Corner(uint packed) =>
        new Vector3(packed & 255, packed >> 8 & 255, packed >> 16 & 255) * Unit + new Vector3(Origin);

    /// <summary>The occupancy of the camera range, the first <paramref name="cameraCount"/> indices of a mesh of
    /// <paramref name="vertices"/> (indexed by the <see cref="QuadIndices"/> pattern, so a quad is its own four
    /// vertices), whose solid part's buckets end at <paramref name="solidEnds"/>.</summary>
    internal static ChunkOccupancy Of(ReadOnlySpan<Vertex> vertices, int cameraCount, in FaceBucketEnds solidEnds)
    {
        if (cameraCount == 0) return default;

        var quads = MemoryMarshal.Cast<Vertex, Quad>(vertices)[..(cameraCount / QuadIndices.IndicesPerQuad)];
        var low = Vector128.Create(float.MaxValue);
        var high = Vector128.Create(float.MinValue);
        foreach (ref readonly var quad in quads)
        {
            QuadBox(in quad, out var a, out var b);
            low = Vector128.MinNative(low, a);
            high = Vector128.MaxNative(high, b);
        }

        var packedMin = Pack(low.AsVector3(), up: false);
        var packedMax = Pack(high.AsVector3(), up: true);
        var min = Corner(packedMin);
        var origin = min.AsVector128();
        var perBlock = (new Vector3(Grid) / (Corner(packedMax) - min)).AsVector128();

        var masks = new Masks();
        var start = 0;
        for (var part = 0; part <= RestPart; part++)
        {
            var end = part < RestPart ? solidEnds[part] / QuadIndices.IndicesPerQuad : quads.Length;
            var mask = 0ul;
            for (var q = start; q < end; q++)
            {
                QuadBox(in quads[q], out var a, out var b);
                mask |= Boxes((a - origin) * perBlock, (b - origin) * perBlock);
            }

            masks[part] = mask;
            start = Math.Max(start, end);
        }

        return new ChunkOccupancy(packedMin, packedMax, masks);
    }

    /// <summary>The boxes that hold geometry of <paramref name="count"/> indices from <paramref name="first"/> on, whole
    /// parts of the list <paramref name="solidEnds"/> describes (<see cref="ChunkIndexRanges.FacingRuns"/>).</summary>
    public ulong MaskOf(int first, int count, in FaceBucketEnds solidEnds)
    {
        var mask = 0ul;
        var start = 0;
        for (var part = 0; part < RestPart; part++)
        {
            if (start >= first && start < first + count) mask |= _masks[part];
            start = solidEnds[part];
        }

        return first + count > start ? mask | _masks[RestPart] : mask;
    }

    [InlineArray(QuadIndices.VerticesPerQuad)]
    private struct Quad
    {
        private Vertex _vertex;
    }

    // The box a quad can be drawn in, the wind's reach and a passing body's push included
    private static void QuadBox(in Quad quad, out Vector128<float> min, out Vector128<float> max)
    {
        var sways = quad[0].IsSwaying;
        if (sways && (quad[0].IsRooted || quad[1].IsRooted || quad[2].IsRooted || quad[3].IsRooted)
            || quad[1].IsSwaying != sways || quad[2].IsSwaying != sways || quad[3].IsSwaying != sways)
        {
            PushedBox(in quad, out min, out max);
            return;
        }

        // Every vertex reaches equally far, so the corners' own box grown by it is the box of the grown corners
        var (a, b, c, d) = (Position(in quad[0]), Position(in quad[1]), Position(in quad[2]), Position(in quad[3]));
        var reach = Vector128.Create(sways ? ShadowCasterCull.SwayReachBlocks + Slack : Slack);
        min = Vector128.MinNative(Vector128.MinNative(a, b), Vector128.MinNative(c, d)) - reach;
        max = Vector128.MaxNative(Vector128.MaxNative(a, b), Vector128.MaxNative(c, d)) + reach;
    }

    // The box of a quad whose corners move differently far
    private static void PushedBox(in Quad quad, out Vector128<float> min, out Vector128<float> max)
    {
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        foreach (ref readonly var vertex in quad)
        {
            var reach = new Vector3(vertex.IsSwaying ? ShadowCasterCull.SwayReachBlocks + Slack : Slack);
            var (pushedLow, pushedHigh) = FloraPush.ReachOf(vertex);
            low = Vector3.Min(low, vertex.Position - reach + pushedLow);
            high = Vector3.Max(high, vertex.Position + reach + pushedHigh);
        }
        min = low.AsVector128();
        max = high.AsVector128();
    }

    // Four floats at once are a vertex's position and its color, which must not reach the arithmetic (it may read as
    // a denormal, which is slow)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Position(in Vertex vertex) =>
        Vector128.LoadUnsafe(ref Unsafe.As<Vertex, float>(ref Unsafe.AsRef(in vertex))).WithElement(3, 0f);

    // The grid boxes from a to b, both in boxes from the bounds' low corner
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Boxes(Vector128<float> a, Vector128<float> b)
    {
        var from = Slots(a);
        var to = Slots(b);
        return Runs[from[0] * Grid + to[0]].X & Runs[from[1] * Grid + to[1]].Y & Runs[from[2] * Grid + to[2]].Z;
    }

    private static Vector128<int> Slots(Vector128<float> at) => Vector128.Min(Vector128.Max(
        Vector128.ConvertToInt32Native(Vector128.Floor(at)), Vector128<int>.Zero), Vector128.Create(Grid - 1));

    // Per run of boxes along an axis (from * Grid + to), every box of the grid inside it, for each axis
    private static readonly (ulong X, ulong Y, ulong Z)[] Runs = BuildRuns();

    private static (ulong X, ulong Y, ulong Z)[] BuildRuns()
    {
        var runs = new (ulong X, ulong Y, ulong Z)[Grid * Grid];
        for (var box = 0; box < Grid * Grid * Grid; box++)
        for (var from = 0; from < Grid; from++)
        for (var to = from; to < Grid; to++)
        {
            ref var run = ref runs[from * Grid + to];
            if (Within(box / (Grid * Grid))) run.X |= 1ul << box;
            if (Within(box / Grid % Grid)) run.Y |= 1ul << box;
            if (Within(box % Grid)) run.Z |= 1ul << box;

            bool Within(int at) => at >= from && at <= to;
        }
        return runs;
    }

    // Rounded outward, so the bounds hold every point of the box they came from
    private static uint Pack(Vector3 corner, bool up)
    {
        var steps = (corner - new Vector3(Origin)) / Unit;
        return Step(steps.X) | Step(steps.Y) << 8 | Step(steps.Z) << 16;

        uint Step(float value) => (uint)Math.Clamp(up ? MathF.Ceiling(value) : MathF.Floor(value), 0f, 255f);
    }
}
