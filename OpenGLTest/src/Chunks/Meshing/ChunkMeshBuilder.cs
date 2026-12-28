using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Data;
using VoxelEngine.Rendering.Geometry;
using static VoxelEngine.Chunks.Chunk;
using static VoxelEngine.Chunks.Meshing.ChunkLighting;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>The per-chunk mesh build behind <see cref="Chunk.GenerateMeshData(ChunkManager)"/>: neighborhood resolve, padded and light snapshots, the light flood (<see cref="ChunkLighting"/>) and the per-voxel emitter loop after <see cref="ChunkMesher.EmitGreedyFaces"/>. Runs on mesh pool threads and on the main thread; allocation-free apart from the result, with every scratch array rented or thread-static.</summary>
internal static class ChunkMeshBuilder
{
    /// <inheritdoc cref="Chunk.GenerateMeshData(ChunkManager, bool)"/>
    internal static ChunkMeshData? GenerateMeshData(Chunk chunk, ChunkManager chunkManager, bool greedy, bool shadowCasters)
    {
        // Resolve before renting or touching anything: an abandoned build should cost nothing.
        // The neighborhood lives in the thread's mesh scratch, not in two fresh arrays.
        var scratch = MeshScratch.Current;
        var neighbors = scratch.Neighbors;
        var neighborBlocks = scratch.NeighborBlocks;
        var neighborStates = scratch.NeighborStates;
        // Pessimistic until the resolve has looked: an edge or corner neighbor that arrives
        // between its probe and the settle below must still find this chunk flagged
        chunk.LitWithMissingNeighbor = true;
        if (!TryResolveNeighbors(chunk, chunkManager, neighbors, neighborBlocks, neighborStates))
        {
            scratch.ClearNeighbors();
            return null;
        }
        chunk.LitWithMissingNeighbor = Array.IndexOf(neighbors, null) >= 0;

        // Nothing to draw: either all air, or a solid block of occluders whose six neighbors
        // seal every boundary face. The second case is most of the deep terrain in the load
        // sphere, and skipping it saves the light flood and the per-voxel walk below.
        if (chunk.SolidCount == 0 || IsFullyEnclosed(chunk, neighborBlocks))
        {
            // The resolve fills only the slots it finds, so a stale neighbor left here would let
            // this thread's next build pass the missing-face-neighbor check
            scratch.ClearNeighbors();
            return new ChunkMeshData([], [], [], [], false)
                { Visibility = chunk.SolidCount == 0 ? ChunkVisibility.All : 0UL };
        }

        // The nine chunk columns' terrain (heights, water levels, corner climate), resolved once
        // for the light flood, the water-surface codes and the tint. False is a streamed column
        // that has not arrived: the caller re-dirties exactly as for a vanished neighbor. Nothing
        // has been rented yet, so this exit needs no finally.
        if (!ChunkLighting.FillColumns(chunkManager.ColumnSource, (int)chunk.Position.X, (int)chunk.Position.Z, scratch.Columns))
        {
            scratch.ClearNeighbors();
            scratch.ClearColumns();
            return null;
        }

        var padded = ArrayPool<ushort>.Shared.Rent(PaddedCount);
        var paddedState = ArrayPool<byte>.Shared.Rent(PaddedCount);
        // Rented arrays arrive dirty: the light snapshot is fully overwritten by the fill,
        // but the outputs must start at zero. Oversized rents are fine — everything below
        // only touches the first LightCount entries.
        var lightBlocks = ArrayPool<ushort>.Shared.Rent(LightCount);
        var sunLight = ArrayPool<byte>.Shared.Rent(LightCount);
        var blockLight = ArrayPool<byte>.Shared.Rent(LightCount);
        var queue = ArrayPool<int>.Shared.Rent(LightCount);
        try
        {
            // A server world draws nothing: it only needs the light its mobs, crops and spawns read
            var lightOnly = chunkManager.BuildsLightOnly;
            var wheelHubs = scratch.WheelHubs;
            wheelHubs.Clear();
            if (!lightOnly)
            {
                FillPaddedSnapshot(padded, paddedState, neighborBlocks, neighborStates);
                SeeThroughFlooded(padded, paddedState, wheelHubs);
            }
            FillLightSnapshot(lightBlocks, neighborBlocks);
            Span<ushort> lampIds = stackalloc ushort[MaxLampIds];
            var emitterChunks = EmitterChunks(neighborBlocks, lampIds, out var lampIdCount);
            var visibility = ChunkVisibility.Compute(neighborBlocks[13]!);
            // The chunk below's heaters, for the hot water vents (slot 10 is the -y face neighbor)
            scratch.AnyHeatersBelow = !lightOnly && HotWaterCells.FillBelow(neighborBlocks[10], scratch.HeatersBelow);
            if (!lightOnly) scratch.FillSecondBelow(neighborBlocks[10]);
            scratch.ClearNeighbors();
            Array.Clear(sunLight, 0, LightCount);
            Array.Clear(blockLight, 0, LightCount);
            var anyTinted = ComputeLight(chunk, lightBlocks, sunLight, blockLight, queue, emitterChunks, lampIds[..lampIdCount]);
            // Keep the chunk's own cells of the flood for entity lighting, published by UpdateMesh
            // with the mesh they belong to. A chunk lit by colored light appends a second half holding each cell's color slot.
            var packed = scratch.PackedLight.AsSpan(0, anyTinted ? BlockCount * 2 : BlockCount);
            var anySun = false;
            for (var x = 0; x < Size; x++)
            for (var y = 0; y < Size; y++)
            for (var z = 0; z < Size; z++)
            {
                var li = LightIdx(x, y, z);
                var b = blockLight[li];
                anySun |= sunLight[li] != 0;
                packed[Idx(x, y, z)] = (byte)(sunLight[li] << 4 | (b & BlockLevelMask));
                if (anyTinted) packed[BlockCount + Idx(x, y, z)] = (byte)(b >> 4);
            }
            var light = chunk.LightArrayOf(packed);
            if (lightOnly)
                return new ChunkMeshData([], [], [], [], false) { Light = light, Visibility = visibility, HasSkyLight = anySun };
            return GenerateMeshDataFromSnapshot(chunk, padded, paddedState, sunLight, blockLight, chunkManager.MeshBuffers, greedy,
                    shadowCasters, chunkManager.ChopDamage, chunkManager.SwingingCells, wheelHubs)
                with { Light = light, Visibility = visibility, HasSkyLight = anySun };
        }
        finally
        {
            ArrayPool<ushort>.Shared.Return(padded);
            ArrayPool<byte>.Shared.Return(paddedState);
            ArrayPool<ushort>.Shared.Return(lightBlocks);
            ArrayPool<byte>.Shared.Return(sunLight);
            ArrayPool<byte>.Shared.Return(blockLight);
            ArrayPool<int>.Shared.Return(queue);
            scratch.ClearColumns();
        }
    }

