using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>A volcano's dungeon on the strip: the hall, its garrison and its locked chests; in the magma chamber the
/// elemental, once somebody summoned it.</summary>
internal sealed class VolcanoReader(Func<IReadOnlyList<CaveMob>> mobs, Func<VolcanoSite, int, bool> isRoused,
    DungeonCells cells) : IDungeonReader
{
    private static readonly string[] Halls = ["Gate hall", "Foundry", "Vault"];
    private const string Chamber = "Magma chamber";
    private const string Stairs = "Stairs";

    public DungeonReadout? Read(Vector3 eye, DungeonReadout? last)
    {
        var feet = eye - new Vector3(0f, Camera.EyeHeight, 0f);
        var (x, y, z) = feet.BlockCell();
        var site = VolcanoSites.At(x + 0.5f, z + 0.5f);
        if (!site.Exists) return null;
        if (VolcanoShaft.InArena(site, x, y, z))
            return new DungeonReadout(DungeonThemeKeys.Volcano, Chamber, Boss: BossIn(site, mobs(), last));
        if (!VolcanoShaft.InShaft(site, x, y, z)) return null;
        if (!VolcanoShaftSpawns.TryRousedHall(feet, out _, out var floor))
            return new DungeonReadout(DungeonThemeKeys.Volcano, Stairs);

        var chests = new List<(int X, int Y, int Z)>();
        foreach (var chest in VolcanoRooms.Chests(site))
            if (VolcanoShaftSpawns.InHall(site, floor, new Vector3(chest.X, chest.Y, chest.Z)))
                chests.Add((chest.X, chest.Y, chest.Z));
        return new DungeonReadout(DungeonThemeKeys.Volcano, Halls[floor],
            Guards(site, floor, mobs(), isRoused(site, floor)), cells.ChestRow(chests));
    }

    /// <summary>The garrison of a hall: all of it at its posts while it was not <paramref name="roused"/>, then those who
    /// live, wherever they went (<see cref="CaveMob.Post"/>).</summary>
    internal static DungeonRow Guards(VolcanoSite site, int floor, IReadOnlyList<CaveMob> mobs, bool roused)
    {
        var total = VolcanoShaftSpawns.Posts(site, floor).Count;
        var living = 0;
        foreach (var mob in mobs)
            if (mob is CinderKnight or Ashcaller && !mob.IsDying && !mob.IsDead
                && VolcanoShaftSpawns.InHall(site, floor, mob.Post ?? mob.Position)) living++;
        return DungeonRow.WithLeft(DungeonPiece.Guard, living == 0 && !roused ? total : living, total);
    }

    // An elemental never leaves its chamber alive, so one the player saw that is not there any more was slain
    private static DungeonBoss BossIn(VolcanoSite site, IReadOnlyList<CaveMob> mobs, DungeonReadout? last)
    {
        foreach (var mob in mobs)
        {
            if (mob is not MagmaElemental { IsDead: false, IsDying: false } boss) continue;
            var (x, y, z) = boss.Position.BlockCell();
            if (boss.Arena is { } arena ? !arena.TryGetSite(out var its) || its.Deep != site.Deep
                    : !VolcanoArena.InOpening(site, x, y, z)) continue;
            return boss.Dormant ? DungeonBoss.Sleeping : DungeonBoss.Awake;
        }
        return last is { Theme: DungeonThemeKeys.Volcano, Boss: DungeonBoss.Awake or DungeonBoss.Slain }
            ? DungeonBoss.Slain : DungeonBoss.None;
    }
}
