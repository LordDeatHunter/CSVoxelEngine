using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// The underground jungle: one big connected cavern land under most of every surface jungle, between the regular caves
/// and hell (Dynamic worlds only, tuning <see cref="UnderJungleConfig"/>). It is a floor and a roof over a plane, so
/// everything about it is a pure function of position and seed that any thread may ask: whether a cell lies in it
/// (<see cref="Contains"/>), whether a column is open floor to stand on (<see cref="IsOpenFloor"/>,
/// <see cref="IsOpenGround"/>), and its whole column (<see cref="ColumnAt"/>). <see cref="UnderJungleStamp"/> digs it.
/// </summary>
public static class UnderJungleLand
{
    /// <summary>Whether this world has the land.</summary>
    public static bool Active => UnderJungleConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>The rows the land lies in: no cell of it is outside them.</summary>
    public const int BottomY = UnderJungleField.LowestY;

    /// <inheritdoc cref="BottomY"/>
    public const int TopY = UnderJungleConfig.RoofLimitY;

    internal static void ResetCache()
    {
        UnderJungleField.Reseed();
        JungleHalls.ResetCache();
        JungleFall.ResetCache();
        LandChunk.ResetCache();
        UnderJungleMires.ResetCache();
        UnderJungleTrees.ResetCache();
    }

