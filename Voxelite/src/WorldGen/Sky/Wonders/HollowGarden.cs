using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// What hangs and hides in the room of a hollow island: vines of three kinds in curtains from the ceiling, strings of glowing
/// fruit and bellflowers between them, longer strands round the hole in the roof, and in some rooms a chest against the far
/// wall behind a screen of ferns and vines. The floor's own plants are <see cref="HollowFloor"/>'s. Pure.
/// </summary>
internal static class HollowGarden
{
    private const ulong VineSalt = 0x534B4756UL, LampSalt = 0x534B474CUL;

    private static readonly ushort SkyVine = ContentRegistry.RequireBlock("sky_vine").Id;
    private static readonly ushort JungleVine = ContentRegistry.RequireBlock("jungle_vine").Id;
    private static readonly ushort HangingMoss = ContentRegistry.RequireBlock("hanging_moss").Id;
    private static readonly ushort GlowVine = ContentRegistry.RequireBlock("glowfruit_vine").Id;
    private static readonly ushort Bellflower = ContentRegistry.RequireBlock("amber_bellflower").Id;
    private static readonly ushort TallFern = ContentRegistry.RequireBlock("tall_fern").Id;
    private static readonly ushort TallFernTop = ContentRegistry.RequireBlock("tall_fern_top").Id;

    /// <summary>The chest a hollow may hide: the sky people's heirlooms.</summary>
    internal static readonly ushort Chest = ContentRegistry.RequireBlock("sky_heirloom_chest").Id;

    internal static SkyGrowth Grow(SkyIslandPlan plan)
    {
        var body = plan.Body;
        if (body.Room is not { } room) return SkyGrowth.None;
        var cells = new List<TreeCell>();
        var frost = body.Biome == SkyBiome.FrostHighland;
        for (var x = room.MinX; x <= room.MaxX; x++)
        for (var z = room.MinZ; z <= room.MaxZ; z++)
            if (room.CeilingAt(x, z) != SkyRoom.None) HangFrom(cells, body, room, x, z, frost);

        var hash = SplitMix64.Mix(plan.Hash + 90);
        if (SplitMix64.Unit(hash, 0) < SkyWonderConfig.CacheChance) HideChest(cells, body, room);
        return new SkyGrowth(cells);
    }

    private static void HangFrom(List<TreeCell> cells, SkyIslandBody body, SkyRoom room, int x, int z, bool frost)
    {
        int ceiling = room.CeilingAt(x, z);
        // Dropped with a cut-off part of the island: nothing to hang from
        if (!Holds(body, x, z, ceiling)) return;
        int floor = room.FloorAt(x, z);
        var space = floor == SkyRoom.None ? ceiling : ceiling - floor - 1;
        var byWall = IsByWall(room, x, z);
        // Headroom in the open, a curtain nearly to the floor along the walls
        var longest = Math.Min(SkyWonderConfig.RoomVineMaxLength, space - (byWall ? 1 : SkyWonderConfig.RoomHeadroom));
        if (longest < 1) return;

        var hash = SkyBiomes.Hash(x, z, VineSalt);
        var lamp = SkyBiomes.Hash(x, z, LampSalt);
        if (lamp % SkyWonderConfig.RoomLampRate == 0)
        {
            var length = frost || (lamp >> 20) % 3 == 0 ? 1 : Math.Min(longest, 1 + (int)((lamp >> 24) % 4));
            Hang(cells, x, ceiling, z, length == 1 ? Bellflower : GlowVine, length);
            return;
        }

        var patch = 0.5f + 0.5f * SkyIslands.OutlineNoise.GetNoise(x * 5f - 420f, z * 5f + 77f);
        var share = MathUtils.Lerp(SkyWonderConfig.RoomVineMin, SkyWonderConfig.RoomVineMax, patch * patch);
        var byRim = IsByHole(room, x, z);
        if (byRim) share = 0.7f;
        if (SplitMix64.Unit(hash, 0) >= share) return;
        var roll = SplitMix64.Unit(hash, 1);
        var cellsLong = 1 + (int)((byRim ? 0.4f + 0.6f * roll : roll * roll) * longest);
        var kind = SplitMix64.Unit(hash, 2);
        Hang(cells, x, ceiling, z, kind < 0.45f ? SkyVine : kind < 0.75f ? HangingMoss : JungleVine, Math.Min(longest, cellsLong));
    }

    private static void Hang(List<TreeCell> cells, int x, int from, int z, ushort block, int length)
    {
        for (var i = 1; i <= length; i++) cells.Add(new TreeCell(x, from - i, z, block, 0));
    }

