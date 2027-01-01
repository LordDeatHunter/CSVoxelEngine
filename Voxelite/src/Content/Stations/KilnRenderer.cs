using System;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Entities;
using VoxelEngine.Simulation;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// What every kiln draws the same way, whatever its model: the crucible bowl's own geometry (the
/// <c>crucible</c> item model), the size of a fuel lump, the waiting charge resting over the bowl's
/// rim and the curves that grow the molten pool and shrink that charge. Where those props stand
/// inside a given kiln's opening is its <see cref="KilnLayout"/>.
///
/// GL-free and pure, like <see cref="QuernRenderer"/>: the manager, the render pass and the
/// tests all read the same constants instead of re-deriving the geometry.
/// </summary>
public static class KilnRenderer
{
    /// <summary>Half the crucible bowl's outer footprint (model x/z 4..12 of 16).</summary>
    public const float CrucibleOuterHalf = 4f / 16f;

    /// <summary>Top of the bowl's floor slab, where a molten pool starts (model y = 2).</summary>
    public const float CrucibleFloorY = 2f / 16f;

    /// <summary>The bowl's rim (model y = 8).</summary>
    public const float CrucibleTopY = 8f / 16f;

    /// <summary>Inside face of the bowl's west/north walls (model x/z = 5), in cell space.</summary>
    public const float CrucibleInnerMin = 5f / 16f;

    /// <summary>Inside face of the bowl's east/south walls (model x/z = 11), in cell space.</summary>
    public const float CrucibleInnerMax = 11f / 16f;

    /// <summary>
    /// Height above the crucible's base at which its molten surface is drawn, so a pool rises
    /// smoothly from just over the bowl floor to just under its rim as it fills. Clamps past
    /// full, and reads as empty for a capacity of 0 (an item that is not a crucible).
    /// </summary>
    public static float LiquidHeight(float ml, int capacityMl) =>
        LiquidHeightAt(capacityMl > 0 ? ml / capacityMl : 0f);

    /// <summary><see cref="LiquidHeight"/> for a crucible <paramref name="fill01"/> full (0..1, clamped).</summary>
    public static float LiquidHeightAt(float fill01) =>
        MathUtils.Lerp(CrucibleFloorY + 0.03f, CrucibleTopY - 0.03f, MathUtils.Clamp01(fill01));

    /// <summary>Edge length one stored unit of fuel is drawn at: a lump the size of a dropped
    /// item.</summary>
    public const float FuelSize = ItemDrop.Size;

    /// <summary>Edge length one unit in the bake chamber is drawn at: a little under a fuel lump, so it fits the gap
    /// between the bowl and the opening's side (<see cref="KilnLayout.BakeLocal"/>).</summary>
    public const float BakeSize = FuelSize * 0.9f;

    /// <summary>Most units of one bake stack drawn; a fuller chamber still reads as a full stack.</summary>
    public const int MaxBakeShown = 8;

    /// <summary>Center-to-center distance between stored units along the opening. Never less
    /// than a unit's own width, so two sprites lying flat never overlap coplanarly and
    /// z-fight.</summary>
    public const float FuelSpacing = FuelSize;

    /// <summary>How far over the hearth floor a lit hearth's ember bed is drawn: clear of the floor it glows
    /// on, and under the back of a sprite resting on that floor (<see cref="SpritePose.RestingClearance"/>).</summary>
    public const float EmberLift = SpritePose.RestingClearance * 0.5f;

    /// <summary>Edge length one tile of an ember bed is drawn near: half a block, so the coals stay small.</summary>
    public const float EmberTileSize = 0.5f;

    /// <summary>How many ember tiles lie across and into a bed of <paramref name="size"/>: at least one each
    /// way, and as many as keep a tile nearest <see cref="EmberTileSize"/>.</summary>
    public static (int Columns, int Rows) EmberGrid(Vector2 size) =>
        (Math.Max(1, (int)MathF.Round(size.X / EmberTileSize)), Math.Max(1, (int)MathF.Round(size.Y / EmberTileSize)));

    /// <summary>The matrix that lays a unit ember tile at (<paramref name="column"/>, <paramref name="row"/>) of the
    /// <see cref="EmberGrid"/> of a bed of <paramref name="size"/> (across the opening, then into it), turned to the
    /// structure's <paramref name="yaw"/> and centered on <paramref name="center"/>.</summary>
    public static Matrix4x4 EmberTile(Vector3 center, Vector2 size,
        float yaw, int column, int row)
    {
        var (columns, rows) = EmberGrid(size);
        var (width, depth) = (size.X / columns, size.Y / rows);
        return Matrix4x4.CreateScale(width, 1f, depth)
               * Matrix4x4.CreateTranslation((column + 0.5f) * width - size.X * 0.5f, 0f,
                   (row + 0.5f) * depth - size.Y * 0.5f)
               * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(center);
    }

    /// <summary>Clearance between the bowl's rim and the underside of the lump waiting to
    /// melt.</summary>
    public const float PendingGap = 0.02f;

    /// <summary>Edge length the lump of solid charge waiting to melt is drawn at, at full size:
    /// wider than the bowl's mouth (<see cref="CrucibleInnerMin"/>..<see cref="CrucibleInnerMax"/>)
    /// so it reads as resting across the rim rather than having fallen in, and narrower than the
    /// bowl itself.</summary>
    public const float PendingSize = 2f * CrucibleOuterHalf * 0.8f;

    /// <summary>How far up the next lump of the waiting stack sits, as a share of the lump below
    /// it; under 1 so they nest rather than hover.</summary>
    public const float PendingStackStep = 0.7f;

    /// <summary>Most waiting lumps drawn at once; a bigger charge still reads as a full stack.</summary>
    public const int MaxPendingLumps = 6;

    /// <summary>
    /// The waiting charge as a stack of lumps: <c>Count</c> pieces, all full size except the
    /// top one, which is drawn at <c>LastScale</c> (0..1, a fraction of <see cref="PendingSize"/>)
    /// and is the unit currently melting. The drawn volume <c>(Count - 1) + LastScale</c> equals
    /// the pending units, so it falls continuously and vanishes exactly when the charge does
    /// - the continuity <see cref="KilnManager.DisplayMoltenMl"/> gives the pool below it. A unit
    /// size of 0 (no melt recipe recorded) still reads as one whole lump while anything is
    /// pending.
    /// </summary>
    public static (int Count, float LastScale) PendingStack(float displayPendingMl, int unitMl)
    {
        if (displayPendingMl <= 0f) return (0, 0f);
        if (unitMl <= 0) return (1, 1f);

        var units = displayPendingMl / unitMl;
        var count = (int)MathF.Ceiling(units);
        return (count, MathUtils.Clamp01(units - (count - 1)));
    }

    /// <summary>The yaw that turns a prop's local +Z - an upright sprite's front face - out of
    /// the kiln's opening.</summary>
    public static float OpeningYaw(int facing)
    {
        var front = MultiblockShape.FrontNormal(facing);
        return MathF.Atan2(front.X, front.Z);
    }
}