    /// <summary>The land's column at (<paramref name="x"/>, <paramref name="z"/>); <see cref="LandColumn.IsOpen"/> is
    /// false where it is rock.</summary>
    public static LandColumn ColumnAt(int x, int z) => Active
        ? LandChunk.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift)[x & Chunk.SizeMask, z & Chunk.SizeMask]
        : LandColumn.Far;

    /// <summary>Whether the cell is one the land opened: air, water or a plant or tree standing in it.</summary>
    public static bool Contains(int x, int y, int z) => y >= BottomY && y <= TopY && ColumnAt(x, z).Opens(y);

    /// <summary>Whether the column is dry, whole ground of the land, no pit of tar or mud, with at least <paramref name="headroom"/> open cells
    /// over it; its floor cell is <see cref="LandColumn.Floor"/>. Trees and plants are not asked.</summary>
    public static bool IsOpenFloor(int x, int z, int headroom = 3)
    {
        var column = ColumnAt(x, z);
        return column.IsOpen && !column.HasWater && !column.Burrowed && column.Roof - column.Floor + 1 >= headroom
               && !UnderJungleMires.Holds(x, z);
    }

    /// <summary>Whether a square reaching <paramref name="radius"/> blocks round the column is open floor
    /// (<see cref="IsOpenFloor"/>) nowhere more than <paramref name="slope"/> blocks off the column's own height: room for
    /// a large animal, a den or a small structure.</summary>
    public static bool IsOpenGround(int x, int z, int radius, int headroom, int slope = 2)
    {
        var floor = ColumnAt(x, z).Floor;
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
            if (!IsOpenFloor(x + dx, z + dz, headroom) || Math.Abs(ColumnAt(x + dx, z + dz).Floor - floor) > slope) return false;
        return true;
    }

    /// <summary>Whether the cell counts as the underground jungle's cave biome: the land itself and the rock and cave
    /// mouths within <see cref="UnderJungleConfig.BiomeReach"/> of it.</summary>
    internal static bool IsBiomeAt(int x, int y, int z) =>
        y >= BottomY - UnderJungleConfig.BiomeReach && y <= TopY + UnderJungleConfig.BiomeReach && IsBiome(ColumnAt(x, z), y);

    private static bool IsBiome(in LandColumn column, int y)
    {
        const int reach = UnderJungleConfig.BiomeReach;
        if (column.IsOpen) return y >= column.Floor - reach && y <= column.Roof + reach;
        return column.Edge > -reach && y >= column.Level - reach && y <= column.Level + 2 * reach;
    }

    /// <summary>Marks the land's cells of the chunk at (x0, y0, z0) in <paramref name="map"/>, exactly as
    /// <see cref="IsBiomeAt"/> answers; whether it marked any.</summary>
    internal static bool ExpandBiome(Caves.CaveBiomeMap map, int x0, int y0, int z0)
    {
        if (!Active || y0 > TopY + UnderJungleConfig.BiomeReach || y0 + Chunk.SizeMask < BottomY - UnderJungleConfig.BiomeReach) return false;
        var land = LandChunk.Get(x0 >> Chunk.SizeShift, z0 >> Chunk.SizeShift);
        if (!land.IsNear) return false;
        var marked = false;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var column = land[x, z];
            for (var y = 0; y < Chunk.Size; y++)
            {
                if (!IsBiome(column, y0 + y)) continue;
                map.Set(Chunk.Idx(x, y, z), Caves.CaveBiome.UnderJungle);
                marked = true;
            }
        }
        if (marked) map.Recount();
        return marked;
    }

    /// <summary>How strongly the land's haze glows for an eye at the cell (0..1, <see cref="LandColumn.Glow"/>), fading out
    /// over and under the opening, and how far it stands in a bright section (0..1).</summary>
    internal static (float Glow, float Bright) GlowAt(int x, int y, int z)
    {
        const float fade = UnderJungleConfig.GlowReach;
        if (y < BottomY - fade || y > TopY + fade) return default;
        var column = ColumnAt(x, z);
        if (column.Glow == 0) return default;
        // A rock column beside the land answers for the hall it stands by: a cave opening on it sees the glow
        var low = column.IsOpen ? column.Floor : column.Level;
        var high = column.IsOpen ? column.Roof : column.Level + (int)fade;
        var outside = MathF.Max(0f, MathF.Max(low - y, y - high));
        var near = MathUtils.Clamp01(1f - outside / fade);
        return (column.Glow / 255f * near, column.Bright / 255f * near);
    }

    /// <summary>The land's glow for an eye at the cell as one byte: <see cref="SkyConfig.UnderJungleHallGlow"/> of full in
    /// an ordinary hall, full in a bright section, 0 in the rock and the caves away from it. It moves in steps of
    /// <see cref="GlowStep"/>, so walking a hall does not send a client a new status at every block.</summary>
    internal static byte EyeGlow(int x, int y, int z)
    {
        var (glow, bright) = GlowAt(x, y, z);
        var amount = glow * MathUtils.Lerp(SkyConfig.UnderJungleHallGlow, 1f, bright);
        return (byte)Math.Min(255, (int)MathF.Round(amount * 255f / GlowStep) * GlowStep);
    }

    private const int GlowStep = 12;

    /// <summary>Whether the land may open a cell of the inclusive box: what structures that dig their own rooms ask before
    /// they settle there (<see cref="Caves.ChamberClearance"/>). Conservative (outlines, not the dug shape).</summary>
    internal static bool MayTouch(int minX, int minY, int minZ, int maxX, int maxY, int maxZ) =>
        Active && maxY >= BottomY - UnderJungleStamp.GroundDepth && minY <= TopY + UnderJungleStamp.RoofDepth
        && JungleHalls.Touches(minX, minZ, maxX, maxZ);

    /// <summary>An open floor column in the hall nearest (<paramref name="x"/>, <paramref name="z"/>), among the hall cells
    /// within <paramref name="rings"/> of its own, passing over any <paramref name="skip"/> refuses; its <c>Y</c> is the
    /// floor cell. False when there is none.</summary>
    public static bool TryFindNearest(int x, int z, int rings, out (int X, int Y, int Z) floor, Func<int, int, bool>? skip = null)
    {
        floor = default;
        if (!Active) return false;
        int cellX = JungleHalls.CellOf(x), cellZ = JungleHalls.CellOf(z);
        var best = double.MaxValue;
        for (var cx = cellX - rings; cx <= cellX + rings; cx++)
        for (var cz = cellZ - rings; cz <= cellZ + rings; cz++)
        {
            if (JungleHalls.At(cx, cz) is not { } hall || !TryStandIn(hall, out var stand) || skip?.Invoke(stand.X, stand.Z) == true) continue;
            double dx = stand.X - x, dz = stand.Z - z;
            if (dx * dx + dz * dz >= best) continue;
            best = dx * dx + dz * dz;
            floor = stand;
        }
        return best < double.MaxValue;
    }

    // Open floor near a hall's center
    private static bool TryStandIn(JungleHall hall, out (int X, int Y, int Z) stand)
    {
        for (var r = 0; r <= 24; r += 3)
        for (var i = 0; i < 8; i++)
        {
            var angle = i * MathF.Tau / 8f;
            var x = (int)(hall.X + MathF.Cos(angle) * r);
            var z = (int)(hall.Z + MathF.Sin(angle) * r);
            stand = (x, ColumnAt(x, z).Floor, z);
            if (IsOpenFloor(x, z, 8)) return true;
        }
        stand = default;
        return false;
    }
}