    // Slots of the six face-adjacent chunks in the 3x3x3 (cx*3+cy)*3+cz neighborhood
    // (slot 13 is this chunk itself). Meshing cannot proceed without these; the twenty
    // edge and corner slots only feed light and fluid corner heights, so they may be null.
    private static readonly int[] FaceNeighborSlots = [4, 10, 12, 14, 16, 22];

    /// <summary>
    /// Resolves the 3x3x3 chunk neighborhood once per mesh build, so both snapshot fills work
    /// from the same picture of the world instead of each racing the loader on its own. A
    /// neighbor that exists but has no block data yet counts as absent, exactly like one that
    /// was never loaded. Returns false when any of the six FACE neighbors is missing, which
    /// makes the mesh unbuildable (see <see cref="GenerateMeshData"/>); edge and corner
    /// neighbors are allowed to stay null and read as air. Each chunk's block storage
    /// and state array are read once into <paramref name="neighborBlocks"/> and <paramref name="neighborStates"/>,
    /// so every reader of this build sees the same object even when an edit upgrades a storage meanwhile.
    /// </summary>
    internal static bool TryResolveNeighbors(Chunk chunk, ChunkManager chunkManager, Chunk?[] neighbors,
        ChunkBlocks?[] neighborBlocks, byte[]?[] neighborStates)
    {
        // Hoisted out of the 26 probes below, and FLOORED rather than truncated so this path
        // into the chunk key matches VoxelCoords.ChunkPosOf's convention on the negative side
        var px = MathUtils.FloorToInt(chunk.Position.X);
        var py = MathUtils.FloorToInt(chunk.Position.Y);
        var pz = MathUtils.FloorToInt(chunk.Position.Z);

        for (var cx = 0; cx < 3; cx++)
        for (var cy = 0; cy < 3; cy++)
        for (var cz = 0; cz < 3; cz++)
        {
            var ni = (cx * 3 + cy) * 3 + cz;
            if (ni == 13)
            {
                neighbors[ni] = chunk;
                neighborBlocks[ni] = chunk.Storage;
                neighborStates[ni] = chunk.StateArray;
                continue;
            }

            // Each neighbor's storage and state array are read once into the arrays: both fields are
            // volatile, and a main-thread edit may upgrade the one or allocate the other mid-build
            if (chunkManager.Chunks.TryGetValue(px + cx - 1, py + cy - 1, pz + cz - 1, out var neighbor)
                && neighbor.IsBlockDataReady)
            {
                neighbors[ni] = neighbor;
                neighborBlocks[ni] = neighbor.Storage;
                neighborStates[ni] = neighbor.StateArray;
                continue;
            }

            // The scratch is thread-static: a slot an earlier build filled must not survive as
            // a stale neighbor of this one
            neighbors[ni] = null;
            neighborBlocks[ni] = null;
            neighborStates[ni] = null;
        }

        foreach (var slot in FaceNeighborSlots)
        {
            if (neighbors[slot] == null)
                return false;
        }

        return true;
    }

