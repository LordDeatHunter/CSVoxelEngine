using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using VoxelEngine.Effects.Lighting;
using static VoxelEngine.Chunks.Chunk;
using static VoxelEngine.Chunks.Meshing.ChunkFaceTables;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// GL-free voxel lighting: the wide light-volume BFS flood (sun + colored lamp light) and the
/// per-corner light/AO queries the mesher samples. Extracted from <see cref="Chunk"/>; reads
/// Chunk's shared geometry tables and light-volume constants through <c>using static Chunk</c>,
/// and the AO neighbor table through <c>using static ChunkFaceTables</c>.
/// </summary>
internal static class ChunkLighting
{
    // Same face normals as LightFaceDelta, for the air cell in front of a face
    internal static readonly int[] LightFaceDelta = new int[6];
    // The AO side/side/corner cells as light-volume index deltas (LightSize stride, not the
    // padded one), read by SmoothCornerLight
    private static readonly int[][] LightAODeltas = new int[6][];

    /// <summary>How far past the chunk's own cells the mesh build reads light: one cell, the AO side and corner
    /// samples and the cell in front of a border face.</summary>
    internal const int ReadMargin = 1;

    // Per light-volume cell: the level a cell must exceed to spread, max(1, its Manhattan distance to the read box
    // (the chunk's cells plus ReadMargin)). Light loses one level per step and no path is shorter than that distance,
    // so a cell at or under it cannot light a cell the build reads, while every cell on a path that does light one is
    // above it: the read box comes out exactly as from the full flood, the color slot rule included, and the rest of
    // the volume (never read) is left partial. Most of a cave's glow lies far out in the 46^3 volume.
    private static readonly byte[] SpreadFloor = BuildSpreadFloor();

    private static byte[] BuildSpreadFloor()
    {
        const int low = LightBorder - ReadMargin;
        const int high = LightBorder + Size - 1 + ReadMargin;
        var floor = new byte[LightCount];
        for (var lx = 0; lx < LightSize; lx++)
        for (var ly = 0; ly < LightSize; ly++)
        for (var lz = 0; lz < LightSize; lz++)
        {
            var distance = AxisDistance(lx) + AxisDistance(ly) + AxisDistance(lz);
            floor[(lx * LightSize + ly) * LightSize + lz] = (byte)Math.Clamp(distance, 1, 255);
        }
        return floor;

        static int AxisDistance(int l) => l < low ? low - l : l > high ? l - high : 0;
    }

    /// <summary>Whether light-volume index <paramref name="i"/> lies in the box the mesh build reads (the chunk's cells
    /// plus <see cref="ReadMargin"/>): the only cells the flood promises full values for.</summary>
    internal static bool InReadBox(int i)
    {
        const int low = LightBorder - ReadMargin;
        const int high = LightBorder + Size - 1 + ReadMargin;
        var lx = i / LightSq;
        var ly = i / LightSize % LightSize;
        var lz = i % LightSize;
        return lx >= low && lx <= high && ly >= low && ly <= high && lz >= low && lz <= high;
    }

    static ChunkLighting()
    {
        for (var i = 0; i < 6; i++)
        {
            LightFaceDelta[i] = LightDelta(CubeFaces[i].normal);

            var lightDeltas = new int[12];
            for (var j = 0; j < 4; j++)
            for (var k = 0; k < 3; k++)
                lightDeltas[j * 3 + k] = LightDelta(AONeighbors[i][j][k]);
            LightAODeltas[i] = lightDeltas;
        }
    }

    private static int LightDelta(Vector3 o) => (int)o.X * LightSq + (int)o.Y * LightSize + (int)o.Z;

