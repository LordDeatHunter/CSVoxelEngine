using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Simulation.Garden;

/// <summary>Joins the gardens' rooms and halls to the managers whose mobs live in them, once their ground is loaded.</summary>
internal static class GardenLife
{
    /// <summary>Lets <paramref name="gardens"/> raise its garrisons and bosses be conquered by a boss's death and show its floors' scenes; a
    /// client's mirror raises nothing.</summary>
    internal static void Connect(GardenManager gardens, GardenMobManager mobs, GardenBossManager? bosses, ChunkManager chunks)
    {
        if (gardens.Garrisons is { } garrisons)
            garrisons.SpawnMob = (kind, feet) => IsFreeGround(chunks, feet) && mobs.TrySpawn(kind, feet, out var mob) ? mob : null;
        if (gardens.Scenes is { } scenes) scenes.ShotOf = (site, floor) => GardenSceneShot.Of(site, floor, chunks);
        if (gardens.Halls is not { } halls || bosses == null) return;
        halls.RaiseBoss = (boss, hall, wounds) => IsFreeGround(chunks, hall.Floor) && bosses.TryRaise(boss, hall, wounds);
        halls.WoundsIn = bosses.WoundsIn;
        halls.LetBossGo = bosses.LetGo;
        bosses.Defeated = (_, hall) => gardens.BossDefeated(hall);
    }

    /// <summary>Whether a body can stand with its feet at the point: loaded, nothing solid in the cell and something under
    /// it.</summary>
    internal static bool IsFreeGround(ChunkManager chunks, Vector3 feet)
    {
        var (x, y, z) = (feet + new Vector3(0f, 0.01f, 0f)).BlockCell();
        return chunks.TryGetCell(x, y, z, out var here, out _) && !BlockType.IsSolid(here)
               && chunks.TryGetCell(x, y - 1, z, out var under, out _) && BlockType.IsSolid(under);
    }
}
