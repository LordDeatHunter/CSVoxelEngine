using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Particles;

/// <summary>
/// The mining pop's geometry: each hitbox drawn as a box sampling its crop of the block's
/// face tiles at full-texel density. Scaling a full-cube mesh into a thin hitbox stretches
/// its texture (what snow slabs showed); emitting the box with the same corner order, UVs
/// and shade lookup as the chunk mesher (<see cref="ChunkFaceTables.BoxFaceCorners"/>,
/// <see cref="ChunkFaceTables.CropUv"/>) makes the pop pixel-identical to the terrain it jumps out of.
/// Tile-based like the other procedural emitters (LOD, pebbles, tree wood), so every
/// partial block is covered with no per-renderer branches: a new one only needs sensible
/// <c>FaceTiles</c> (the baker falls back to the largest quad facing each side). A biome-tinted block's
/// pop wears its <see cref="BiomeTintFaces"/> tiles instead (a base quad, then the tinted quad
/// flagged by Vertex bit 4) and takes its tint from the <c>uBiomeTint</c> uniform
/// <c>SelectionPasses.RenderBlockPop</c> sets (the field at the mined cell), so it keeps matching
/// the terrain it jumps out of; the vertex rgb stays the shade alone. GL-free; the caller streams
/// the lists into its own dynamic buffers.
/// </summary>
public static class PopBoxEmitter
{
    /// <summary>
    /// The most quads one box can emit: six faces, each at most a base and a tinted quad.
    /// SelectionPasses sizes the pop's streaming VBO and its static index pattern by it.
    /// </summary>
    public const int MaxQuadsPerBox = 12;

    /// <summary>
    /// Whether the mining or placement pop may draw <paramref name="type"/> at all: the one gate every pop goes through.
    /// The pop can only copy geometry it knows how to build - a model (its hitboxes cropping the face tiles, or the model
    /// itself), tree wood, snow layers and a pane, whose boxes are the shapes the chunk mesh draws. Every other renderer
    /// draws its block its own way (the quern's plate and handle spinning as an entity, pebble and branch piles, ingot
    /// piles, fluids, multiblocks drawn from one cell), so a pop of its hitboxes would flash a box wearing the wrong
    /// tiles: those blocks never pop, they only show the cracks. A placement also skips a stacked block (its count grows
    /// in place, so the whole stack would flash). A new renderer pops only once it is added here deliberately.
    /// </summary>
    public static bool CanPop(BlockType? type, bool placing) =>
        type is { Renderer: BlockRenderer.Model or BlockRenderer.TreeWood or BlockRenderer.SnowLayers or BlockRenderer.Pane or BlockRenderer.Beam }
        && !(placing && type.StackMax > 0);

    /// <summary>
    /// The model the mining and placement pop draws for a cell of <paramref name="type"/> with state byte
    /// <paramref name="state"/>, or null to pop its hitboxes. Every model block pops as exactly the model the chunk
    /// mesh draws for that state (<see cref="BlockType.ModelForState"/>: turned to its facing, opened, lying), so a
    /// block made of several tiles or parts (a fleshing beam's legs, a tanning vat's tub) never pops as a box wearing
    /// one tile. Only a block with per-face biome tint tiles (<see cref="BlockType.BiomeTint"/>, a base and an overlay
    /// quad the model does not carry) pops as boxes; tree wood pops as boxes too, except a stump and a log lying on its
    /// side, which pop as their models.
    /// </summary>
    public static BakedModel? PopModel(BlockType? type, byte state)
    {
        if (type == null) return null;
        // A stump's two stacked boxes would pop as one slab wearing its first quad's tile
        if (type is { IsStump: true, BakedModel: { } stump }) return stump;
        if (type.LyingModels != null && WoodState.LyingAxis(state) >= 0) return type.ModelForState(state);
        if (type is not { Renderer: BlockRenderer.Model, BiomeTint: null }) return null;
        return type.ModelForState(state) is { Quads.Length: > 0 } model ? model : null;
    }

    /// <summary>
    /// Appends a facing block's baked model (already turned to its facing, see
    /// <c>BlockType.RotatedModels</c>) offset by <paramref name="blockPosition"/> and grown about
    /// the model's own center by <paramref name="grow"/>, with the model's own tiles and UVs, so a
    /// hollow log pops with the hole and the grain the chunk mesh shows rather than as a plain cube.
    /// A quad the model marks <c>shade: false</c> (a crossed plant) stays at full brightness, as the
    /// chunk mesh draws it. <paramref name="tinted"/> flags every quad biome-tinted (a
    /// <c>modelTint</c> plant's gray tile), so the plain path's <c>uBiomeTint</c> colors it.
    /// </summary>
    public static void EmitModel(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        BakedModel model, float grow, Vector3 blockPosition, bool tinted = false)
    {
        // Grown about the model's own middle, so a low block (a stump) swells up as well as out instead of its
        // top sinking under the still-drawn chunk mesh while only its sides pop
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var quad in model.Quads)
            for (var j = 0; j < 4; j++)
            {
                min = Vector3.Min(min, quad.Positions[j]);
                max = Vector3.Max(max, quad.Positions[j]);
            }

