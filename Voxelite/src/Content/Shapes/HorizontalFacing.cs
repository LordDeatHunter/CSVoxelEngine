using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// Quarter turns about the vertical axis through the middle of a <c>size</c>-wide footprint,
/// <c>(size / 2, y, size / 2)</c>, which map the footprint onto itself: the one definition of how
/// anything authored facing north (its front on -Z) turns to another horizontal facing. A facing
/// is the engine face index of the front's outward normal (north -Z = 0, south +Z = 1,
/// west -X = 2, east +X = 3). A multiblock turns its whole volume with it (its size, see
/// <see cref="MultiblockShape"/>) and a single-cell facing block (a wall torch, size 1) its cell.
/// GL-free and pure, so the content bake, the mesher's pre-rotated models and the tests share it.
/// </summary>
public static class HorizontalFacing
{
    /// <summary>
    /// Rotates a point in the footprint's local space (0..<paramref name="size"/> on X and Z)
    /// from the authored north facing to <paramref name="facing"/>.
    /// </summary>
    public static Vector3 RotatePoint(Vector3 local, int facing, float size) => RotatePoint(local, facing, size, size);

    /// <summary>
    /// The same in a footprint <paramref name="width"/> wide (X) and <paramref name="depth"/> deep (Z) as authored. A
    /// quarter turn swaps the two, and the turned footprint starts at zero again, so whatever stands in it stays in it.
    /// </summary>
    public static Vector3 RotatePoint(Vector3 local, int facing, float width, float depth) => facing switch
    {
        1 => new Vector3(width - local.X, local.Y, depth - local.Z),
        2 => new Vector3(local.Z, local.Y, width - local.X),
        3 => new Vector3(depth - local.Z, local.Y, local.X),
        _ => local,
    };

    /// <summary>
    /// Rotates a direction the same way <see cref="RotatePoint"/> rotates a point: the same
    /// quarter turns without the translation that keeps the footprint in place.
    /// </summary>
    public static Vector3 RotateDirection(Vector3 direction, int facing) => facing switch
    {
        1 => new Vector3(-direction.X, direction.Y, -direction.Z),
        2 => new Vector3(direction.Z, direction.Y, -direction.X),
        3 => new Vector3(-direction.Z, direction.Y, direction.X),
        _ => direction,
    };

    /// <summary>The outward normal of the front of a block standing with <paramref name="facing"/>: the authored north
    /// front (-Z) turned to it.</summary>
    public static Vector3 FrontOf(int facing) => RotateDirection(-Vector3.UnitZ, facing);

    /// <summary>Engine face index <paramref name="face"/> turns into: the four sides turn with
    /// the facing, top and bottom stay where they are.</summary>
    public static int RotateFace(int face, int facing) =>
        face >= 4 ? face : ModelBaker.DominantFace(RotateDirection(Chunk.CubeFaces[face].normal, facing));

    /// <summary>
    /// Pre-rotates a whole baked model to <paramref name="facing"/>, so the mesher only indexes an
    /// array instead of transforming quads per cell. Positions and normals turn, the face index is
    /// recomputed from the turned normal and the cullface turns with the sides; UVs, tile and shade
    /// ride along unchanged.
    ///
    /// Every output quad has <c>IsFullFace</c> cleared: the per-corner AO path indexes its
    /// neighbor deltas by <see cref="Chunk.CubeFaces"/> corner order, which a rotated quad's
    /// corners no longer follow, so a turned quad must always shade flat (the bake rejects a
    /// full-face quad on every model it turns, so facing 0 shades the same).
    /// </summary>
    public static BakedModel RotateModel(BakedModel model, int facing, float size) =>
        RotateModel(model, facing, size, size, Vector3.Zero);

    /// <summary>The same for a model with a footprint <paramref name="width"/> by <paramref name="depth"/>, moved by
    /// <paramref name="shift"/> once turned.</summary>
    public static BakedModel RotateModel(BakedModel model, int facing, float width, float depth, Vector3 shift)
    {
        var quads = new BakedQuad[model.Quads.Length];
        for (var i = 0; i < quads.Length; i++)
        {
            var quad = model.Quads[i];
            var positions = new Vector3[quad.Positions.Length];
            for (var j = 0; j < positions.Length; j++)
                positions[j] = RotatePoint(quad.Positions[j], facing, width, depth) + shift;

            var normal = RotateDirection(quad.Normal, facing);
            quads[i] = quad with
            {
                Positions = positions,
                Normal = normal,
                Face = ModelBaker.DominantFace(normal),
                CullFace = quad.CullFace < 0 ? quad.CullFace : RotateFace(quad.CullFace, facing),
                IsFullFace = false,
            };
        }

        return model with { Quads = quads };
    }

    /// <summary>A single-cell model turned to each of the four facings, indexed by facing (<c>[0]</c> is the
    /// authored model itself).</summary>
    public static BakedModel[] RotateModels(BakedModel model) =>
        [model, RotateModel(model, 1, 1f), RotateModel(model, 2, 1f), RotateModel(model, 3, 1f)];