    /// <summary>
    /// True when every cell of this chunk occludes and the 16x16 plane of each face
    /// neighbor that touches this chunk occludes too, so no face of any block can be seen.
    /// An air pocket anywhere inside (<c>_solidCount &lt; BlockCount</c>) has real faces around
    /// it and fails the test. A storage whose ids all occlude answers at once (O(1) for a Uniform
    /// chunk, one palette walk for an Indexed one); otherwise the cells decide, since a palette can
    /// keep a stale entry (the air of a chunk filled by edits). Reads the storages captured by
    /// <see cref="TryResolveNeighbors"/>, the same tolerated race as the snapshot fills: an edit's
    /// own remesh of both chunks wins afterwards.
    /// </summary>
    private static bool IsFullyEnclosed(Chunk chunk, ChunkBlocks?[] blocks)
    {
        if (chunk.SolidCount != BlockCount) return false;

        var occludes = BlockType.OccludesById;
        var own = blocks[13]!;
        if (!AllIdsOcclude(own, occludes))
        {
            for (var i = 0; i < BlockCount; i++)
            {
                if (!occludes[own.Get(i)]) return false;
            }
        }

        // Face neighbors (slot = (cx*3+cy)*3+cz): the plane that faces this chunk is the
        // neighbor's far plane along that axis, walked as origin + a * strideA + b * strideB.
        const int strideX = 1 << (2 * SizeShift), strideY = 1 << SizeShift, strideZ = 1;
        return SealsFace(blocks[4]!, occludes, Idx(Size - 1, 0, 0), strideY, strideZ)
            && SealsFace(blocks[22]!, occludes, Idx(0, 0, 0), strideY, strideZ)
            && SealsFace(blocks[10]!, occludes, Idx(0, Size - 1, 0), strideX, strideZ)
            && SealsFace(blocks[16]!, occludes, Idx(0, 0, 0), strideX, strideZ)
            && SealsFace(blocks[12]!, occludes, Idx(0, 0, Size - 1), strideX, strideY)
            && SealsFace(blocks[14]!, occludes, Idx(0, 0, 0), strideX, strideY);
    }

    // Whether every id a storage may hold occludes. Never claimed for Direct, whose id span is its
    // cells: the exact cell walk costs the same and stops at the first open cell.
    private static bool AllIdsOcclude(ChunkBlocks storage, bool[] occludes)
    {
        if (storage.Mode == ChunkBlocks.StorageMode.Direct) return false;
        foreach (var id in storage.IdSpan)
        {
            if (!occludes[id]) return false;
        }
        return true;
    }

    // Whether the 16x16 plane of a face neighbor that touches this chunk occludes in every cell.
    private static bool SealsFace(ChunkBlocks neighbor, bool[] occludes, int origin, int strideA, int strideB)
    {
        if (AllIdsOcclude(neighbor, occludes)) return true;
        for (var a = 0; a < Size; a++)
        for (var b = 0; b < Size; b++)
        {
            if (!occludes[neighbor.Get(origin + a * strideA + b * strideB)]) return false;
        }
        return true;
    }

