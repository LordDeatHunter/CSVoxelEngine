using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// Authoring contract of the coke oven's model (<c>assets/models/block/coke_oven.json</c>, written by
/// <c>tools/generate-coke-oven-model.py</c>): where its firebox, its creosote trough and its vent are, in cells of the
/// volume's local frame with the firebox's mouth on north. <see cref="ToWorld"/> turns a point onto the oven's facing.
/// GL-free: the manager, the draw and DevStudio read the same values.
/// </summary>
public static class CokeOvenLayout
{
    /// <summary>The volume the model fills: two by two, four high.</summary>
    public static readonly VolumeSize Volume = new(2, 4, 2);

    /// <summary>The firebox floor.</summary>
    public const float FloorY = 4f / 16f;

    private const int FuelPerLayer = 4;

    /// <summary>Where the flame burns: in the middle of the firebox, under its arch.</summary>
    public static readonly Vector3 FireLocal = new(1f, 6f / 16f, 9f / 16f);

    /// <summary>The mouth of the vent on top.</summary>
    public static readonly Vector3 VentLocal = new(23f / 16f, 4f, 23f / 16f);

    /// <summary>Half a block outside the firebox: the light its inside is seen by.</summary>
    public static readonly Vector3 MouthLocal = new(1f, 0.5f, -0.5f);

    /// <summary>Center of the ember bed on the firebox floor.</summary>
    public static readonly Vector3 EmberLocal = new(1f, FloorY + KilnRenderer.EmberLift, 9.5f / 16f);

    /// <summary>Extent of the ember bed across the firebox (x) and into it (y).</summary>
    public static readonly Vector2 EmberSize = new(12f / 16f, 15f / 16f);

    /// <summary>Extent of the creosote's surface in the trough on the west side, along x and z of the local frame.</summary>
    public static readonly Vector2 TroughSize = new(3f / 16f, 14f / 16f);

    private const float TroughFloorY = 4f / 16f;
    private const float TroughFullY = 12f / 16f;

    /// <summary>Center of the creosote's surface with the trough <paramref name="fill01"/> full.</summary>
    public static Vector3 LiquidLocal(float fill01) =>
        new(2.5f / 16f, TroughFloorY + (TroughFullY - TroughFloorY) * MathUtils.Clamp01(fill01), 1f);

    /// <summary>Bottom-center of stored fuel unit <paramref name="index"/>: layers of four on the firebox floor, each
    /// resting <paramref name="thickness"/> above the last.</summary>
    public static Vector3 FuelLocal(int index, float thickness) =>
        new((index % 2 == 0 ? 13f : 19f) / 16f, FloorY + index / FuelPerLayer * thickness, (index % FuelPerLayer < 2 ? 6f : 12f) / 16f);

    /// <summary>Turns a local point into a world position for an oven anchored at <paramref name="anchor"/> (its low
    /// corner) and facing <paramref name="facing"/>.</summary>
    public static Vector3 ToWorld(Vector3 anchor, int facing, Vector3 local) =>
        anchor + MultiblockShape.RotatePoint(local, facing, Volume);
}