    /// <summary>
    /// A single-cell model authored facing north, mirrored left to right (x to 1 - x): the shape of a side-hinged
    /// block hung on its other edge (<see cref="Interaction.DoorState.HingeRightBit"/>). The corners are listed in
    /// reverse so the quad still winds outward, each keeping its uv, so the texture mirrors with the shape; like
    /// <see cref="RotateModel"/>, every output quad shades flat.
    /// </summary>
    public static BakedModel MirrorModel(BakedModel model)
    {
        var quads = new BakedQuad[model.Quads.Length];
        for (var i = 0; i < quads.Length; i++)
        {
            var quad = model.Quads[i];
            var normal = quad.Normal with { X = -quad.Normal.X };
            quads[i] = quad with
            {
                Positions = [.. Enumerable.Reverse(quad.Positions).Select(p => p with { X = 1f - p.X })],
                Uvs = [.. Enumerable.Reverse(quad.Uvs)],
                Normal = normal,
                Face = ModelBaker.DominantFace(normal),
                CullFace = MirrorFace(quad.CullFace),
                IsFullFace = false,
            };
        }

        return model with { Quads = quads };
    }

    // West and east (engine faces 2 and 3) trade places under the mirror; every other side stays
    private static int MirrorFace(int face) => face is 2 or 3 ? face ^ 1 : face;

    /// <summary>Cell-local boxes mirrored left to right like <see cref="MirrorModel"/>.</summary>
    public static BlockHitbox[] MirrorBoxes(BlockHitbox[] boxes) =>
    [
        .. boxes.Select(box => new BlockHitbox(
            box.Min with { X = 1f - box.Max.X }, box.Max with { X = 1f - box.Min.X })),
    ];

    /// <summary>A cell-local box (size 1) turned to <paramref name="facing"/>: both corners turn,
    /// and the result is re-sorted into a min and a max corner.</summary>
    public static BlockHitbox RotateBox(BlockHitbox box, int facing)
    {
        var a = RotatePoint(box.Min, facing, 1f);
        var b = RotatePoint(box.Max, facing, 1f);
        return new BlockHitbox(Vector3.Min(a, b), Vector3.Max(a, b));
    }

    /// <summary>Every box of <paramref name="boxes"/> turned to each of the four facings, indexed
    /// by facing (<c>[0]</c> is the authored set itself).</summary>
    public static BlockHitbox[][] RotateBoxes(BlockHitbox[] boxes)
    {
        var rotated = new BlockHitbox[4][];
        rotated[0] = boxes;
        for (var facing = 1; facing < 4; facing++)
        {
            rotated[facing] = new BlockHitbox[boxes.Length];
            for (var i = 0; i < boxes.Length; i++)
                rotated[facing][i] = RotateBox(boxes[i], facing);
        }
        return rotated;
    }

    /// <summary>A quarter turn about the X axis through the cell's middle that stands a shape authored along Z upright:
    /// (x, y, z) -> (x, z, 1 - y), a proper rotation, so a quad keeps its winding and UVs ride along.</summary>
    internal static Vector3 UprightPoint(Vector3 p) => new(p.X, p.Z, 1f - p.Y);

    private static Vector3 UprightDirection(Vector3 v) => new(v.X, v.Z, -v.Y);

    /// <summary>
    /// <paramref name="facings"/> (the four turned shapes of a block authored along Z) followed by four copies of that
    /// shape stood upright, so a state byte with bit 2 set (<see cref="BlockType.ShapeIndex"/> over eight shapes) picks
    /// the upright one. Like <see cref="RotateModel"/>, every output quad shades flat.
    /// </summary>
    public static BakedModel[] WithUpright(BakedModel[] facings)
    {
        var upright = TurnModel(facings[0], UprightPoint, UprightDirection);
        return [.. facings, upright, upright, upright, upright];
    }

    /// <summary>A model turned by a proper rotation about its cell's middle, given as what it does to a point and to a
    /// direction. Like <see cref="RotateModel(BakedModel, int, float)"/>, every output quad shades flat.</summary>
    internal static BakedModel TurnModel(BakedModel model, Func<Vector3, Vector3> point, Func<Vector3, Vector3> direction)
    {
        var quads = new BakedQuad[model.Quads.Length];
        for (var i = 0; i < quads.Length; i++)
        {
            var quad = model.Quads[i];
            var normal = direction(quad.Normal);
            quads[i] = quad with
            {
                Positions = [.. quad.Positions.Select(point)],
                Normal = normal,
                Face = ModelBaker.DominantFace(normal),
                CullFace = quad.CullFace < 0
                    ? quad.CullFace
                    : ModelBaker.DominantFace(direction(Chunk.CubeFaces[quad.CullFace].normal)),
                IsFullFace = false,
            };
        }

        return model with { Quads = quads };
    }

    /// <summary>The boxes of <see cref="RotateBoxes"/> followed by four copies of the first set stood upright, matching
    /// <see cref="WithUpright(BakedModel[])"/>.</summary>
    public static BlockHitbox[][] WithUpright(BlockHitbox[][] facings)
    {
        var upright = facings[0].Select(box =>
        {
            var a = UprightPoint(box.Min);
            var c = UprightPoint(box.Max);
            return new BlockHitbox(Vector3.Min(a, c), Vector3.Max(a, c));
        }).ToArray();
        return [.. facings, upright, upright, upright, upright];
    }

    /// <summary>
    /// Facing whose front normal a normal points along, from its dominant horizontal axis; -1
    /// when the normal is vertical (there is no vertical facing).
    /// </summary>
    public static int FacingOf(Vector3 normal)
    {
        var ax = MathF.Abs(normal.X);
        var az = MathF.Abs(normal.Z);
        if (ax <= 0f && az <= 0f) return -1;
        if (MathF.Abs(normal.Y) > ax && MathF.Abs(normal.Y) > az) return -1;
        if (az >= ax) return normal.Z < 0f ? 0 : 1;
        return normal.X < 0f ? 2 : 3;
    }
}