    /// <summary>
    /// Copies this chunk plus a 1-block border from the 26 surrounding chunks' storages into a flat
    /// snapshot, so meshing does zero dictionary lookups: each padded row is one cell of the -z
    /// neighbor, one 16-cell <see cref="ChunkBlocks.CopyRun"/> and one cell of the +z neighbor. <paramref name="paddedState"/> is
    /// filled the same way with the per-block state bytes the fluid emitter needs (0 where the
    /// neighbor chunk is missing or has no state array yet). The arrays come pre-resolved from
    /// <see cref="TryResolveNeighbors"/>, so the 6 face neighbors are always present; a null
    /// edge or corner slot reads as air, which only affects fluid corner heights.
    /// </summary>
    internal static void FillPaddedSnapshot(ushort[] padded, byte[] paddedState, ChunkBlocks?[] blocks, byte[]?[] neighborStates)
    {
        for (var px = 0; px < Padded; px++)
        {
            var cx = px == 0 ? 0 : px == Padded - 1 ? 2 : 1;
            var lx = (px - 1) & SizeMask;

            for (var py = 0; py < Padded; py++)
            {
                var cy = py == 0 ? 0 : py == Padded - 1 ? 2 : 1;
                var ly = (py - 1) & SizeMask;
                var rowBase = px * PaddedSq + py * Padded;
                var neighborRow = (cx * 3 + cy) * 3;
                var blockRow = Idx(lx, ly, 0);

                padded[rowBase] = blocks[neighborRow]?.Get(blockRow | SizeMask) ?? BlockType.Air;
                var middle = padded.AsSpan(rowBase + 1, Size);
                if (blocks[neighborRow + 1] is { } run) run.CopyRun(blockRow, Size, middle);
                else middle.Clear();
                padded[rowBase + Padded - 1] = blocks[neighborRow + 2]?.Get(blockRow) ?? BlockType.Air;

                for (var pz = 0; pz < Padded; pz++)
                {
                    var cz = pz == 0 ? 0 : pz == Padded - 1 ? 2 : 1;
                    paddedState[rowBase + pz] = neighborStates[neighborRow + cz]?[blockRow | ((pz - 1) & SizeMask)] ?? 0;
                }
            }
        }
    }

    /// <summary>
    /// Turns every cell of the snapshot that a fluid flows through (<see cref="FloodedBlocks"/>: a water wheel) into the
    /// fluid in it, or air, so the surface, its slopes and every neighbor mesh as if the wheel were not there: no hole and
    /// no dry box. The chunk draws nothing of a wheel; its hubs inside this chunk go into <paramref name="hubs"/>, whose
    /// models the part pass draws (<see cref="Chunk.PartCells"/>).
    /// </summary>
    internal static void SeeThroughFlooded(ushort[] padded, byte[] paddedState, List<ushort> hubs)
    {
        for (var i = 0; i < PaddedCount; i++)
        {
            if (!FloodedBlocks.IsFloodable(padded[i])) continue;
            if (BlockType.ById[padded[i]]!.WheelRimId != 0)
            {
                int x = i / PaddedSq - 1, y = i / Padded % Padded - 1, z = i % Padded - 1;
                if ((uint)x < Size && (uint)y < Size && (uint)z < Size) hubs.Add((ushort)Idx(x, y, z));
            }
            FloodedBlocks.See(ref padded[i], ref paddedState[i]);
        }
    }

    /// <summary>
    /// Moves the greedy pass's blended quads (the first <paramref name="greedyCount"/> vertices: ice, glass,
    /// the forcefield) behind the per-cell ones (the fluids, panes), each part in its own order. It moves the vertices,
    /// because the indices are the same pattern for every mesh (<c>QuadIndices</c>). The translucent pass writes depth and sorts only whole chunks, so inside a
    /// chunk the draw order decides what blends over what: a frozen lake's water surface lies under its ice
    /// lid and must draw first, or the ice wins the depth test and the water behind it is never drawn.
    /// </summary>
    internal static void DrawGreedyBlendedLast(List<Vertex> vertices, int greedyCount)
    {
        if (greedyCount == 0 || greedyCount == vertices.Count) return;
        var span = CollectionsMarshal.AsSpan(vertices);
        span[..greedyCount].Reverse();
        span[greedyCount..].Reverse();
        span.Reverse();
    }

