using System;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// The tuyere rule a bellows-blown structure shares (the bloomery, the alloy furnace's carburizer): its tuyeres are
/// cells in the volume's authored (north-facing) local space just outside one of its side faces, and a bellows works
/// it from a cell that is one of them turned the way the structure faces.
/// </summary>
public static class TuyereCells
{
    /// <summary>Refuses an empty set and any cell that is not just outside a side face of a <paramref name="size"/>-cell
    /// volume, throwing an <see cref="ArgumentException"/> naming <paramref name="owner"/>.</summary>
    public static void Validate((int X, int Y, int Z)[] tuyeres, int size, string owner)
    {
        if (tuyeres.Length == 0)
            throw new ArgumentException($"no tuyeres; a {owner} needs at least one cell where a bellows works it.");
        foreach (var t in tuyeres)
            if (!TouchesSide(t, size))
                throw new ArgumentException(
                    $"tuyere [{t.X}, {t.Y}, {t.Z}], which is not a cell against a side face of the {size}-cell volume.");
    }

    /// <summary>
    /// Whether a bellows at <paramref name="offset"/> from the anchor works a structure with these tuyeres turned to
    /// <paramref name="facing"/>: the offset is one of them turned the way the structure is
    /// (<see cref="MultiblockShape.RotatePoint"/>, through the cell's center so it lands on a whole cell again).
    /// </summary>
    public static bool Contains((int X, int Y, int Z)[] tuyeres, (int X, int Y, int Z) offset, int facing, int size)
    {
        foreach (var t in tuyeres)
        {
            var turned = MultiblockShape.RotatePoint(new Vector3(t.X + 0.5f, t.Y + 0.5f, t.Z + 0.5f), facing, size);
            if (MathUtils.FloorToInt(turned.X) == offset.X && MathUtils.FloorToInt(turned.Y) == offset.Y
                && MathUtils.FloorToInt(turned.Z) == offset.Z)
                return true;
        }
        return false;
    }

    // A cell just outside one side face of the volume: one step past it on exactly one horizontal axis, within it on
    // the other two
    private static bool TouchesSide((int X, int Y, int Z) t, int size)
    {
        bool Inside(int v) => v >= 0 && v < size;
        bool Beside(int v) => v == -1 || v == size;
        return Inside(t.Y) && ((Beside(t.X) && Inside(t.Z)) || (Inside(t.X) && Beside(t.Z)));
    }
}
