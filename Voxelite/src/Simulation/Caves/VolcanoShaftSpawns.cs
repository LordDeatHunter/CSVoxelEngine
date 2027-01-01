using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// Who stands in a volcano's dungeon (<see cref="VolcanoShaft"/>): only its own kinds, the <see cref="CinderKnight"/>
/// and the <see cref="Ashcaller"/>, and only as the garrisons of its three halls (<see cref="VolcanoRooms"/>): each
/// guard at its own post, a caster where the hall names one, at the hall's tier. Nothing spawns at random anywhere in
/// the complex: every other cave search refuses a floor in it (<see cref="MobSpawner.TryFindCaveSpawn"/>), so the
/// stairs, the waystone court, the antechamber and the arena stay empty. When a garrison is raised is
/// <see cref="VolcanoGarrisons"/>'s rule; a boss's own calls spawn directly and are not this rule's. A pure function of
/// the world's volcano sites.
/// </summary>
public static class VolcanoShaftSpawns
{
    /// <summary>Whether a standing cell lies anywhere in a volcano's dungeon: its shaft, halls, stairwells, antechamber
    /// or arena. Always false outside the Dynamic profile, which has no volcanoes.</summary>
    public static bool InComplex(int x, int y, int z)
    {
        var site = VolcanoSites.At(x + 0.5f, z + 0.5f);
        return site.Exists && (VolcanoShaft.InShaft(site, x, y, z) || VolcanoShaft.InArena(site, x, y, z));
    }

    /// <summary>Whether the feet under <paramref name="eye"/> stand anywhere in a volcano's dungeon.</summary>
    public static bool TargetInDungeon(Vector3 eye) =>
        InComplex(MathUtils.FloorToInt(eye.X), MathUtils.FloorToInt(eye.Y - Camera.EyeHeight), MathUtils.FloorToInt(eye.Z));

    /// <summary>The kind that stands at a post: an ashcaller at a caster's, else a cinder knight.</summary>
    public static string KindFor(bool caster) => caster ? Ashcaller.EntityName : CinderKnight.EntityName;

    /// <summary>The difficulty tier of a hall's garrison (<see cref="CaveDifficulty"/>): the hall's place in the descent,
    /// so it never falls going down. The dungeon lies too high for the caves' depth tiers to mean anything in it.</summary>
    public static int TierOf(int floor) => CaveDifficulty.Clamp(floor);

    /// <summary>
    /// The hall whose garrison a body with its feet at <paramref name="feet"/> rouses: the one it stands in or comes
    /// down toward, from <see cref="MobConfig.VolcanoGarrisonRouseBlocks"/> above its floor, so the guards stand at their
    /// posts before the stair's last steps show them. False outside every dungeon and below the vault.
    /// </summary>
    internal static bool TryRousedHall(Vector3 feet, out VolcanoSite site, out int floor)
    {
        floor = 0;
        var (x, y, z) = (MathUtils.FloorToInt(feet.X), MathUtils.FloorToInt(feet.Y), MathUtils.FloorToInt(feet.Z));
        site = VolcanoSites.At(x + 0.5f, z + 0.5f);
        if (!site.Exists || !VolcanoShaft.InShaft(site, x, y, z)) return false;
        var layout = VolcanoLayout.Of(site);
        for (floor = 0; floor < VolcanoRooms.Floors; floor++)
        {
            var rise = y - VolcanoRooms.Level(layout, floor);
            if (rise >= -1 && rise <= MobConfig.VolcanoGarrisonRouseBlocks) return true;
        }
        return false;
    }

    /// <summary>Whether a body at <paramref name="position"/> is where no hall guard follows: anywhere in a volcano's
    /// complex below the vault's floor, which is the stairwell down from it, the antechamber, the gate and the whole
    /// boss chamber.</summary>
    internal static bool OffLimits(Vector3 position)
    {
        var (x, y, z) = (MathUtils.FloorToInt(position.X), MathUtils.FloorToInt(position.Y), MathUtils.FloorToInt(position.Z));
        var site = VolcanoSites.At(x + 0.5f, z + 0.5f);
        return site.Exists && site.Deep.Exists && y < VolcanoLayout.VaultLevel - 1 && y >= VolcanoShape.ChamberBottom
            && Math.Abs(x - site.Deep.AxisX) <= VolcanoShape.DeepReach && Math.Abs(z - site.Deep.AxisZ) <= VolcanoShape.DeepReach;
    }

    /// <summary>Whether a dungeon guard standing at <paramref name="from"/> may go after <paramref name="point"/> (a
    /// target, or a place to stroll to): anywhere, but from the halls to where no guard follows
    /// (<see cref="OffLimits"/>). One that already stands there, a boss's own, is free.</summary>
    internal static bool GuardFollows(Vector3 from, Vector3 point) => OffLimits(from) || !OffLimits(point);

    /// <summary>The posts of a hall: the floor cell under each guard and whether it is a caster.</summary>
    internal static List<(int X, int GroundY, int Z, bool Caster)> Posts(VolcanoSite site, int floor)
    {
        var posts = new List<(int, int, int, bool)>();
        foreach (var (x, y, z, caster) in VolcanoRooms.Posts(site, floor)) posts.Add((x, y - 1, z, caster));
        return posts;
    }

    /// <summary>Whether a body at <paramref name="position"/> stands in a hall's story: within the dungeon's reach of
    /// the axis, between the hall's floor and its ceiling.</summary>
    internal static bool InHall(VolcanoSite site, int floor, Vector3 position)
    {
        var rise = position.Y - VolcanoRooms.Level(VolcanoLayout.Of(site), floor);
        return rise >= -1f && rise <= MobConfig.VolcanoGarrisonRouseBlocks
            && Math.Abs(position.X - site.Deep.AxisX) <= VolcanoShaft.Reach
            && Math.Abs(position.Z - site.Deep.AxisZ) <= VolcanoShaft.Reach;
    }
}