    private static bool Holds(SkyIslandBody body, int x, int z, int row)
    {
        foreach (ref readonly var span in body.At(x, z))
            if (span.Bottom == row) return true;
        return false;
    }

    // Beside a column the room does not hold
    private static bool IsByWall(SkyRoom room, int x, int z) =>
        IsWall(room, x + 1, z) || IsWall(room, x - 1, z) || IsWall(room, x, z + 1) || IsWall(room, x, z - 1);

    private static bool IsWall(SkyRoom room, int x, int z) => room.FloorAt(x, z) == SkyRoom.None && room.CeilingAt(x, z) == SkyRoom.None;

    // Beside a hole in the roof or the open end of the mouth
    private static bool IsByHole(SkyRoom room, int x, int z) =>
        IsOpenAbove(room, x + 1, z) || IsOpenAbove(room, x - 1, z) || IsOpenAbove(room, x, z + 1) || IsOpenAbove(room, x, z - 1);

    private static bool IsOpenAbove(SkyRoom room, int x, int z) => room.FloorAt(x, z) != SkyRoom.None && room.CeilingAt(x, z) == SkyRoom.None;

    // The chest stands on the dry floor column farthest from the mouth that has the wall behind it, looking into the room,
    // ferns before and beside it and vines from the ceiling down to its lid
    private static void HideChest(List<TreeCell> cells, SkyIslandBody body, SkyRoom room)
    {
        (int X, int Z, int Facing)? best = null;
        var farthest = 0f;
        for (var x = room.MinX; x <= room.MaxX; x++)
        for (var z = room.MinZ; z <= room.MaxZ; z++)
        {
            if (!IsDryFloor(body, room, x, z) || room.CeilingAt(x, z) - room.FloorAt(x, z) - 1 < 3) continue;
            float dx = x - room.Mouth.X, dz = z - room.Mouth.Z;
            var distance = dx * dx + dz * dz;
            if (distance <= farthest || FacingFromWall(body, x, room.FloorAt(x, z) + 1, z) is not { } facing) continue;
            (best, farthest) = ((x, z, facing), distance);
        }

        if (best is not { } spot) return;
        int floor = room.FloorAt(spot.X, spot.Z);
        cells.RemoveAll(cell => cell.X == spot.X && cell.Z == spot.Z);
        cells.Add(new TreeCell(spot.X, floor + 1, spot.Z, Chest, (byte)spot.Facing));
        for (var y = floor + 2; y < room.CeilingAt(spot.X, spot.Z); y++) cells.Add(new TreeCell(spot.X, y, spot.Z, JungleVine, 0));
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            int x = spot.X + dx, z = spot.Z + dz;
            if ((dx, dz) == (0, 0) || !IsDryFloor(body, room, x, z)) continue;
            int top = room.FloorAt(x, z);
            cells.RemoveAll(cell => cell.X == x && cell.Z == z && cell.Y <= top + 2);
            cells.Add(new TreeCell(x, top + 1, z, TallFern, 0));
            cells.Add(new TreeCell(x, top + 2, z, TallFernTop, 0));
        }
    }

    private static bool IsDryFloor(SkyIslandBody body, SkyRoom room, int x, int z)
    {
        int floor = room.FloorAt(x, z);
        if (floor == SkyRoom.None) return false;
        foreach (ref readonly var span in body.At(x, z))
            if (span.Top == floor) return span.Water == floor;
        return false;
    }

    /// <summary>The engine face a chest at (x, row, z) with a wall behind it looks out of (0 -Z, 1 +Z, 2 -X, 3 +X), or null away
    /// from the walls.</summary>
    internal static int? FacingFromWall(SkyIslandBody body, int x, int row, int z)
    {
        if (IsRock(body, x, z + 1, row) && !IsRock(body, x, z - 1, row)) return 0;
        if (IsRock(body, x, z - 1, row) && !IsRock(body, x, z + 1, row)) return 1;
        if (IsRock(body, x + 1, z, row) && !IsRock(body, x - 1, z, row)) return 2;
        if (IsRock(body, x - 1, z, row) && !IsRock(body, x + 1, z, row)) return 3;
        return null;
    }

    /// <summary>Whether the cell is the island's rock or soil.</summary>
    internal static bool IsRock(SkyIslandBody body, int x, int z, int y)
    {
        foreach (ref readonly var span in body.At(x, z))
            if (y >= span.Bottom && y <= span.Top) return true;
        return false;
    }
}