        // Every axis grows by the same absolute amount, as the box pop and the outline do, so a tiny block jumps as
        // visibly as a full cube; a flat axis (a crossed plant's quad) stays flat
        var center = (min + max) * 0.5f;
        var extent = max - min;
        var scale = new Vector3(GrownScale(extent.X, grow), GrownScale(extent.Y, grow), GrownScale(extent.Z, grow));
        foreach (var quad in model.Quads)
        {
            var shade = quad.Shade ? ChunkFaceTables.ShadeLut[(quad.Face << 2) | 3] : (byte)255;
            for (var j = 0; j < 4; j++)
            {
                var p = center + (quad.Positions[j] - center) * scale;
                vertices.Add(new Vertex(blockPosition + p, shade, shade, shade, 255, quad.Uvs[j], quad.Tile, 1f, 0f, quad.Normal,
                    biomeTint: tinted));
            }

            indices.Add((ushort)(indexOffset + 0));
            indices.Add((ushort)(indexOffset + 1));
            indices.Add((ushort)(indexOffset + 2));
            indices.Add((ushort)(indexOffset + 0));
            indices.Add((ushort)(indexOffset + 2));
            indices.Add((ushort)(indexOffset + 3));
            indexOffset += 4;
        }
    }

    // The factor that grows an extent of the model by grow; 1 for a flat extent
    private static float GrownScale(float extent, float grow) => extent > 1e-4f ? (extent + grow) / extent : 1f;

    /// <summary>
    /// The axis a tree-wood hitbox's grain runs along: a limb's tube reaches exactly one cell
    /// boundary (its open end), so that axis; the node box, a whole trunk and a beveled shell
    /// (reaching none or several) grow along Y like the mesher's caps.
    /// </summary>
    public static int TubeAxis(BlockHitbox box)
    {
        var axis = 1;
        var touched = 0;
        for (var i = 0; i < 3; i++)
        {
            var lo = i == 0 ? box.Min.X : i == 1 ? box.Min.Y : box.Min.Z;
            var hi = i == 0 ? box.Max.X : i == 1 ? box.Max.Y : box.Max.Z;
            if (lo <= 0f) { touched++; axis = i; }
            if (hi >= 1f) { touched++; axis = i; }
        }

        return touched == 1 ? axis : 1;
    }

    // The tile a tree-wood box wears on a face when its grain runs along capAxis (0 = X, 1 = Y, 2 = Z): the end-grain
    // tiles (top on the positive face, bottom on the negative) on the two faces across that axis, the bark side tile on
    // the rest, as TreeWoodEmitter draws a limb's tube
    private static ushort AxisTile(ushort[] faceTiles, int face, int capAxis)
    {
        if (ChunkMesher.FaceAxis[face] != capAxis) return faceTiles[0];
        return face is 1 or 3 or 4 ? faceTiles[4] : faceTiles[5];
    }

    /// <summary>
    /// Appends the six faces of <paramref name="grown"/> (cell-space grown corners) offset by
    /// <paramref name="blockPosition"/>, each face sampling <paramref name="crop"/>'s footprint
    /// of <paramref name="faceTiles"/>[face], or of the <paramref name="biomeTint"/> tiles when
    /// the block has them. Shaded fully unoccluded like the other standalone copies (drops,
    /// icons).
    /// </summary>
    public static void EmitBox(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        BlockHitbox grown, BlockHitbox crop, Vector3 blockPosition, ushort[] faceTiles,
        BiomeTintFaces? biomeTint = null, int capAxis = -1)
    {
        for (var face = 0; face < 6; face++)
        {
            if (biomeTint is { } bt)
            {
                // Base first, tinted second: the coplanar overlay wins under Lequal by draw order
                if (bt.Base[face] != BiomeTintFaces.NoTile)
                    EmitFace(vertices, indices, ref indexOffset, grown, crop, blockPosition, face, bt.Base[face], false);
                if (bt.Tinted[face] != BiomeTintFaces.NoTile)
                    EmitFace(vertices, indices, ref indexOffset, grown, crop, blockPosition, face, bt.Tinted[face], true);
                continue;
            }

            EmitFace(vertices, indices, ref indexOffset, grown, crop, blockPosition, face,
                capAxis < 0 ? faceTiles[face] : AxisTile(faceTiles, face, capAxis), false);
        }
    }

    /// <summary>
    /// The whole mining or placement pop of one cell holding <paramref name="type"/> with state <paramref name="state"/>,
    /// grown by <paramref name="grow"/>: the one place that decides what the pop looks like, which
    /// <c>SelectionPasses.RenderBlockPop</c> streams and the tests compare against the chunk mesh. A block with a
    /// model for its state pops as that model (<see cref="PopModel"/>); every other block pops as
    /// <paramref name="boxes"/> (its drawn shape at the cell, <c>BlockShape.BoxesAt</c>), each dressed in the tiles its
    /// own emitter gives that box: tree wood by its grain axis, a beam by <see cref="BeamShape.Tiles"/>, the rest by
    /// <see cref="BlockType.FaceTiles"/> (or its biome tint tiles). A renderer whose emitter dresses its boxes some
    /// other way than its <c>FaceTiles</c> needs its rule here, or the pop shows the wrong tile on its sides
    /// (<c>EveryPoppableBlockPopsWearingTheTilesItsChunkMeshShows</c> catches it).
    /// </summary>
    public static void EmitPop(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        BlockType type, byte state, BlockHitbox[] boxes, float grow, Vector3 blockPosition)
    {
        if (PopModel(type, state) is { } model)
        {
            EmitModel(vertices, indices, ref indexOffset, model, grow, blockPosition, tinted: type.ModelBiomeTint != null);
            return;
        }

        var grownBy = new Vector3(grow);
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            var half = (box.Size + grownBy) * 0.5f;
            var grown = new BlockHitbox(box.Center - half, box.Center + half);
            switch (type.Renderer)
            {
                case BlockRenderer.Beam:
                    EmitBeamBox(vertices, indices, ref indexOffset, type, state, grown, box, blockPosition, body: i == 0);
                    break;
                case BlockRenderer.TreeWood:
                    EmitBox(vertices, indices, ref indexOffset, grown, box, blockPosition, type.FaceTiles, type.BiomeTint, TubeAxis(box));
                    break;
                default:
                    EmitBox(vertices, indices, ref indexOffset, grown, box, blockPosition, type.FaceTiles, type.BiomeTint);
                    break;
            }
        }
    }

    // A beam box dressed as BeamEmitter dresses it: the body (BeamShape.Boxes' first box) wears the end tile across
    // its axis and the bark around it; a stub wears the bark and has no ends (one is buried in the body, the other
    // meets the neighbor beam)
    private static void EmitBeamBox(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        BlockType type, byte state, BlockHitbox grown, BlockHitbox crop, Vector3 blockPosition, bool body)
    {
        var (end, bark) = BeamShape.Tiles(type);
        var axis = body ? BeamShape.AxisOf(state) : StubAxis(crop);
        for (var face = 0; face < 6; face++)
        {
            var across = BeamShape.AxisOfDirection(face) == axis;
            if (across && !body) continue;
            EmitFace(vertices, indices, ref indexOffset, grown, crop, blockPosition, face, across ? end : bark, false);
        }
    }

    // The axis a beam stub runs along: the one its box spans less than the beam's section across
    private static int StubAxis(BlockHitbox stub)
    {
        var size = stub.Size;
        const float section = BeamShape.Far - BeamShape.Near;
        return size.X < section - 1e-4f ? 0 : size.Y < section - 1e-4f ? 1 : 2;
    }

    // One face of a box: grown corners, UVs cropped to the rest box's footprint, shaded fully unoccluded
    private static void EmitFace(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        BlockHitbox grown, BlockHitbox crop, Vector3 blockPosition, int face, ushort tile, bool tinted)
    {
        ChunkFaceTables.BoxFaceCorners(grown.Min, grown.Max, face, out var a, out var b, out var c, out var d);
        ChunkFaceTables.BoxFaceCorners(crop.Min, crop.Max, face, out var ta, out var tb, out var tc, out var td);
        var shade = ChunkFaceTables.ShadeLut[(face << 2) | 3];
        var normal = Chunk.CubeFaces[face].normal;
        vertices.Add(new Vertex(blockPosition + a, shade, shade, shade, 255, ChunkFaceTables.CropUv(face, ta), tile, 1f, 0f, normal, biomeTint: tinted));
        vertices.Add(new Vertex(blockPosition + b, shade, shade, shade, 255, ChunkFaceTables.CropUv(face, tb), tile, 1f, 0f, normal, biomeTint: tinted));
        vertices.Add(new Vertex(blockPosition + c, shade, shade, shade, 255, ChunkFaceTables.CropUv(face, tc), tile, 1f, 0f, normal, biomeTint: tinted));
        vertices.Add(new Vertex(blockPosition + d, shade, shade, shade, 255, ChunkFaceTables.CropUv(face, td), tile, 1f, 0f, normal, biomeTint: tinted));
        indices.Add((ushort)(indexOffset + 0));
        indices.Add((ushort)(indexOffset + 1));
        indices.Add((ushort)(indexOffset + 2));
        indices.Add((ushort)(indexOffset + 0));
        indices.Add((ushort)(indexOffset + 2));
        indices.Add((ushort)(indexOffset + 3));
        indexOffset += 4;
    }
}
