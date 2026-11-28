using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Interaction;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Trees;
using static VoxelEngine.Chunks.Chunk;
using static VoxelEngine.Chunks.Meshing.ChunkLighting;
using static VoxelEngine.Chunks.Meshing.ChunkFaceTables;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>The per-chunk mesh build behind <see cref="Chunk.GenerateMeshData(ChunkManager)"/>: neighborhood resolve, padded and light snapshots, the light flood (<see cref="ChunkLighting"/>) and the per-voxel emitter loop after <see cref="ChunkMesher.EmitGreedyFaces"/>. Runs on mesh pool threads and on the main thread; allocation-free apart from the result, with every scratch array rented or thread-static.</summary>
internal static class ChunkMeshBuilder
{
    /// <inheritdoc cref="Chunk.GenerateMeshData(ChunkManager, bool)"/>
    internal static ChunkMeshData? GenerateMeshData(Chunk chunk, ChunkManager chunkManager, bool greedy)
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
            FillPaddedSnapshot(padded, paddedState, neighborBlocks, neighborStates);
            FillLightSnapshot(lightBlocks, neighborBlocks);
            var visibility = ChunkVisibility.Compute(neighborBlocks[13]!);
            scratch.ClearNeighbors();
            Array.Clear(sunLight, 0, LightCount);
            Array.Clear(blockLight, 0, LightCount);
            var anyTinted = ComputeLight(chunk, lightBlocks, sunLight, blockLight, queue);
            // Keep the chunk's own cells of the flood for entity lighting: a fresh array owned
            // by this build alone, published by UpdateMesh with the mesh it belongs to. A chunk
            // lit by colored light appends a second half holding each cell's color slot.
            var packed = new byte[anyTinted ? BlockCount * 2 : BlockCount];
            for (var x = 0; x < Size; x++)
            for (var y = 0; y < Size; y++)
            for (var z = 0; z < Size; z++)
            {
                var li = LightIdx(x, y, z);
                var b = blockLight[li];
                packed[Idx(x, y, z)] = (byte)(sunLight[li] << 4 | (b & BlockLevelMask));
                if (anyTinted) packed[BlockCount + Idx(x, y, z)] = (byte)(b >> 4);
            }
            return GenerateMeshDataFromSnapshot(chunk, padded, paddedState, sunLight, blockLight, chunkManager.MeshBuffers, greedy, chunkManager.ChopDamage, chunkManager.SwingingCells)
                with { Light = packed, Visibility = visibility };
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
    private static bool TryResolveNeighbors(Chunk chunk, ChunkManager chunkManager, Chunk?[] neighbors,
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
    private static void FillPaddedSnapshot(ushort[] padded, byte[] paddedState, ChunkBlocks?[] blocks, byte[]?[] neighborStates)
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
    /// Turns the padded block snapshot into vertices. Plain full cubes (<see cref="BlockType.IsGreedy"/>)
    /// go through the binary greedy pass first (<see cref="ChunkMesher.EmitGreedyFaces"/>), which merges
    /// identical neighboring faces into one quad. The per-voxel loop then handles the rest: each
    /// block picks an emitter from its <see cref="BlockType.Renderer"/> — the procedural ones
    /// (tree wood, pebbles, branch piles) build their geometry from tiles, everything else
    /// replays its baked model's quads.
    /// </summary>
    private static ChunkMeshData GenerateMeshDataFromSnapshot(Chunk chunk, ushort[] padded, byte[] paddedState,
        byte[] sunLight, byte[] blockLight, MeshBufferPool pool, bool greedy, WoodDamage chopDamage, SwingingCells swinging)
    {
        // Rented, not allocated: ChunkManager returns them once the mesh is on the GPU
        var vertices = pool.RentVertices();
        var indices = pool.RentIndices();
        ushort indexOffset = 0;

        // Rent blended output only at its first emission. A dry chunk must not consume pooled
        // wet buffers: empty translucent lists are deliberately not retained by the chunk pool.
        List<Vertex>? tVertices = null;
        List<ushort>? tIndices = null;
        ushort tIndexOffset = 0;

        // Glass shares the translucent lists, so "has a translucent mesh" is not "has water";
        // the reflection and scene-copy passes need the narrower answer.
        var hasWater = false;

        // Exposed hot-fluid cells (lava open to the air), allocated only when one turns up
        List<ushort>? vents = null;
        List<ushort>? springVents = null;
        // Chunk-local flame points of the blocks that burn one (torches), likewise lazy
        List<Vector3>? flames = null;
        // The chest cells, which the chest pass draws instead of the chunk, likewise lazy
        List<ushort>? chests = null;

        // World origin of this chunk, for the procedural emitters' per-cell world position; a
        // submerged face whose column leaves the padded snapshot reads its water level from the
        // build's resolved columns instead (SubmergedSurfaceCode)
        var chunkBaseY = chunk.LowerBoundY;
        var worldX0 = (int)chunk.Position.X * Size;
        var worldZ0 = (int)chunk.Position.Z * Size;
        var worldY0 = (int)chunk.Position.Y * Size;
        var columns = MeshScratch.Current.Columns;

        // Biome tint of grass and leaves, both palettes from the stored corner climate of the
        // four lattice columns (no noise evaluation)
        var fields = BiomeTint.FieldsFromNeighborhood(columns);
        // Corner scratch of a biome-tinted face, or of a fringe block's face (LeafFringe), in the per-voxel loop below
        Span<byte> tShade = stackalloc byte[4];
        Span<float> tSun = stackalloc float[4];
        Span<float> tBlock = stackalloc float[4];
        Span<ushort> tTint = stackalloc ushort[4];

        if (greedy)
            ChunkMesher.EmitGreedyFaces(MeshScratch.Current, padded, paddedState, chunkBaseY,
                sunLight, blockLight, vertices, indices, ref indexOffset, pool,
                ref tVertices, ref tIndices, ref tIndexOffset, in fields);

        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
        for (var z = 0; z < Size; z++)
        {
            // The chunk's own cells from the padded snapshot: one consistent picture per build
            var pIdx = (x + 1) * PaddedSq + (y + 1) * Padded + (z + 1);
            var blockId = padded[pIdx];
            if (blockId == 0) continue;
            // Already emitted (merged) by the greedy pass above
            if (greedy && BlockType.IsGreedy(blockId)) continue;

            var type = BlockType.ById[blockId];
            if (type == null) continue;

            var basePos = new Vector3(x, y, z);

            // Tree wood thinner than a full cube is a node box plus a tube toward every
            // connected neighbor (see EmitTreeWood); a full-thickness or detached cell falls
            // through to the plain model path below, which then also culls its faces against
            // a same-block full-thickness neighbor, since tree wood never occludes
            var cullSameFullWood = false;
            if (type.Renderer == BlockRenderer.TreeWood)
            {
                if (TreeWoodShape.IsThin(paddedState[pIdx]))
                {
                    // A chopped thin cell shows its slit like a full-cube trunk does
                    if (chopDamage.TryGet(worldX0 + x, worldY0 + y, worldZ0 + z, out var thinChop)
                        && thinChop.Face != WoodDamage.NoFace && ThinWoodBite.HasRoom(vertices))
                    {
                        ThinWoodBite.Emit(vertices, indices, ref indexOffset, padded, paddedState, pIdx, sunLight,
                            blockLight, x, y, z, type, basePos, thinChop.Face,
                            WoodDamage.BiteDepthPx(thinChop.Damage, Mining.HardnessOf(blockId, paddedState[pIdx])));
                        continue;
                    }

                    TreeWoodEmitter.EmitTreeWood(vertices, indices, ref indexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                        x, y, z, type, basePos);
                    continue;
                }

                // A natural trunk cell that has been chopped is drawn with its hit face eaten away (the shell
                // bevel, if any, is not drawn for it); a placed, detached log never is
                if (WoodState.IsFullCube(paddedState[pIdx]) && !WoodState.IsDetached(paddedState[pIdx])
                    && chopDamage.TryGet(worldX0 + x, worldY0 + y, worldZ0 + z, out var chop)
                    && chop.Face != WoodDamage.NoFace)
                {
                    var biteDepth = WoodDamage.BiteDepthPx(chop.Damage, Mining.HardnessOf(blockId, paddedState[pIdx]));
                    TreeWoodEmitter.EmitEaten(vertices, indices, ref indexOffset, padded, paddedState, pIdx, sunLight,
                        blockLight, x, y, z, type, basePos, chop.Face, biteDepth);
                    continue;
                }

                // A pixel-rim trunk shell with an exposed corner is beveled from its four edge
                // neighbors (TreeWoodShape.RimCornerMask; the diagonals never change it, since a
                // cell only carves its own material); see EmitRimWood. Mask 0 is a plain cube.
                if (BlockType.HasPixelRim(blockId))
                {
                    var rimMask = TreeWoodEmitter.RimMaskInSnapshot(padded, paddedState, pIdx, blockId);
                    if (rimMask != 0)
                    {
                        TreeWoodEmitter.EmitRimWood(vertices, indices, ref indexOffset, padded, paddedState, pIdx, sunLight,
                            blockLight, x, y, z, type, basePos, rimMask);
                        continue;
                    }
                }

                cullSameFullWood = true;
            }

            // Pebbles render as 1-3 ankle-high boxes sharing the cell; see EmitPebbles
            if (type.Renderer == BlockRenderer.Pebbles)
            {
                StackEmitter.EmitPebbles(worldX0, worldZ0, vertices, indices, ref indexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                    x, y, z, type, basePos);
                continue;
            }

            // An ingot pile meshes nothing: its metals live in IngotPileManager and an entity pass draws them
            if (type.Renderer == BlockRenderer.IngotPile)
                continue;

            // Branch piles render as 1-4 crossed sticks sharing the cell; see EmitBranchPile
            if (type.Renderer == BlockRenderer.BranchPile)
            {
                StackEmitter.EmitBranchPile(worldX0, worldZ0, vertices, indices, ref indexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                    x, y, z, type, basePos);
                continue;
            }

            // Layered snow renders as one box whose height is its stack depth; see EmitSnowLayers
            if (type.Renderer == BlockRenderer.SnowLayers)
            {
                StackEmitter.EmitSnowLayers(worldX0, chunkBaseY, worldZ0, vertices, indices, ref indexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                    x, y, z, type, basePos);
                continue;
            }

            // A fluid's sloped surface is read out of paddedState and goes into the
            // translucent lists; see EmitFluid
            if (type.Renderer == BlockRenderer.Fluid)
            {
                FluidEmitter.EmitFluid(pool, ref tVertices, ref tIndices, ref tIndexOffset, padded, paddedState, pIdx,
                    sunLight, blockLight, x, y, z, type, basePos);
                hasWater = true;
                if (IsHotFluidVent(padded[pIdx], padded[pIdx + FaceNeighborDelta[4]]))
                    (vents ??= []).Add((ushort)Idx(x, y, z));
                // A water top inside a hot spring steams (its site is the same pure hash the
                // carve read, so the vents match the pond)
                else if (WorldFeatureConfig.HotSpringsEnabled
                         && padded[pIdx] == TerrainGenerator.SeaBlock
                         && padded[pIdx + FaceNeighborDelta[4]] == BlockType.Air
                         && HotSpringGenerator.IsSite(worldX0 + x, worldZ0 + z))
                    (springVents ??= []).Add((ushort)Idx(x, y, z));
                continue;
            }

            // A pane is a post plus an arm toward each neighboring pane or solid full cube, read
            // from the snapshot (see PaneEmitter); a glass pane draws blended like glass
            if (type.Renderer == BlockRenderer.Pane)
            {
                if (type.Translucent)
                {
                    tVertices ??= pool.RentTranslucentVertices();
                    tIndices ??= pool.RentTranslucentIndices();
                    PaneEmitter.EmitPane(tVertices, tIndices, ref tIndexOffset, padded, paddedState, pIdx,
                        sunLight, blockLight, x, y, z, type, basePos);
                }
                else
                    PaneEmitter.EmitPane(vertices, indices, ref indexOffset, padded, paddedState, pIdx,
                        sunLight, blockLight, x, y, z, type, basePos);
                continue;
            }

            // A beam is a body along its axis plus a stub toward each beam that points at it (BeamEmitter)
            if (type.Renderer == BlockRenderer.Beam)
            {
                BeamEmitter.EmitBeam(vertices, indices, ref indexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                    x, y, z, type, basePos);
                continue;
            }

            // A multiblock part is a solid, occluding cell that draws nothing: the anchor's
            // model already covers the whole volume it belongs to.
            if (type.Renderer == BlockRenderer.MultiblockPart) continue;

            // A chest's lid swings, so it is drawn from the shared chest model by the chest pass (ChestPasses):
            // the chunk draws none of its static model and only records where it stands
            if (type.Chest != null)
            {
                (chests ??= []).Add((ushort)Idx(x, y, z));
                continue;
            }

            // A door that is mid-swing is drawn turning by the door pass (DoorPasses) until its panel arrives, and a
            // bellows that is pressed down is drawn squashed by the smithing pass until it is a full block again
            if ((type.SideHinged || type.IsBellows) && swinging.Contains((int)chunk.Position.X * Chunk.Size + x,
                    (int)chunk.Position.Y * Chunk.Size + y, (int)chunk.Position.Z * Chunk.Size + z))
                continue;

            // ...and the anchor draws that whole model, pre-rotated to the facing its state
            // byte's low two bits carry (see MultiblockShape), as does a facing block such as a
            // wall torch, turned about its own cell (see HorizontalFacing); an openable block also
            // reads its open bit (DoorState), picking one of its eight models.
            // A placed log lying on its side draws its lying shape instead of the upright cube (BlockType.ModelForState,
            // which the mining pop reads too)
            var model = type.ModelForState(paddedState[pIdx]);
            if (model == null) continue;

            // A block with a flame (a torch) records the flame's exact chunk-local point, turned with
            // its facing like the model, for the world's flame particles
            if (type.FlamePointAt(paddedState[pIdx]) is { } flame)
                (flames ??= []).Add(basePos + flame);

            // Canopy leaves and plants ride the wind in the vertex shader; everything else stays
            // planted. A rooted plant's per-vertex weight rides the alpha byte (ModelVertexAlpha).
            var sway = type.Sway ? 1f : 0f;
            var lightBase = LightIdx(x, y, z);
            var quads = model.Quads;

            // Translucent blocks (glass) replay the same baked quads into the blended
            // lists drawn after the opaque world; culling, AO and lighting below are shared.
            ref var dstOffset = ref (type.Translucent ? ref tIndexOffset : ref indexOffset);

            for (var q = 0; q < quads.Length; q++)
            {
                var quad = quads[q];
                // The quern's plate and handle spin as a dynamic entity (see QuernManager):
                // the chunk keeps only the base quads below the model's air gap.
                if (type.Renderer == BlockRenderer.Quern && QuernRenderer.IsTopQuad(quad)) continue;
                var cullFace = quad.CullFace;
                int lightCell;
                // Bit 3 of the packed normal: this face looks into water, so the fragment
                // shader paints caustics on it. Interior sub-cell quads have no neighbor to
                // look into and stay false.
                var submerged = false;
                ushort waterSurface = 0;

                if (cullFace >= 0)
                {
                    var neighbor = padded[pIdx + FaceNeighborDelta[cullFace]];
                    // Only opaque neighbors hide a face. Leaves are cutout, so they never
                    // hide: a face culled behind one shows through its texture holes as an
                    // X-ray into the ground. Leaf-vs-leaf keeps both sides (Minecraft
                    // fancy-style) so the canopy still reads solid through the holes, while
                    // leaf-vs-rock draws the rock side only (the leaf side culls as before,
                    // so no coplanar double quad z-fights). CullSelf additionally hides a
                    // face against the same block, the way glass panes fuse.
                    if (BlockType.Occludes(neighbor) || (type.CullSelf && neighbor == blockId)) continue;
                    // Stacked full-thickness tree wood hides its shared faces itself - unless the
                    // neighbor is a beveled pixel-rim shell whose face toward this cell is
                    // carved, which would open a hole (a core, a detached log or a mask-0 shell
                    // beside a rounded corner keeps its face). Non-rim species never read a mask.
                    if (cullSameFullWood && neighbor == blockId
                        && WoodState.IsFullCube(paddedState[pIdx + FaceNeighborDelta[cullFace]])
                        && (!BlockType.HasPixelRim(blockId)
                            || TreeWoodEmitter.RimFaceFull(padded, paddedState, pIdx + FaceNeighborDelta[cullFace], blockId,
                                TreeWoodShape.Opposite(cullFace)))) continue;

                    // Light of the air cell in front of the face, from the wide light volume
                    // (so lamps across the chunk border still reach): the flat fallback for
                    // quads that do not smooth; a full face averages per corner below.
                    // A neighbor that would read as black light is exactly one that occludes,
                    // and that face is already gone, so no fallback is needed here.
                    lightCell = lightBase + LightFaceDelta[cullFace];
                    submerged = BlockType.HoldsFluid(neighbor);
                    // The water surface the caustics measure depth from: this face's own body
                    // of water, resolved exactly as the greedy pass keys it
                    if (submerged)
                        waterSurface = WaterSurfaceCodes.BakedWaterSurface(padded, paddedState, pIdx + FaceNeighborDelta[cullFace],
                            chunkBaseY, columns);
                }
                else
                {
                    // An interior quad of a sub-cell model has no neighbor to read: light it
                    // from its own cell, which passes light precisely because the model is not
                    // a full cube (the generalized form of the pebble trick).
                    lightCell = lightBase;
                }

                // Meshes are indexed with ushort (mirrors EmitFluid): stop emitting into a
                // list that is full instead of wrapping the offset
                var dstVertices = type.Translucent ? tVertices ??= pool.RentTranslucentVertices() : vertices;
                var dstIndices = type.Translucent ? tIndices ??= pool.RentTranslucentIndices() : indices;
                if (dstVertices.Count > ushort.MaxValue - 3) continue;

                var sun = sunLight[lightCell] / 15f;
                var cellBlock = blockLight[lightCell];
                var block = (cellBlock & BlockLevelMask) / 15f;
                var flatTint = (ushort)LightTint.Flat(cellBlock & BlockLevelMask, cellBlock >> 4);
                var face = quad.Face;
                var positions = quad.Positions;
                var uvs = quad.Uvs;
                var normal = quad.Normal;
                // A sub-cell model block (a cross-shaped plant) can be climate-tinted on every
                // quad; a greedy block here is the per-voxel replay and reads type.BiomeTint
                // instead (see below), so the two never apply at once.
                var modelTint = type.ModelBiomeTint;

                if (!quad.Shade)
                {
                    // Minecraft's per-element "shade": false — full brightness, no face
                    // brightness and no ambient occlusion
                    for (var j = 0; j < 4; j++)
                    {
                        var vertex = new Vertex(basePos + positions[j], 255, 255, 255,
                            ChunkMesher.ModelVertexAlpha(type, positions[j].Y), uvs[j], quad.Tile,
                            sun, block, normal, sway, submerged, waterSurface, flatTint);
                        dstVertices.Add(modelTint is { } palette ? ChunkMesher.ApplyModelTint(vertex, fields.Field(palette)) : vertex);
                    }
                }
                else if (quad.IsFullFace)
                {
                    // Only a quad that fills its cube face has meaningful corner neighbors,
                    // so per-corner AO applies exactly as it did for hand-written cubes. A face
                    // that culls against its own side (exactly the set the greedy pass takes,
                    // see ModelBakeSteps.BakesGreedy) also averages its light per corner.
                    var aoDeltas = AODeltas[face];
                    var smooth = cullFace == face;

                    // A biome-tinted block BakesGreedy, so this is one of its six plain cube
                    // faces (smooth, positions and UVs in CubeFaces order): the corners are
                    // computed exactly as below and handed to the emitter the greedy pass uses.
                    if (type.BiomeTint is { } bt)
                    {
                        for (var j = 0; j < 4; j++)
                        {
                            var side1Id = padded[pIdx + aoDeltas[j * 3 + 0]];
                            var side2Id = padded[pIdx + aoDeltas[j * 3 + 1]];
                            var cornerId = padded[pIdx + aoDeltas[j * 3 + 2]];
                            var ao = VertexAO(BlockType.OccludesAO(side1Id), BlockType.OccludesAO(side2Id),
                                BlockType.OccludesAO(cornerId));
                            tShade[j] = ShadeLut[(face << 2) | ao];
                            var code = SmoothCornerLight(face, j, sunLight, blockLight, lightBase, side1Id, side2Id, cornerId);
                            tSun[j] = (code & 63) / SmoothLightDivisor;
                            tBlock[j] = ((code >> 6) & 63) / SmoothLightDivisor;
                            tTint[j] = (ushort)(code >> 12);
                        }
                        ChunkMesher.EmitTintedCubeFace(dstVertices, dstIndices, ref dstOffset, face, basePos, Vector3.One,
                            tShade, tSun, tBlock, tTint, bt, fields.Field(bt.Palette), submerged, waterSurface, sway);
                        if (LeafFringe.Grows(type, padded[pIdx + FaceNeighborDelta[face]]))
                            LeafFringe.Emit(dstVertices, dstIndices, ref dstOffset, type, face, x, y, z,
                                tShade, tSun, tBlock, tTint, in fields);
                        continue;
                    }

                    for (var j = 0; j < 4; j++)
                    {
                        var side1Id = padded[pIdx + aoDeltas[j * 3 + 0]];
                        var side2Id = padded[pIdx + aoDeltas[j * 3 + 1]];
                        var cornerId = padded[pIdx + aoDeltas[j * 3 + 2]];

                        var ao = VertexAO(BlockType.OccludesAO(side1Id), BlockType.OccludesAO(side2Id),
                            BlockType.OccludesAO(cornerId));
                        var shade = ShadeLut[(face << 2) | ao];

                        var vSun = sun;
                        var vBlock = block;
                        var vTint = flatTint;
                        if (smooth)
                        {
                            var code = SmoothCornerLight(face, j, sunLight, blockLight, lightBase, side1Id, side2Id, cornerId);
                            vSun = (code & 63) / SmoothLightDivisor;
                            vBlock = ((code >> 6) & 63) / SmoothLightDivisor;
                            vTint = (ushort)(code >> 12);
                        }

                        var vertex = new Vertex(basePos + positions[j], shade, shade, shade,
                            ChunkMesher.ModelVertexAlpha(type, positions[j].Y), uvs[j], quad.Tile,
                            vSun, vBlock, normal, sway, submerged, waterSurface, vTint);
                        dstVertices.Add(modelTint is { } palette ? ChunkMesher.ApplyModelTint(vertex, fields.Field(palette)) : vertex);
                        (tShade[j], tSun[j], tBlock[j], tTint[j]) = (shade, vSun, vBlock, vTint);
                    }
                }
                else
                {
                    // A sub-cell quad floats inside the cell, where corner sampling would
                    // darken it by neighbors it does not touch: shade it flat and unoccluded
                    var shade = ShadeLut[(face << 2) | 3];
                    for (var j = 0; j < 4; j++)
                    {
                        var vertex = new Vertex(basePos + positions[j], shade, shade, shade,
                            ChunkMesher.ModelVertexAlpha(type, positions[j].Y), uvs[j], quad.Tile,
                            sun, block, normal, sway, submerged, waterSurface, flatTint);
                        dstVertices.Add(modelTint is { } palette ? ChunkMesher.ApplyModelTint(vertex, fields.Field(palette)) : vertex);
                    }
                }

                dstIndices.Add((ushort)(dstOffset + 0));
                dstIndices.Add((ushort)(dstOffset + 1));
                dstIndices.Add((ushort)(dstOffset + 2));
                dstIndices.Add((ushort)(dstOffset + 0));
                dstIndices.Add((ushort)(dstOffset + 2));
                dstIndices.Add((ushort)(dstOffset + 3));

                dstOffset += 4;

                // An untinted fringe block (a plain cube, so this was a full face with its corners kept
                // above): the fringe follows the face's quad, as the greedy pass orders them
                if (type.HasFringe && quad.IsFullFace && LeafFringe.Grows(type, padded[pIdx + FaceNeighborDelta[face]]))
                    LeafFringe.Emit(dstVertices, dstIndices, ref dstOffset, type, face, x, y, z,
                        tShade, tSun, tBlock, tTint, in fields);
            }
        }

        return new ChunkMeshData(vertices, indices, tVertices ?? new List<Vertex>(), tIndices ?? new List<ushort>(), hasWater)
        {
            HotFluidVents = vents?.ToArray(), SpringVents = springVents?.ToArray(), FlamePoints = flames?.ToArray(),
            ChestCells = chests?.ToArray(),
        };
    }
}
