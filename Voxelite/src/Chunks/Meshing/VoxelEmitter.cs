using System;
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
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using static VoxelEngine.Chunks.Chunk;
using static VoxelEngine.Chunks.Meshing.ChunkLighting;
using static VoxelEngine.Chunks.Meshing.ChunkFaceTables;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The one definition of how a cell looks: for one cell of a padded snapshot, picks the emitter its
/// <see cref="BlockType.Renderer"/> names (tree wood, pebbles, branch piles, snow layers, fluids, panes, beams) or
/// replays the baked model of its state, and appends the geometry to the output lists. The chunk build runs it over
/// every cell the binary greedy pass did not take (<see cref="ChunkMeshBuilder"/>); <see cref="CellMesher"/> runs it
/// over one cell, which is how the mining and placement pop copies exactly what the world draws. The inputs are
/// fixed for a pass and the outputs accumulate across calls; a ref struct, so a pass costs no allocation.
/// </summary>
internal ref struct VoxelEmitter
{
    /// <summary>The padded block and state snapshot and its light (<see cref="LightFlood"/>), each
    /// <see cref="Chunk.PaddedCount"/> cells in the same order.</summary>
    internal ushort[] PaddedIds;
    internal byte[] PaddedStates;
    internal byte[] SunLight;
    internal byte[] BlockLight;

    /// <summary>The build's 3x3 chunk-column terrain (water surfaces) and the biome tint fields it gives.</summary>
    internal ColumnTerrain[] Columns;
    internal BiomeTintFields Fields;

    /// <summary>World cell of the snapshot's chunk-local origin (the chunk's lowest corner).</summary>
    internal int WorldX0, WorldY0, WorldZ0;

    internal MeshBufferPool Pool;
    internal WoodDamage ChopDamage;
    internal SwingingCells Swinging;

    /// <summary>The corner scratch of a biome-tinted face or one something grows on (<see cref="MeshScratch"/>'s, per thread).</summary>
    internal byte[] CornerShade;
    internal float[] CornerSun, CornerBlock;
    internal ushort[] CornerTint;

    /// <summary>The opaque output, always present.</summary>
    internal List<Vertex> Vertices;
    internal List<uint> Indices;
    internal uint IndexOffset;

    /// <summary>The blended output (water, glass), rented from <see cref="Pool"/> at its first emission.</summary>
    internal List<Vertex>? TVertices;
    internal List<uint>? TIndices;
    internal uint TIndexOffset;

    /// <summary>Whether a fluid was emitted, and the cells and points the chunk records for its passes (hot fluid
    /// vents, hot-spring vents, flame points, chest cells, cells with moving parts), each allocated at its first entry.</summary>
    internal bool HasWater;
    /// <summary>Whether a fluid that mirrors the world (water, <see cref="BlockType.IsWater"/>) was emitted: oil and lava
    /// draw their own surfaces and never sample the planar reflection.</summary>
    internal bool HasMirror;
    internal List<ushort>? Vents, SpringVents, SprayVents, FoamFeet, Chests, PartCells;
    internal List<Vector3>? Flames;

    // The cells the hot water rule reads, over this snapshot and the chunk below's heaters
    private readonly HotWaterCells _hotCells;

    // The cells two below the snapshot's bottom row, which the turf under a tall plant can be in
    private readonly ushort[] _secondBelow;

    /// <summary>A pass over the snapshot with fresh outputs; the inputs not passed here are set by the caller.</summary>
    internal VoxelEmitter(ushort[] paddedIds, byte[] paddedStates, byte[] sunLight, byte[] blockLight,
        ColumnTerrain[] columns, int worldX0, int worldY0, int worldZ0, MeshBufferPool pool, WoodDamage chopDamage,
        SwingingCells swinging, List<Vertex> vertices, List<uint> indices)
    {
        PaddedIds = paddedIds;
        PaddedStates = paddedStates;
        SunLight = sunLight;
        BlockLight = blockLight;
        Columns = columns;
        Fields = BiomeTint.FieldsFromNeighborhood(columns);
        WorldX0 = worldX0;
        WorldY0 = worldY0;
        WorldZ0 = worldZ0;
        Pool = pool;
        ChopDamage = chopDamage;
        Swinging = swinging;
        var scratch = MeshScratch.Current;
        CornerShade = scratch.CornerShade;
        CornerSun = scratch.CornerSun;
        CornerBlock = scratch.CornerBlock;
        CornerTint = scratch.CornerTint;
        _hotCells = new HotWaterCells(paddedIds, scratch.HeatersBelow, scratch.AnyHeatersBelow);
        _secondBelow = scratch.SecondBelow;
        Vertices = vertices;
        Indices = indices;
    }

    /// <summary>The padded snapshot index of chunk-local cell (x, y, z).</summary>
    internal static int PaddedIndex(int x, int y, int z) => (x + 1) * PaddedSq + (y + 1) * Padded + (z + 1);

    // How deep the trunk block one step (-1 or 1) along the horizontal axis of side face `face` is cut in that same face, 0
    // when it is no such block or not cut there
    private int CutDepthBeside(int x, int y, int z, ushort id, int face, int step)
    {
        if (face < 2) x += step;
        else z += step;
        var index = PaddedIndex(x, y, z);
        var state = PaddedStates[index];
        if (PaddedIds[index] != id || !WoodState.IsFullCube(state) || WoodState.IsDetached(state)
            || !ChopDamage.TryGet(WorldX0 + x, WorldY0 + y, WorldZ0 + z, out var cut) || cut.Face != face)
            return 0;
        return WoodDamage.BiteDepthPx(cut.Damage, Mining.HardnessOf(id, state));
    }

    /// <summary>Emits chunk-local cell (x, y, z) at its chunk-local position. Air, unknown ids and cells drawn by
    /// another pass (a chest, a swinging door, an ingot pile, a multiblock part) emit nothing.</summary>
    internal void Emit(int x, int y, int z)
    {
        var padded = PaddedIds;
        var paddedState = PaddedStates;
        var sunLight = SunLight;
        var blockLight = BlockLight;
        var pool = Pool;
        var chopDamage = ChopDamage;
        var worldX0 = WorldX0;
        var worldY0 = WorldY0;
        var worldZ0 = WorldZ0;

        var pIdx = PaddedIndex(x, y, z);
        var blockId = padded[pIdx];
        if (blockId == BlockType.Air) return;

        var type = BlockType.ById[blockId];
        if (type == null) return;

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
                    && thinChop.Face != WoodDamage.NoFace)
                {
                    ThinWoodBite.Emit(Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx, sunLight,
                        blockLight, x, y, z, type, basePos, thinChop.Face,
                        WoodDamage.BiteDepthPx(thinChop.Damage, Mining.HardnessOf(blockId, paddedState[pIdx])));
                    return;
                }

                TreeWoodEmitter.EmitTreeWood(Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                    x, y, z, type, basePos, (worldX0 + x, worldY0 + y, worldZ0 + z));
                return;
            }

            // A natural trunk cell that has been chopped is drawn with its hit face eaten away (the shell
            // bevel, if any, is not drawn for it); a placed, detached log never is
            if (WoodState.IsFullCube(paddedState[pIdx]) && !WoodState.IsDetached(paddedState[pIdx])
                && chopDamage.TryGet(worldX0 + x, worldY0 + y, worldZ0 + z, out var chop)
                && chop.Face != WoodDamage.NoFace)
            {
                var biteDepth = WoodDamage.BiteDepthPx(chop.Damage, Mining.HardnessOf(blockId, paddedState[pIdx]));
                TreeWoodEmitter.EmitEaten(Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx, sunLight,
                    blockLight, x, y, z, type, basePos, chop.Face, biteDepth,
                    CutDepthBeside(x, y, z, blockId, chop.Face, -1), CutDepthBeside(x, y, z, blockId, chop.Face, 1));
                return;
            }

            // A pixel-rim trunk shell with an exposed corner is beveled from its four edge
            // neighbors (TreeWoodShape.RimCornerMask; the diagonals never change it, since a
            // cell only carves its own material); see EmitRimWood. Mask 0 is a plain cube.
            if (BlockType.HasPixelRim(blockId))
            {
                var rimMask = TreeWoodEmitter.RimMaskInSnapshot(padded, paddedState, pIdx, blockId);
                if (rimMask != 0)
                {
                    TreeWoodEmitter.EmitRimWood(Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx, sunLight,
                        blockLight, x, y, z, type, basePos, rimMask);
                    return;
                }
            }

            cullSameFullWood = true;
        }

        // Pebbles render as 1-3 ankle-high boxes sharing the cell; see EmitPebbles
        if (type.Renderer == BlockRenderer.Pebbles)
        {
            StackEmitter.EmitPebbles(worldX0, worldZ0, Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                x, y, z, type, basePos);
            return;
        }

        // An ingot pile and a building site mesh nothing: what is in them lives in IngotPileManager and
        // BuildingSiteManager and an entity pass draws it
        if (type.Renderer is BlockRenderer.IngotPile or BlockRenderer.BuildingSite)
            return;

        // Branch piles render as 1-4 crossed sticks sharing the cell; see EmitBranchPile
        if (type.Renderer == BlockRenderer.BranchPile)
        {
            StackEmitter.EmitBranchPile(worldX0, worldZ0, Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                x, y, z, type, basePos);
            return;
        }

        // Layered snow renders as one box whose height is its stack depth; see EmitSnowLayers
        if (type.Renderer == BlockRenderer.SnowLayers)
        {
            StackEmitter.EmitSnowLayers(worldX0, worldY0, worldZ0, Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                x, y, z, type, basePos);
            return;
        }

        // A fluid's sloped surface is read out of paddedState and goes into the
        // translucent lists; see EmitFluid
        if (type.Renderer == BlockRenderer.Fluid)
        {
            FluidEmitter.EmitFluid(pool, ref TVertices, ref TIndices, ref TIndexOffset, padded, paddedState, pIdx,
                sunLight, blockLight, x, y, z, type, basePos);
            HasWater = true;
            HasMirror |= BlockType.IsWater(padded[pIdx]);
            if (FluidEmitter.IsSprayVent(padded, paddedState, pIdx)) (SprayVents ??= []).Add((ushort)Idx(x, y, z));
            if (Meshing.FoamFeet.At(padded, paddedState, pIdx, Idx(x, y, z)) is var foot and not 0) (FoamFeet ??= []).Add(foot);
            if (IsHotFluidVent(padded[pIdx], padded[pIdx + FaceNeighborDelta[4]]))
                (Vents ??= []).Add((ushort)Idx(x, y, z));
            // A water top a heater (a hot spring's sulfur) keeps hot steams, wherever it stands
            else if (padded[pIdx + FaceNeighborDelta[4]] == BlockType.Air && HotWater.CanHeat(padded[pIdx])
                     && HotWater.IsHeated(_hotCells, x, y, z))
                (SpringVents ??= []).Add((ushort)Idx(x, y, z));
            return;
        }

        // A pane is a post plus an arm toward each neighboring pane or solid full cube, read
        // from the snapshot (see PaneEmitter); a glass pane draws blended like glass
        if (type.Renderer == BlockRenderer.Pane)
        {
            if (type.Translucent)
            {
                TVertices ??= pool.RentTranslucentVertices();
                TIndices ??= pool.RentTranslucentIndices();
                PaneEmitter.EmitPane(TVertices, TIndices, ref TIndexOffset, padded, paddedState, pIdx,
                    sunLight, blockLight, x, y, z, type, basePos);
            }
            else
                PaneEmitter.EmitPane(Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx,
                    sunLight, blockLight, x, y, z, type, basePos);
            return;
        }

        // A pipe is a core plus an arm toward each pipe of its kind and container it reaches (PipeEmitter)
        if (type.Renderer == BlockRenderer.Pipe)
        {
            PipeEmitter.EmitPipe(Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                x, y, z, type, basePos);
            return;
        }

        // A beam is a body along its axis plus a stub toward each beam that points at it (BeamEmitter)
        if (type.Renderer == BlockRenderer.Beam)
        {
            BeamEmitter.EmitBeam(Vertices, Indices, ref IndexOffset, padded, paddedState, pIdx, sunLight, blockLight,
                x, y, z, type, basePos);
            return;
        }

        EmitModel(x, y, z, type, cullSameFullWood);
    }

    // The baked model of cell (x, y, z)'s state. Apart from Emit, whose frame every cell of a sea would clear otherwise
    private void EmitModel(int x, int y, int z, BlockType type, bool cullSameFullWood)
    {
        var padded = PaddedIds;
        var paddedState = PaddedStates;
        var sunLight = SunLight;
        var blockLight = BlockLight;
        var columns = Columns;
        var pool = Pool;
        var worldX0 = WorldX0;
        var worldY0 = WorldY0;
        var worldZ0 = WorldZ0;
        var chunkBaseY = worldY0;
        ref readonly var fields = ref Fields;
        Span<byte> tShade = CornerShade;
        Span<float> tSun = CornerSun;
        Span<float> tBlock = CornerBlock;
        Span<ushort> tTint = CornerTint;

        var pIdx = PaddedIndex(x, y, z);
        var blockId = padded[pIdx];
        var basePos = new Vector3(x, y, z);

        // A multiblock part is a solid, occluding cell that draws nothing: the anchor's
        // model already covers the whole volume it belongs to. Only a long structure's cells each draw their own piece.
        if (type.Renderer == BlockRenderer.MultiblockPart)
        {
            if (BlockType.ById[type.MultiblockAnchorId] is not { MultiblockCellModels: not null } anchor) return;
            type = anchor;
        }

        // A chest's lid swings, so it is drawn from the shared chest model by the chest pass (ChestPasses):
        // the chunk draws none of its static model and only records where it stands
        if (type.Chest != null)
        {
            (Chests ??= []).Add((ushort)Idx(x, y, z));
            return;
        }

        // A door that is mid-swing is drawn turning by the door pass (DoorPasses) until its panel arrives, and a
        // bellows that is pressed down is drawn squashed by the smithing pass until it is a full block again; a garden
        // gate that moves is drawn by the garden pass until it is gone or stands still, as a fight's slab is by its own
        // and a turning channel tile by the channel pass and a struck bell by the bell pass
        if ((type.SideHinged || type.IsBellows || type.Withers || type.MovesInPlace || type.IsFightSeal)
            && Swinging.Contains(worldX0 + x, worldY0 + y, worldZ0 + z))
            return;

        // ...and the anchor draws that whole model, pre-rotated to the facing its state
        // byte's low two bits carry (see MultiblockShape), as does a facing block such as a
        // wall torch, turned about its own cell (see HorizontalFacing); an openable block also
        // reads its open bit (DoorState), picking one of its eight models.
        // A placed log lying on its side draws its lying shape instead of the upright cube (BlockType.ModelForState)
        var model = type.ModelForState(paddedState[pIdx]);
        if (model == null) return;

        // A model's moving parts (a shaft, a saw blade, a hammer's helve) are drawn posed by the part pass
        // (PowerPartPasses): the chunk draws the elements that stand still and records where the block stands
        if (model.Parts.Length > 0)
            (PartCells ??= []).Add((ushort)Idx(x, y, z));

        // A block with a flame (a torch) records the flame's exact chunk-local point, turned with
        // its facing like the model, for the world's flame particles
        if (type.FlamePointAt(paddedState[pIdx]) is { } flame)
            (Flames ??= []).Add(basePos + flame);

        // Canopy leaves and plants ride the wind in the vertex shader; everything else stays
        // planted. A rooted plant's per-vertex weight rides the alpha byte (ModelVertexAlpha).
        var sway = type.Sway ? 1f : 0f;
        // A plant standing in the ground also leans away from bodies, by its stem (StemCode). One that hangs does not, nor
        // does one in a column of its own kind (kelp): each of its cells would lean by itself and tear the column
        var stemHeight = type is { SwaysFromRoot: true, SupportAbove: false }
                         && padded[pIdx + FaceNeighborDelta[4]] != blockId && padded[pIdx + FaceNeighborDelta[5]] != blockId
            ? type.SwayTopY - type.SwayBaseY
            : 0f;
        var quads = model.Quads;
        // A sub-cell model block (a cross-shaped plant) can be climate-tinted on every quad, in the color of the turf
        // under it; a greedy block here is the per-voxel replay and reads type.BiomeTint instead (see below), so the
        // two never apply at once.
        var modelTint = type.ModelBiomeTint == null
            ? null
            : PlantTint.PaletteOf(type, padded[pIdx - Padded], y > 0 ? padded[pIdx - 2 * Padded] : _secondBelow[x * Size + z]);
        // A hanging lantern's chain climbs through whatever gap the block above leaves under its own cell's top
        if (type.HangsOrStands && (paddedState[pIdx] & 1) == 0
            && HangingReach.GapAbove(padded[pIdx + FaceNeighborDelta[4]], paddedState[pIdx + FaceNeighborDelta[4]]) is > 0f and var chainGap)
            quads = HangingReach.ExtendChain(quads, chainGap);

        // Translucent blocks (glass) replay the same baked quads into the blended
        // lists drawn after the opaque world; culling, AO and lighting below are shared.
        ref var dstOffset = ref (type.Translucent ? ref TIndexOffset : ref IndexOffset);

        for (var q = 0; q < quads.Length; q++)
        {
            var quad = quads[q];
            // The quern's plate and handle spin as a dynamic entity (see QuernManager):
            // the chunk keeps only the base quads below the model's air gap.
            if (type.Renderer == BlockRenderer.Quern && QuernRenderer.IsTopQuad(quad)) continue;
            if (quad.Part >= 0) continue;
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
                // The closed leaf styles close the crown (LeafStyle), exactly as the greedy pass does
                if (LeafStyle.Hides(type, neighbor)) continue;
                // Stacked full-thickness tree wood hides its shared faces itself - unless the
                // neighbor is a beveled pixel-rim shell whose face toward this cell is
                // carved, which would open a hole (a core, a detached log or a mask-0 shell
                // beside a rounded corner keeps its face). Non-rim species never read a mask.
                if (cullSameFullWood && neighbor == blockId
                    && WoodState.IsFullCube(paddedState[pIdx + FaceNeighborDelta[cullFace]])
                    && (!BlockType.HasPixelRim(blockId)
                        || TreeWoodEmitter.RimFaceFull(padded, paddedState, pIdx + FaceNeighborDelta[cullFace], blockId,
                            TreeWoodShape.Opposite(cullFace)))) continue;

                // Light of the air cell in front of the face
                // (so lamps across the chunk border still reach): the flat fallback for
                // quads that do not smooth; a full face averages per corner below.
                // A neighbor that would read as black light is exactly one that occludes,
                // and that face is already gone, so no fallback is needed here.
                lightCell = pIdx + FaceNeighborDelta[cullFace];
                submerged = stemHeight == 0f && BlockType.HoldsFluid(neighbor);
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
                lightCell = pIdx;
            }

            var dstVertices = type.Translucent ? TVertices ??= pool.RentTranslucentVertices() : Vertices;
            var dstIndices = type.Translucent ? TIndices ??= pool.RentTranslucentIndices() : Indices;

            var sun = sunLight[lightCell] / 15f;
            var cellBlock = blockLight[lightCell];
            var block = (cellBlock & BlockLevelMask) / 15f;
            var flatTint = (ushort)LightTint.Flat(cellBlock & BlockLevelMask, cellBlock >> 4);
            var face = quad.Face;
            var positions = quad.Positions;
            var uvs = quad.Uvs;
            var normal = quad.Normal;

            if (!quad.Shade)
            {
                // Minecraft's per-element "shade": false — full brightness, no face
                // brightness and no ambient occlusion. A tinted plant takes the light of the turf it stands on too:
                // lit by its own upright faces, it is much darker than the ground under a high sun
                var lit = modelTint == null ? normal : Vector3.UnitY;
                for (var j = 0; j < 4; j++)
                {
                    var vertex = new Vertex(basePos + positions[j], 255, 255, 255,
                        ChunkMesher.ModelVertexAlpha(type, positions[j].Y), uvs[j], quad.Tile,
                        sun, block, lit, sway, submerged, StemCode.Word(positions[j], stemHeight, waterSurface), flatTint);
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
                if (type.BiomeTint != null)
                {
                    for (var j = 0; j < 4; j++)
                    {
                        var side1Id = padded[pIdx + aoDeltas[j * 3 + 0]];
                        var side2Id = padded[pIdx + aoDeltas[j * 3 + 1]];
                        var cornerId = padded[pIdx + aoDeltas[j * 3 + 2]];
                        var ao = VertexAO(BlockType.OccludesAO(side1Id), BlockType.OccludesAO(side2Id),
                            BlockType.OccludesAO(cornerId));
                        tShade[j] = ShadeLut[(face << 2) | ao];
                        var code = SmoothCornerLight(face, j, sunLight, blockLight, pIdx, side1Id, side2Id, cornerId);
                        tSun[j] = (code & 63) / SmoothLightDivisor;
                        tBlock[j] = ((code >> 6) & 63) / SmoothLightDivisor;
                        tTint[j] = (ushort)(code >> 12);
                    }
                    new CubeFaceQuad(type, face, tShade, tSun, tBlock, tTint, submerged, waterSurface, in fields)
                        .Emit(dstVertices, dstIndices, ref dstOffset, basePos, Vector3.One);
                    if (LeafFringe.Grows(type, padded[pIdx + FaceNeighborDelta[face]]))
                        LeafFringe.Emit(dstVertices, dstIndices, ref dstOffset, type, face, x, y, z,
                            tShade, tSun, tBlock, tTint, in fields);
                    var beside = pIdx + FaceNeighborDelta[face];
                    if (GrassSkirt.Hangs(type, face, padded[beside], paddedState[beside]))
                        GrassSkirt.Emit(dstVertices, dstIndices, ref dstOffset, type, face, x, y, z,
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
                        var code = SmoothCornerLight(face, j, sunLight, blockLight, pIdx, side1Id, side2Id, cornerId);
                        vSun = (code & 63) / SmoothLightDivisor;
                        vBlock = ((code >> 6) & 63) / SmoothLightDivisor;
                        vTint = (ushort)(code >> 12);
                    }

                    var vertex = new Vertex(basePos + positions[j], shade, shade, shade,
                        ChunkMesher.ModelVertexAlpha(type, positions[j].Y), uvs[j], quad.Tile,
                        vSun, vBlock, normal, sway, submerged, StemCode.Word(positions[j], stemHeight, waterSurface), vTint);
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
                        sun, block, normal, sway, submerged, StemCode.Word(positions[j], stemHeight, waterSurface), flatTint);
                    dstVertices.Add(modelTint is { } palette ? ChunkMesher.ApplyModelTint(vertex, fields.Field(palette)) : vertex);
                }
            }

            if (quad.IsFullFace && TopSpread.Takes(type, face, padded, pIdx, (worldX0 + x, worldY0 + y, worldZ0 + z)))
            {
                // Turf lies on this top, which then goes in as quarters (its corners were kept above)
                dstVertices.RemoveRange(dstVertices.Count - 4, 4);
                TopSpread.EmitTop(dstVertices, dstIndices, ref dstOffset, dstVertices, dstIndices, ref dstOffset, type, padded, pIdx, x, y, z,
                    (worldX0 + x, worldY0 + y, worldZ0 + z), tShade, tSun, tBlock, tTint, in fields);
            }
            else
            {
                dstIndices.Add(dstOffset + 0);
                dstIndices.Add(dstOffset + 1);
                dstIndices.Add(dstOffset + 2);
                dstIndices.Add(dstOffset + 0);
                dstIndices.Add(dstOffset + 2);
                dstIndices.Add(dstOffset + 3);

                dstOffset += 4;
            }

            // An untinted fringe block (a plain cube, so this was a full face with its corners kept
            // above): the fringe follows the face's quad, as the greedy pass orders them
            if (type.HasFringe && quad.IsFullFace && LeafFringe.Grows(type, padded[pIdx + FaceNeighborDelta[face]]))
                LeafFringe.Emit(dstVertices, dstIndices, ref dstOffset, type, face, x, y, z,
                    tShade, tSun, tBlock, tTint, in fields);

            // An untinted turf's blades hang off its sides the same way
            var next = pIdx + FaceNeighborDelta[face];
            if (quad.IsFullFace && GrassSkirt.Hangs(type, face, padded[next], paddedState[next]))
                GrassSkirt.Emit(dstVertices, dstIndices, ref dstOffset, type, face, x, y, z,
                    tShade, tSun, tBlock, tTint, in fields);

            // A crystal or ore block is a plain cube too, so its corners were kept the same way
            if (type.HasCluster && quad.IsFullFace && FaceCluster.Grows(type, padded[pIdx + FaceNeighborDelta[face]]))
            {
                if (type.Cluster == ClusterShape.Spikes)
                    MeshScratch.Current.SpikeFaces.Add(SpikeFace.Pack(Idx(x, y, z), face));
                FaceCluster.Emit(dstVertices, dstIndices, ref dstOffset, type, face, new Vector3(x, y, z),
                    worldX0 + x, worldY0 + y, worldZ0 + z, tShade, tSun, tBlock, tTint, waterSurface);
            }
        }
    }
}