    /// <summary>
    /// Minecraft-style smooth light of corner <paramref name="j"/> of face <paramref name="face"/>
    /// of the cell at <paramref name="lightBase"/>: sun and lamp light each summed over four
    /// samples - the air cell in front of the face and the side1, side2 and corner cells the AO
    /// of that corner reads - returned as <c>sunSum | blockSum &lt;&lt; 6 | tint &lt;&lt; 12</c>
    /// (each sum 0..60, so a vertex takes <c>sum / 60</c>, which equals <c>level / 15</c> exactly
    /// under uniform light; <c>tint</c> is the 10-bit <see cref="LightTint"/> code of the same four
    /// (level, slot) samples, so the low 12 bits alone are the light). A side sample that does not pass light is replaced by the front cell's value: a
    /// blocked cell always stores 0, so counting it would darken the corner a second time on top
    /// of the AO that cell already casts. The corner sample likewise counts only if it passes
    /// light and at least one side is open, so light never leaks in through a sealed diagonal. A
    /// substituted sample counts with the front cell's color slot as well as its level.
    /// <paramref name="j"/> follows the <c>CubeFaces[face].face</c> corner order, the same
    /// assumption the per-corner AO makes of a quad's positions.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SmoothCornerLight(int face, int j, byte[] sunLight, byte[] blockLight, int lightBase,
        ushort side1Id, ushort side2Id, ushort cornerId)
    {
        var front = lightBase + LightFaceDelta[face];
        var d = LightAODeltas[face];
        var passes = BlockType.PassesLightById;
        var open1 = passes[side1Id];
        var open2 = passes[side2Id];
        var openC = passes[cornerId] && (open1 || open2);
        var i1 = open1 ? lightBase + d[j * 3] : front;
        var i2 = open2 ? lightBase + d[j * 3 + 1] : front;
        var iC = openC ? lightBase + d[j * 3 + 2] : front;
        var sun = sunLight[front] + sunLight[i1] + sunLight[i2] + sunLight[iC];
        // blockLight holds level | slot << 4 (see ComputeLight)
        int bF = blockLight[front], b1 = blockLight[i1], b2 = blockLight[i2], bC = blockLight[iC];
        int lF = bF & BlockLevelMask, l1 = b1 & BlockLevelMask, l2 = b2 & BlockLevelMask, lC = bC & BlockLevelMask;
        var tint = LightTint.FromSamples(lF, bF >> 4, l1, b1 >> 4, l2, b2 >> 4, lC, bC >> 4);
        return sun | (lF + l1 + l2 + lC) << 6 | tint << 12;
    }

    /// <summary>
    /// The four <see cref="SmoothCornerLight"/> codes of face <paramref name="face"/> of the cell
    /// at padded index <paramref name="pIdx"/> (light index <paramref name="lightBase"/>), for an
    /// emitter to interpolate over the geometry it draws inside the cell (<see cref="FaceLight"/>).
    /// </summary>
    internal static FaceLight SmoothFaceLight(int face, ushort[] padded, int pIdx, byte[] sunLight,
        byte[] blockLight, int lightBase) =>
        FaceLight.FromCorners(face,
            SmoothCornerCode(face, 0, padded, pIdx, sunLight, blockLight, lightBase),
            SmoothCornerCode(face, 1, padded, pIdx, sunLight, blockLight, lightBase),
            SmoothCornerCode(face, 2, padded, pIdx, sunLight, blockLight, lightBase),
            SmoothCornerCode(face, 3, padded, pIdx, sunLight, blockLight, lightBase));

    private static int SmoothCornerCode(int face, int j, ushort[] padded, int pIdx, byte[] sunLight,
        byte[] blockLight, int lightBase)
    {
        var d = AODeltas[face];
        return SmoothCornerLight(face, j, sunLight, blockLight, lightBase,
            padded[pIdx + d[j * 3]], padded[pIdx + d[j * 3 + 1]], padded[pIdx + d[j * 3 + 2]]);
    }

    /// <summary>
    /// An emitter's light for face <paramref name="face"/>: the cell face's smooth corner light
    /// when the neighbor in front of it is open, otherwise the flat light of
    /// <paramref name="fallbackCell"/> - a face backed against an occluder must not average the
    /// occluder's zero light, or it renders black.
    /// </summary>
    internal static FaceLight EmitterFaceLight(int face, ushort[] padded, int pIdx, byte[] sunLight,
        byte[] blockLight, int lightBase, int fallbackCell) =>
        BlockType.Occludes(padded[pIdx + FaceNeighborDelta[face]])
            ? FaceLight.Flat(sunLight[fallbackCell], (byte)(blockLight[fallbackCell] & BlockLevelMask),
                (byte)(blockLight[fallbackCell] >> 4))
            : SmoothFaceLight(face, padded, pIdx, sunLight, blockLight, lightBase);

    /// <summary>
    /// Per-axis map from a light-volume coordinate (0..LightSize-1) to the neighborhood chunk
    /// index (0..2) and the block index inside it (0..Size-1). The volume spans LightBorder cells
    /// into each neighbor: [1, LightBorder) of the previous chunk, all of this one, then
    /// [0, LightBorder) of the next. Shared by FillLightSnapshot and ComputeLight so the block
    /// snapshot and the sun seeds can never disagree about which column a cell sits in.
    /// </summary>
    internal static void BuildLightAxisMap(Span<int> mapChunk, Span<int> mapLocal)
    {
        for (var l = 0; l < LightSize; l++)
        {
            if (l < LightBorder) { mapChunk[l] = 0; mapLocal[l] = l + 1; }
            else if (l < LightBorder + Size) { mapChunk[l] = 1; mapLocal[l] = l - LightBorder; }
            else { mapChunk[l] = 2; mapLocal[l] = l - LightBorder - Size; }
        }
    }

    /// <summary>
    /// Copies the LightSize^3 block volume centered on this chunk straight from the 3x3x3
    /// neighboring chunks' block storages, so the fill loop does zero dictionary lookups.
    /// <paramref name="neighbors"/> (each chunk's storage, read once) comes pre-resolved from <see cref="ChunkMeshBuilder.TryResolveNeighbors"/>,
    /// which guarantees the 6 face neighbors are present; the corner and edge slots may still
    /// be null and read as air, which only costs a little light accuracy in the diagonal
    /// corners of the wide light volume. Same thread-safety convention as FillPaddedSnapshot
    /// (block edits race the read; the edit's own remesh wins after).
    /// </summary>
    internal static void FillLightSnapshot(ushort[] ids, ChunkBlocks?[] neighbors)
    {
        // Per-axis map from volume coordinate to (chunk 0..2, local block 0..15). The volume
        // spans LightBorder cells into each neighbor: [1, LightBorder) of the previous
        // chunk, the full own chunk, then [0, LightBorder) of the next one.
        Span<int> mapChunk = stackalloc int[LightSize];
        Span<int> mapLocal = stackalloc int[LightSize];
        BuildLightAxisMap(mapChunk, mapLocal);

        // The z axis splits into runs of one neighbor chunk with consecutive local indices, so
        // each (lx, ly) row is a few span copies instead of a per-cell lookup. Every slot of
        // the map belongs to exactly one run, so a row is fully overwritten (the rented array
        // arrives dirty).
        Span<int> runStart = stackalloc int[LightSize];
        Span<int> runLength = stackalloc int[LightSize];
        var runCount = 0;
        for (var lz = 0; lz < LightSize; lz++)
        {
            var extends = lz > 0 && mapChunk[lz] == mapChunk[lz - 1] && mapLocal[lz] == mapLocal[lz - 1] + 1;
            if (extends) { runLength[runCount - 1]++; continue; }
            runStart[runCount] = lz;
            runLength[runCount] = 1;
            runCount++;
        }

        for (var lx = 0; lx < LightSize; lx++)
        for (var ly = 0; ly < LightSize; ly++)
        {
            var rowBase = (lx * LightSize + ly) * LightSize;
            var neighborRow = (mapChunk[lx] * 3 + mapChunk[ly]) * 3;
            var blockRow = (mapLocal[lx] << (2 * SizeShift)) | (mapLocal[ly] << SizeShift);
            for (var r = 0; r < runCount; r++)
            {
                var zStart = runStart[r];
                var target = ids.AsSpan(rowBase + zStart, runLength[r]);
                var neighbor = neighbors[neighborRow + mapChunk[zStart]];
                if (neighbor == null) { target.Clear(); continue; }
                // The low SizeShift bits of blockRow are 0, so blockRow | local == blockRow + local
                // and the run's local z indices are contiguous in Idx order.
                neighbor.CopyRun(blockRow | mapLocal[zStart], runLength[r], target);
            }
        }
    }

    /// <summary>
    /// Flood-fills skylight and lamp light over the wide light snapshot (see
    /// FillLightSnapshot), so lamps and skylight changes up to LightPropagationRadius
    /// blocks away still light this chunk's faces. Sun seeds are air or leaf cells at or
    /// above the terrain height (nothing generated is ever solid above it, and canopies
    /// pass light); lamp seeds are emissive cells. Both spread through air and leaves
    /// losing one level per block, so caves and overhangs fall off into darkness. All
    /// inputs are local (snapshot + height cache), so this is thread-safe and needs no
    /// cross-chunk state. Seeds all enter at the same max level, so a FIFO queue visits
    /// every cell at its final level first, each cell is enqueued at most once, and the
    /// caller-sized queue never overflows.
    /// <para>
    /// Every passable sky cell is set to 15, but only the sun seeds that touch a passable
    /// non-seed cell are queued. That is exact because every sun seed enters at the one max
    /// level and SpreadLight is a monotone max BFS: a seed whose passable neighbors are all 15
    /// writes nothing, and any shortest path from a seed to a lit cell can start at the last
    /// seed on it, which touches a non-seed and so is queued. Seeding sun at varying levels
    /// would break this.
    /// </para>
    /// <paramref name="sun"/> and <paramref name="block"/> must be zeroed and hold at
    /// least LightCount entries each, as must <paramref name="queue"/>.
    /// <para>
    /// <paramref name="emitterChunks"/> is a bit per 3x3x3 neighborhood slot (<see cref="EmitterChunks"/>): the lamp
    /// seed scan reads only the volume cells of the set slots, so a clear bit must mean the slot's chunk holds no
    /// emitter. Leaving it at <see cref="AllChunks"/> scans the whole volume. <paramref name="lampIds"/>, when not
    /// empty, must list every emitting id those slots hold: the scan then searches for them instead of looking up
    /// each cell's emission.
    /// </para>
    /// <para>
    /// <paramref name="block"/> stores <c>level | slot &lt;&lt; 4</c>: the lamp level in bits 0-3
    /// (<see cref="BlockLevelMask"/>) and the <see cref="BlockLightPalette"/> slot of the light's
    /// color in bits 4-6, so every read of a level must mask. <paramref name="sun"/> is plain
    /// levels. Returns whether any lamp seed carries a non-default slot; when none does, every
    /// slot is 0 and the byte is exactly the old level.
    /// </para>
    /// <para>
    /// A sun seed must also lie above the highest light-blocking cell in its volume column
    /// (<see cref="RaiseSeedsUnderSkyCover"/>). This shades ordinary opaque roofs and generated
    /// overhangs without changing the terrain heightmap used by far LOD, water and spawns.
    /// Every seed still enters at 15, and the rule reads only the volume's blocks, so streamed
    /// and generated copies compute the same light.
    /// </para>
    /// </summary>
    internal static bool ComputeLight(Chunk chunk, ushort[] ids, byte[] sun, byte[] block, int[] queue,
        int emitterChunks = AllChunks, ReadOnlySpan<ushort> lampIds = default)
    {
        var worldY0 = chunk.LowerBoundY - LightBorder;

        var head = 0;
        var tail = 0;

        // The LightSize^2 volume columns only ever land in the 3x3 chunk columns around this one
        // (LightBorder < Size), so their heightmaps are fetched once by GenerateMeshData into
        // MeshScratch.Columns (ChunkLighting.FillColumns) instead of probing the column source per
        // column (PERF_TODO C2). Same nine columns, same heights - only the number of probes changes.
        Span<int> mapChunk = stackalloc int[LightSize];
        Span<int> mapLocal = stackalloc int[LightSize];
        BuildLightAxisMap(mapChunk, mapLocal);

        var columns = MeshScratch.Current.Columns;

        // Sunlight seeds: air cells at or above the terrain height see the sky directly.
        // Leaves seed too: canopies pass light, so the sky reaches straight through them
        // (branch tops under leaves stay lit; only depth falloff dims deep cover). Tree
        // wood seeds as well (see PassesLight): a thin limb never casts a full shadow.
        // seedStart[col] is the first volume row of a column at or above its terrain height, so
        // ly >= seedStart[col] is exactly worldY0 + ly >= height (clamped into 0..LightSize).
        Span<int> seedStart = stackalloc int[LightSq];
        for (var lx = 0; lx < LightSize; lx++)
        {
            var columnRow = mapChunk[lx] * 3;
            var heightRow = mapLocal[lx] << SizeShift;
            var colRow = lx * LightSize;
            for (var lz = 0; lz < LightSize; lz++)
            {
                var height = columns[columnRow + mapChunk[lz]].Heights[heightRow | mapLocal[lz]];
                seedStart[colRow + lz] = Math.Clamp(height - worldY0, 0, LightSize);
            }
        }
        RaiseSeedsUnderSkyCover(ids, seedStart);

        SeedSun(ids, sun, queue, seedStart, ref tail);
        SpreadLight(ids, sun, queue, ref head, ref tail);

        // Lamp seeds: emissive cells glow at full strength, then spread like sunlight, each
        // carrying its color slot in bits 4-6.
        head = 0;
        tail = 0;
        var anyTinted = false;
        for (var xy = 0; xy < 9; xy++)
        {
            // The three z slots of one (x, y) slot pair; a row is searched once from its first set slot to its last
            var zSlots = emitterChunks >> xy * 3 & 7;
            if (zSlots != 0)
                anyTinted |= SeedLamps(ids, block, queue, xy, zSlots, lampIds, ref tail);
        }

        // All-default light keeps the plain pass: the values (slot bits all 0) and the cost are
        // exactly what they were before colored light existed
        if (anyTinted)
            SpreadBlockLight(ids, block, queue, ref head, ref tail);
        else
            SpreadLight(ids, block, queue, ref head, ref tail);
        return anyTinted;
    }

    /// <summary>
    /// Raises each volume column's first sun seed row to one above the highest light-blocking
    /// cell at or above it. Passing glass, leaves, fluids and partial blocks
    /// still expose the cells below to sky. A covering block does not pass the flood either.
    /// Scans each x plane top-down a whole z row at a time, so the reads stay contiguous: a column whose
    /// start has been raised past the current row skips the rest of its cells, which is exactly the
    /// per-column top-down scan stopping at its first cover. A row of nothing but air (the open sky) cannot
    /// cover anything and is passed over with one vectorized test.
    /// </summary>
    private static void RaiseSeedsUnderSkyCover(ushort[] ids, Span<int> seedStart)
    {
        var passes = BlockType.PassesLightById;
        var airPasses = passes[BlockType.Air];
        for (var lx = 0; lx < LightSize; lx++)
        {
            var plane = seedStart.Slice(lx * LightSize, LightSize);
            var lowest = Min(plane);
            for (var ly = LightSize - 1; ly >= lowest; ly--)
            {
                var rowBase = (lx * LightSize + ly) * LightSize;
                if (airPasses && ids.AsSpan(rowBase, LightSize).IndexOfAnyExcept(BlockType.Air) < 0) continue;
                for (var lz = 0; lz < LightSize; lz++)
                    if (ly >= plane[lz] && !passes[ids[rowBase + lz]])
                        plane[lz] = ly + 1;
            }
        }
    }

    /// <summary>
    /// Sets every sun seed (each column's cells from its raised <paramref name="seedStart"/> up) to 15 and
    /// queues the ones touching a passable non-seed cell: the cell above a seed is a seed or opaque, the one
    /// below is a non-seed only at the column's first seed row, and a lateral one only under its own
    /// column's start. Every cell at or above a raised start passes light (<see cref="RaiseSeedsUnderSkyCover"/>),
    /// so the seeds need no test of their own. Walks whole z rows so the writes stay contiguous; the queue
    /// order differs from a column walk, which the flood does not depend on (every seed enters at 15). A row
    /// above every start of its plane and every lateral start beside them is all seeds with none queued: one fill.
    /// </summary>
    private static void SeedSun(ushort[] ids, byte[] sun, int[] queue, Span<int> seedStart, ref int tail)
    {
        var passes = BlockType.PassesLightById;
        // An absent neighbor column counts as start 0, which never exceeds a row
        Span<int> sideTop = stackalloc int[LightSq];
        // Per x plane, the first row from which every cell is a seed queued by nobody
        Span<int> fillFrom = stackalloc int[LightSize];
        fillFrom.Clear();
        for (var lx = 0; lx < LightSize; lx++)
        for (var lz = 0; lz < LightSize; lz++)
        {
            var col = lx * LightSize + lz;
            var westStart = lx > 0 ? seedStart[col - LightSize] : 0;
            var eastStart = lx < LightSize - 1 ? seedStart[col + LightSize] : 0;
            var northStart = lz > 0 ? seedStart[col - 1] : 0;
            var southStart = lz < LightSize - 1 ? seedStart[col + 1] : 0;
            sideTop[col] = Math.Max(Math.Max(westStart, eastStart), Math.Max(northStart, southStart));
            fillFrom[lx] = Math.Max(fillFrom[lx], Math.Max(sideTop[col], seedStart[col] + 1));
        }

        for (var lx = 0; lx < LightSize; lx++)
        {
            var colRow = lx * LightSize;
            var plane = seedStart.Slice(colRow, LightSize);
            for (var ly = Min(plane); ly < LightSize; ly++)
            {
                var rowBase = (colRow + ly) * LightSize;
                if (ly >= fillFrom[lx])
                {
                    sun.AsSpan(rowBase, LightSize).Fill(15);
                    continue;
                }

                for (var lz = 0; lz < LightSize; lz++)
                {
                    var start = plane[lz];
                    if (ly < start) continue;
                    var col = colRow + lz;
                    var i = rowBase + lz;
                    sun[i] = 15;

                    var touchesNonSeed = ly == start && ly > 0 && passes[ids[i - LightSize]];
                    if (!touchesNonSeed && ly < sideTop[col])
                    {
                        touchesNonSeed = (lx > 0 && seedStart[col - LightSize] > ly && passes[ids[i - LightSq]])
                            || (lx < LightSize - 1 && seedStart[col + LightSize] > ly && passes[ids[i + LightSq]])
                            || (lz > 0 && plane[lz - 1] > ly && passes[ids[i - 1]])
                            || (lz < LightSize - 1 && plane[lz + 1] > ly && passes[ids[i + 1]]);
                    }

                    if (touchesNonSeed) queue[tail++] = i;
                }
            }
        }
    }

    private static int Min(ReadOnlySpan<int> values)
    {
        var min = int.MaxValue;
        foreach (var v in values) min = Math.Min(min, v);
        return min;
    }

    /// <summary>Every bit of the 3x3x3 neighborhood: <see cref="ComputeLight"/> scans the whole volume for lamps.</summary>
    internal const int AllChunks = (1 << 27) - 1;

    /// <summary>The most distinct emitting ids <see cref="EmitterChunks"/> lists: the count a vectorized
    /// <c>IndexOfAny</c> searches for at once. More fall back to a per-cell emission lookup.</summary>
    internal const int MaxLampIds = 5;

    /// <summary>
    /// The neighborhood slots (bit <c>(cx * 3 + cy) * 3 + cz</c>, the <see cref="FillLightSnapshot"/> order)
    /// whose storage may hold an emitting block, from each storage's id set rather than its cells: a
    /// palette can keep stale ids, so a set bit only means "scan it". Call it after
    /// <see cref="FillLightSnapshot"/> on the same storages: palettes are append-only, so every id the copy
    /// read is still listed, even when an edit lands in between. A null slot reads as air and is clear.
    /// <paramref name="lampIds"/> (<see cref="MaxLampIds"/> long) receives the distinct emitting ids of the set slots
    /// and <paramref name="lampIdCount"/> their number, or 0 when they do not fit or a Direct storage leaves them
    /// unknown (the scan then looks every cell up).
    /// </summary>
    internal static int EmitterChunks(ChunkBlocks?[] neighbors, Span<ushort> lampIds, out int lampIdCount)
    {
        var emission = BlockType.Emission;
        var mask = 0;
        lampIdCount = 0;
        var idsKnown = true;
        for (var slot = 0; slot < 27; slot++)
        {
            var storage = neighbors[slot];
            if (storage == null) continue;
            // A Direct storage's id set is its 4,096 cells: no cheaper than scanning them in the volume
            if (storage.Mode == ChunkBlocks.StorageMode.Direct)
            {
                mask |= 1 << slot;
                idsKnown = false;
                continue;
            }

            foreach (var id in storage.IdSpan)
            {
                if (emission[id] == 0) continue;
                mask |= 1 << slot;
                if (!idsKnown || lampIds[..lampIdCount].Contains(id)) continue;
                if (lampIdCount == MaxLampIds) idsKnown = false;
                else lampIds[lampIdCount++] = id;
            }
        }

        if (!idsKnown) lampIdCount = 0;
        return mask;
    }

    /// <summary>
    /// Seeds the lamps in the volume rows of neighborhood slot pair <paramref name="xy"/> (<c>cx * 3 + cy</c>), from
    /// the first z slot set in <paramref name="zSlots"/> to the last: each emissive cell glows at its emission with its
    /// color slot in bits 4-6, and is queued. A z slot in between that is not set holds no emitter, so searching it
    /// too finds nothing extra. Returns whether any seed carries a non-default color slot. A non-empty
    /// <paramref name="lampIds"/> holds every emitting id there, so each row is searched for them; otherwise every
    /// cell's emission is looked up.
    /// </summary>
    private static bool SeedLamps(ushort[] ids, byte[] block, int[] queue, int xy, int zSlots,
        ReadOnlySpan<ushort> lampIds, ref int tail)
    {
        var emissionById = BlockType.Emission;
        var (x0, x1) = SlotRange(xy / 3);
        var (y0, y1) = SlotRange(xy % 3);
        var z0 = SlotRange(BitOperations.TrailingZeroCount(zSlots)).Start;
        var z1 = SlotRange(BitOperations.Log2((uint)zSlots)).End;
        var anyTinted = false;
        for (var lx = x0; lx < x1; lx++)
        for (var ly = y0; ly < y1; ly++)
        {
            var rowStart = (lx * LightSize + ly) * LightSize + z0;
            if (lampIds.IsEmpty)
            {
                for (var i = rowStart; i < rowStart + z1 - z0; i++)
                    if (emissionById[ids[i]] != 0) anyTinted |= SeedLamp(ids, block, queue, i, ref tail);
                continue;
            }

            var row = ids.AsSpan(rowStart, z1 - z0);
            for (var k = row.IndexOfAny(lampIds); k >= 0;)
            {
                anyTinted |= SeedLamp(ids, block, queue, rowStart + k, ref tail);
                var next = row[(k + 1)..].IndexOfAny(lampIds);
                k = next < 0 ? -1 : k + 1 + next;
            }
        }
        return anyTinted;

        // The volume rows of neighborhood index 0, 1 or 2 along one axis (BuildLightAxisMap)
        static (int Start, int End) SlotRange(int index) => index switch
        {
            0 => (0, LightBorder),
            1 => (LightBorder, LightBorder + Size),
            _ => (LightBorder + Size, LightSize),
        };
    }

    // One lamp seed at volume cell i: its emission with its color slot in bits 4-6, queued. Returns whether the slot
    // is not the default one.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SeedLamp(ushort[] ids, byte[] block, int[] queue, int i, ref int tail)
    {
        var id = ids[i];
        var colorSlot = BlockType.LightSlot[id];
        block[i] = (byte)(BlockType.Emission[id] | colorSlot << 4);
        queue[tail++] = i;
        return colorSlot != 0;
    }

    /// <summary>
    /// The nine chunk columns' terrain around chunk (chunkX, chunkZ), written to
    /// columns[dx * 3 + dz] for chunk column (chunkX - 1 + dx, chunkZ - 1 + dz). Because
    /// LightBorder (15) is smaller than Size (16) the light volume never reaches past those nine,
    /// and neither does the padded snapshot's water-surface lookup or the +1 tint corners, so
    /// fetching them once replaces LightSize^2 cache probes (PERF_TODO C2) and serves every
    /// terrain read of the build. Returns false when <paramref name="source"/> lacks one (a
    /// streamed column that has not arrived): the build must then be abandoned, never fed a
    /// substitute, and the dirty gate in <see cref="ChunkManager"/> keeps such a build from being
    /// scheduled in the first place. The worldgen source always fills all nine.
    /// </summary>
    internal static bool FillColumns(IColumnSource source, int chunkX, int chunkZ, ColumnTerrain[] columns)
    {
        for (var dx = 0; dx < 3; dx++)
        for (var dz = 0; dz < 3; dz++)
            if (!source.TryGet(chunkX - 1 + dx, chunkZ - 1 + dz, out columns[dx * 3 + dz]))
                return false;
        return true;
    }

    /// <summary>
    /// <see cref="SpreadLight"/> for lamp light that carries a color slot (<c>level | slot
    /// &lt;&lt; 4</c>). The dominant-color rule: a cell takes the slot of whichever source reaches
    /// it brightest, and at an equal level the lower slot wins. A tie re-enqueues the cell so the
    /// lower slot keeps spreading; that terminates because at a fixed level a cell's slot only ever
    /// decreases. Both rules are order-free, so the result is a function of the seed set alone -
    /// not of BFS order or where the volume starts - and neighboring chunks agree at their seams
    /// wherever both volumes see the same seeds.
    /// <para>
    /// Because a cell can be enqueued more than once here, bit 7 of its byte marks "waiting in the
    /// queue": a cell already waiting is updated in place rather than queued again, so at most
    /// LightCount entries are ever live and the queue runs as a ring over its first LightCount
    /// slots. Every entry clears its mark when it is dequeued, so all marks are gone on return.
    /// </para>
    /// </summary>
    internal static void SpreadBlockLight(ushort[] ids, byte[] levels, int[] queue, ref int head, ref int tail)
    {
        var floor = SpreadFloor;
        // The seeds are queued unmarked at [head, tail); mark them
        for (var i = head; i < tail; i++) levels[queue[i]] |= QueuedMark;
        var count = tail - head;
        var h = head % LightCount;
        var t = tail % LightCount;
        while (count > 0)
        {
            var c = queue[h];
            h = h + 1 == LightCount ? 0 : h + 1;
            count--;
            var value = (byte)(levels[c] & ~QueuedMark);
            levels[c] = value;
            var level = value & BlockLevelMask;
            if (level <= floor[c]) continue;
            var next = level - 1;
            var slotBits = value & BlockSlotMask;

            var lx = c / LightSq;
            var rem = c - lx * LightSq;
            var ly = rem / LightSize;
            var lz = rem - ly * LightSize;

            if (lx > 0) RaiseTinted(ids, levels, queue, ref t, ref count, c - LightSq, next, slotBits);
            if (lx < LightSize - 1) RaiseTinted(ids, levels, queue, ref t, ref count, c + LightSq, next, slotBits);
            if (ly > 0) RaiseTinted(ids, levels, queue, ref t, ref count, c - LightSize, next, slotBits);
            if (ly < LightSize - 1) RaiseTinted(ids, levels, queue, ref t, ref count, c + LightSize, next, slotBits);
            if (lz > 0) RaiseTinted(ids, levels, queue, ref t, ref count, c - 1, next, slotBits);
            if (lz < LightSize - 1) RaiseTinted(ids, levels, queue, ref t, ref count, c + 1, next, slotBits);
        }
        head = tail = 0;
    }

    // Bit 7 of a blockLight byte while SpreadBlockLight has the cell waiting in its queue
    private const byte QueuedMark = 0x80;

    // Color slot bits of a blockLight byte
    private const int BlockSlotMask = 0x70;

    /// <summary>One neighbor step of <see cref="SpreadBlockLight"/>: a dimmer neighbor, or an
    /// equally lit one holding a higher slot, takes <c>next | slotBits</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void RaiseTinted(ushort[] ids, byte[] levels, int[] queue, ref int tail, ref int count,
        int n, int next, int slotBits)
    {
        if (!PassesLight(ids[n])) return;
        var ln = levels[n];
        var nl = ln & BlockLevelMask;
        // next > 0 always holds here (the caller's level is at least 2)
        if (nl > next || (nl == next && slotBits >= (ln & BlockSlotMask))) return;
        if ((ln & QueuedMark) != 0)
        {
            // Already waiting: its turn will spread the new value
            levels[n] = (byte)(next | slotBits | QueuedMark);
            return;
        }
        levels[n] = (byte)(next | slotBits | QueuedMark);
        queue[tail] = n;
        tail = tail + 1 == LightCount ? 0 : tail + 1;
        count++;
    }

    /// <summary>Whether voxel light travels through a block: air, plus leaves, whose canopy
    /// stays lit through instead of casting solid shade, plus tree wood, which is mostly far
    /// thinner than a full cube and should dapple rather than block, plus the
    /// ankle-high pebbles, which are too small to shade. Everything else
    /// (rock, planks) still blocks. AO likewise ignores leaves and thin shapes
    /// (see <see cref="BlockType.OccludesAO"/>); geometry culling does not
    /// (see <see cref="BlockType.Occludes"/>). Which blocks pass is data now:
    /// <c>light.passes</c> in each block's JSON, defaulting to "not a full cube".</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool PassesLight(ushort blockId) => BlockType.PassesLightById[blockId];

    /// <summary>One BFS pass: spreads <paramref name="levels"/> through light-passing cells
    /// (see <see cref="PassesLight"/>) of the light snapshot, losing one level per block.
    /// Shared by the sun and lamp passes. Every cell is still enqueued at most once, since
    /// every traversal costs exactly one level.</summary>
    internal static void SpreadLight(ushort[] ids, byte[] levels, int[] queue, ref int head, ref int tail)
    {
        var passes = BlockType.PassesLightById;
        var floor = SpreadFloor;
        while (head < tail)
        {
            var c = queue[head++];
            var level = levels[c];
            if (level <= floor[c]) continue;
            var next = (byte)(level - 1);

            var lx = c / LightSq;
            var rem = c - lx * LightSq;
            var ly = rem / LightSize;
            var lz = rem - ly * LightSize;

            if (lx > 0 && passes[ids[c - LightSq]] && levels[c - LightSq] < next)
                { levels[c - LightSq] = next; queue[tail++] = c - LightSq; }
            if (lx < LightSize - 1 && passes[ids[c + LightSq]] && levels[c + LightSq] < next)
                { levels[c + LightSq] = next; queue[tail++] = c + LightSq; }
            if (ly > 0 && passes[ids[c - LightSize]] && levels[c - LightSize] < next)
                { levels[c - LightSize] = next; queue[tail++] = c - LightSize; }
            if (ly < LightSize - 1 && passes[ids[c + LightSize]] && levels[c + LightSize] < next)
                { levels[c + LightSize] = next; queue[tail++] = c + LightSize; }
            if (lz > 0 && passes[ids[c - 1]] && levels[c - 1] < next)
                { levels[c - 1] = next; queue[tail++] = c - 1; }
            if (lz < LightSize - 1 && passes[ids[c + 1]] && levels[c + 1] < next)
                { levels[c + 1] = next; queue[tail++] = c + 1; }
        }
    }

    /// <summary>Light-volume index of a chunk-local block.</summary>
    internal static int LightIdx(int x, int y, int z) =>
        ((x + LightBorder) * LightSize + (y + LightBorder)) * LightSize + (z + LightBorder);
}
