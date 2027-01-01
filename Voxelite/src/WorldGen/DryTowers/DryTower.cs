using System;
using System.Numerics;
using System.Threading;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// One dry tower standing in the world: its walls (<see cref="DryTowerPlan"/>) under its crown
/// (<see cref="DryTowerCrown"/>) over <see cref="FootY"/>. A height per column, so nothing of it can hang loose; the heights
/// are worked out together on the first read, and a lone needle on a wall is cut down to its neighbors. Immutable.
/// </summary>
internal sealed class DryTower
{
    internal readonly float X, Z;
    internal readonly int FootY;
    internal readonly DryTowerCrown Crown;

    /// <summary>The inclusive world box of the columns the rock can cover.</summary>
    internal readonly (int MinX, int MinZ, int MaxX, int MaxZ) Box;

    private const short None = short.MinValue;
    // How far a column may stand over all but one of its neighbors
    private const int MaxNeedle = 4;

    private readonly DryTowerPlan _plan;
    private readonly Lazy<(short Top, bool Cracked)[]> _columns;

    internal DryTower(DryTowerPlan plan, DryTowerCrown crown, float x, float z, int footY)
    {
        (_plan, Crown, X, Z, FootY) = (plan, crown, x, z, footY);
        Box = ((int)MathF.Floor(x - plan.Support(-Vector2.UnitX)), (int)MathF.Floor(z - plan.Support(-Vector2.UnitY)),
            (int)MathF.Ceiling(x + plan.Support(Vector2.UnitX)), (int)MathF.Ceiling(z + plan.Support(Vector2.UnitY)));
        _columns = new Lazy<(short Top, bool Cracked)[]>(Carve, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The highest cell the tower can have.</summary>
    internal int Top => FootY + (int)MathF.Ceiling(Crown.Height);

    /// <summary>The distance of (x, z) from the tower's foot, 0 on it.</summary>
    internal float Distance(float x, float z) => _plan.Distance(new Vector2(x - X, z - Z));

    /// <summary>The highest cell of column (x, z), or <see cref="int.MinValue"/> off the tower, and whether it stands in a
    /// crack of the wall.</summary>
    internal int TopAt(int x, int z, out bool cracked)
    {
        cracked = false;
        if (x < Box.MinX || x > Box.MaxX || z < Box.MinZ || z > Box.MaxZ) return int.MinValue;
        var (top, crack) = _columns.Value[(x - Box.MinX) * (Box.MaxZ - Box.MinZ + 1) + z - Box.MinZ];
        cracked = crack;
        return top == None ? int.MinValue : top;
    }

    private (short Top, bool Cracked)[] Carve()
    {
        var depth = Box.MaxZ - Box.MinZ + 1;
        var rough = new (short Top, bool Cracked)[(Box.MaxX - Box.MinX + 1) * depth];
        for (var i = 0; i < rough.Length; i++)
        {
            var p = new Vector2(Box.MinX + i / depth + 0.5f - X, Box.MinZ + i % depth + 0.5f - Z);
            var rise = _plan.WallRise(p, Crown.Height, out var cracked);
            rough[i] = rise <= 0f ? (None, false)
                : ((short)(FootY + (int)MathF.Floor(MathF.Max(1f, MathF.Min(rise, Crown.At(p))))), cracked);
        }

        var carved = new (short Top, bool Cracked)[rough.Length];
        for (var i = 0; i < rough.Length; i++)
        {
            carved[i] = rough[i];
            if (rough[i].Top == None) continue;
            // The second highest neighbor: a column with only one as high beside it is a needle or a fin's end
            int highest = FootY, second = FootY;
            Look(i >= depth, i - depth);
            Look(i + depth < rough.Length, i + depth);
            Look(i % depth > 0, i - 1);
            Look(i % depth < depth - 1, i + 1);
            carved[i].Top = (short)Math.Min(rough[i].Top, second + MaxNeedle);

            void Look(bool there, int at)
            {
                if (!there || rough[at].Top <= second) return;
                if (rough[at].Top > highest) (highest, second) = (rough[at].Top, highest);
                else second = rough[at].Top;
            }
        }
        return carved;
    }
}
