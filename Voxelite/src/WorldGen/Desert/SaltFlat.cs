using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Desert;

/// <summary>
/// One salt flat (<see cref="SaltFlats"/>): a dead-level pan inside a lobed, ragged outline round (<see cref="X"/>,
/// <see cref="Z"/>), and a bank ring round it in which the ground slopes to the pan from above or below. A pure value of its
/// hash, radius and level.
/// </summary>
public sealed class SaltFlat
{
    private const int RimSalt = 0x5A1A;

    private readonly LobedOutline _outline;
    private readonly float _radius;

    internal SaltFlat(int x, int z, ulong hash, float radius)
    {
        X = x;
        Z = z;
        _radius = radius;
        _outline = new LobedOutline(hash, 4, SaltFlatConfig.Lobing);
        Reach = ReachOf(radius);
    }

    /// <summary>The center column.</summary>
    public int X { get; }

    /// <inheritdoc cref="X"/>
    public int Z { get; }

    /// <summary>The world Y of the pan's top cell.</summary>
    public int Level { get; private set; }

    /// <summary>The farthest any column of the footprint lies from the center on either axis.</summary>
    public int Reach { get; }

    /// <summary>The <see cref="Reach"/> of a pan of <paramref name="radius"/>.</summary>
    internal static int ReachOf(float radius) =>
        (int)MathF.Ceiling(radius * (1f + SaltFlatConfig.Lobing) + SaltFlatConfig.RimJitter + SaltFlatConfig.BankWidth);

    /// <summary>Whether the column (x, z) lies in the footprint: the pan or its bank.</summary>
    public bool InFootprint(int x, int z) => Past(x, z) < SaltFlatConfig.BankWidth;

    /// <summary>Whether the column (x, z) is salt.</summary>
    public bool IsPan(int x, int z) => Past(x, z) < 0f;

    /// <summary>The column's height: the level on the pan, on the bank the ground held within the bank's slope of the level,
    /// elsewhere <paramref name="ground"/> unchanged.</summary>
    public float ShapeColumn(int x, int z, float ground)
    {
        var past = Past(x, z);
        if (past < 0f) return Level;
        if (past >= SaltFlatConfig.BankWidth) return ground;
        var rise = SaltFlatConfig.BankSlope * past;
        return Math.Clamp(ground, Level - rise, Level + rise);
    }

    /// <summary>
    /// Sets the level to the mean ground of the pan and says whether the whole footprint lies near enough to it for the bank
    /// to meet the ground round it without a step. <paramref name="ground"/> is the land's height at a column.
    /// </summary>
    internal bool TryFit(Func<int, int, float> ground)
    {
        double sum = 0;
        var count = 0;
        var (low, high) = (float.MaxValue, float.MinValue);
        for (var x = X - Reach; x <= X + Reach; x++)
        for (var z = Z - Reach; z <= Z + Reach; z++)
        {
            var past = Past(x, z);
            if (past >= SaltFlatConfig.BankWidth) continue;
            var height = ground(x, z);
            low = MathF.Min(low, height);
            high = MathF.Max(high, height);
            if (past >= 0f) continue;
            sum += height;
            count++;
        }
        if (count == 0) return false;
        Level = (int)Math.Round(sum / count);
        // Never the top row of a chunk, so the crusts over the pan are stamped with the cells they lie on in sight
        if (((Level + 1) & Chunk.SizeMask) == 0) Level--;
        const float reach = SaltFlatConfig.BankWidth * SaltFlatConfig.BankSlope;
        return high - Level <= reach && Level - low <= reach;
    }

    // How far, in blocks, the column lies past the outline, its rim jitter included (negative inside)
    private float Past(int x, int z)
    {
        float dx = x - X, dz = z - Z;
        return MathF.Sqrt(dx * dx + dz * dz) - _radius * _outline.Factor(dx, dz)
               - 2f * SaltFlatConfig.RimJitter * LobedOutline.Jitter(x, z, RimSalt);
    }
}