    /// <summary>
    /// Turns the padded block snapshot into vertices. Plain full cubes (<see cref="BlockType.IsGreedy"/>)
    /// go through the binary greedy pass first (<see cref="ChunkMesher.EmitGreedyFaces"/>), which merges
    /// identical neighboring faces into one quad; <see cref="VoxelEmitter"/> then emits every other cell. With
    /// <paramref name="shadowCasters"/> (and the greedy pass) the opaque lists also carry the depth-only caster
    /// quads, laid out by <see cref="ShadowCasterMesh.Compose"/>.
    /// </summary>
    private static ChunkMeshData GenerateMeshDataFromSnapshot(Chunk chunk, ushort[] padded, byte[] paddedState,
        byte[] sunLight, byte[] blockLight, MeshBufferPool pool, bool greedy, bool shadowCasters, WoodDamage chopDamage,
        SwingingCells swinging, List<ushort> wheelHubs)
    {
        // The opaque lists are a pooled build scratch, copied into pooled lists of the right size at the end
        // (MeshBufferPool.TakeBuilt), which ChunkManager returns once the mesh is on the GPU. The blended lists are
        // rented only at their first emission: a dry chunk must not consume pooled wet buffers, since empty
        // translucent lists are deliberately not retained by the chunk pool.
        var scratch = pool.RentBuildScratch();
        var emitter = new VoxelEmitter(padded, paddedState, sunLight, blockLight, MeshScratch.Current.Columns,
            (int)chunk.Position.X * Size, chunk.LowerBoundY, (int)chunk.Position.Z * Size, pool, chopDamage, swinging,
            scratch.Vertices, scratch.Indices);

        MeshScratch.Current.SpikeFaces.Clear();
        var casters = greedy && shadowCasters ? ShadowCasterMesh.Begin() : null;
        if (greedy)
            ChunkMesher.EmitGreedyFaces(MeshScratch.Current, padded, paddedState,
                emitter.WorldX0, emitter.WorldY0, emitter.WorldZ0, sunLight, blockLight,
                emitter.Vertices, emitter.Indices, ref emitter.IndexOffset, pool,
                ref emitter.TVertices, ref emitter.TIndices, ref emitter.TIndexOffset, in emitter.Fields, casters, chunk.GrowsClusters);
        var greedyBlended = emitter.TVertices?.Count ?? 0;

        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
        for (var z = 0; z < Size; z++)
        {
            // Already emitted (merged) by the greedy pass above
            if (greedy && BlockType.IsGreedy(padded[VoxelEmitter.PaddedIndex(x, y, z)])) continue;
            emitter.Emit(x, y, z);
        }

        if (emitter.TVertices != null) DrawGreedyBlendedLast(emitter.TVertices, greedyBlended);

        int casterIndexStart = 0, casterIndexCount = 0, finIndexStart = 0, finIndexCount = 0, spreadIndexCount = 0;
        var (vertices, indices) = casters != null
            ? casters.Compose(pool, emitter.Vertices, emitter.Indices, out casterIndexStart, out casterIndexCount,
                out finIndexStart, out finIndexCount, out spreadIndexCount)
            : pool.TakeBuilt(emitter.Vertices, emitter.Indices);
        var solidFaceEnds = casters?.SolidFaceEnds ?? default;
        return new ChunkMeshData(vertices, indices, emitter.TVertices ?? new List<Vertex>(),
            emitter.TIndices ?? new List<uint>(), emitter.HasWater)
        {
            HasMirror = emitter.HasMirror,
            CasterIndexStart = casterIndexStart, CasterIndexCount = casterIndexCount,
            FinIndexStart = finIndexStart, FinIndexCount = finIndexCount, SpreadIndexCount = spreadIndexCount,
            SolidFaceEnds = solidFaceEnds,
            Occupancy = ChunkOccupancy.Of(CollectionsMarshal.AsSpan(vertices), CollectionsMarshal.AsSpan(indices),
                indices.Count - casterIndexCount, solidFaceEnds),
            HotFluidVents = emitter.Vents?.ToArray(), SpringVents = emitter.SpringVents?.ToArray(),
            SprayVents = emitter.SprayVents?.ToArray(), FoamFeet = emitter.FoamFeet?.ToArray(),
            FlamePoints = emitter.Flames?.ToArray(), ChestCells = emitter.Chests?.ToArray(),
            PartCells = wheelHubs.Count == 0 ? emitter.PartCells?.ToArray() : [.. emitter.PartCells ?? [], .. wheelHubs],
            LeftOutClusters = greedy && MeshScratch.Current.LeftOutClusters,
            SpikeFaces = SpikeFace.Sample(MeshScratch.Current.SpikeFaces, ParticleConfig.ShineFacesPerChunk),
        };
    }
}
