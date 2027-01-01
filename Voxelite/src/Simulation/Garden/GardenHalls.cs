using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The gardens' boss halls, on the authoritative side: the boss of an unconquered garden stands asleep in its hall whenever
/// a player is near, and is let go once everybody is far off again. A boss is never saved itself, but the wounds of one that
/// was fighting are (<see cref="Capture"/>), and the one raised after the reload wakes with them. Its death conquers the garden (<see cref="GardenManager.BossDefeated"/>). The boss itself comes from the world's
/// boss manager through two hooks; without them no hall has one. Main thread only.
/// </summary>
public sealed class GardenHalls
{
    // The hall's walls swell a little into its box
    private const float WallMargin = 1f;

    // The wounds a save left the bosses of gardens nobody came near since
    private readonly Dictionary<GardenRecord, float[]> _wounds = [];

    /// <summary>Raises the named boss in a hall, to wake with the wounds given (null for whole); false when the hall is not
    /// loaded or has one already. <c>GardenBossManager.TryRaise</c>.</summary>
    public Func<string, GardenArena, float[]?, bool>? RaiseBoss { get; set; }

    /// <summary>Lets the boss of a hall go without a defeat; does nothing for an empty hall.
    /// <c>GardenBossManager.LetGo</c>.</summary>
    public Action<GardenArena>? LetBossGo { get; set; }

    /// <summary>What a fight has left of the boss of a hall (<see cref="GardenBoss.Wounds"/>), null for a whole one or none.
    /// <c>GardenBossManager.WoundsIn</c>.</summary>
    public Func<GardenArena, float[]?>? WoundsIn { get; set; }

    /// <summary>The wounds of the record's boss for the save, null when it is whole.</summary>
    internal float[]? Capture(GardenRecord record) =>
        _wounds.GetValueOrDefault(record) ?? WoundsIn?.Invoke(ArenaOf(record.Site));

    /// <summary>Keeps the <paramref name="wounds"/> <see cref="Capture"/> took for the boss's next raising.</summary>
    internal void Restore(GardenRecord record, float[]? wounds)
    {
        if (wounds != null) _wounds[record] = wounds;
    }

    internal void Update(GardenRecord record, IReadOnlyList<IMobTarget> targets)
    {
        if (RaiseBoss == null) return;
        var arena = ArenaOf(record.Site);
        var nearest = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
            nearest = MathF.Min(nearest, Vector3.DistanceSquared(targets[i].Eye, arena.Floor));
        if (nearest <= GardenPlayConfig.BossRaiseBlocks * GardenPlayConfig.BossRaiseBlocks)
        {
            if (RaiseBoss(BossOf(record.Site), arena, _wounds.GetValueOrDefault(record))) _wounds.Remove(record);
        }
        else if (nearest > GardenPlayConfig.BossLetGoBlocks * GardenPlayConfig.BossLetGoBlocks) Abandon(record);
    }

    /// <summary>Lets the boss of the record's hall go: nobody is near it, or its garden was conquered without it.</summary>
    internal void Abandon(GardenRecord record) => LetBossGo?.Invoke(ArenaOf(record.Site));

    /// <summary>The entity name of the boss waiting under <paramref name="site"/>.</summary>
    internal static string BossOf(GardenSite site) =>
        site.Layout.Boss == GardenBossKind.Antlered ? AntleredOne.EntityName : OldBloom.EntityName;

    /// <summary>The hall of <paramref name="site"/> as its boss knows it.</summary>
    internal static GardenArena ArenaOf(GardenSite site)
    {
        var hall = site.Layout.BossHall;
        var (low, high) = WorldBox(site, hall.Box);
        var pillars = new GardenPillar[site.Layout.Pillars.Count];
        for (var i = 0; i < pillars.Length; i++)
        {
            var (u, v) = site.Layout.Pillars[i];
            var (min, max) = WorldBox(site, new GardenBox(u, v, u, v).Grown(1));
            pillars[i] = new GardenPillar(min, max);
        }
        var middle = (low + high) * 0.5f;
        var half = (high - low) * 0.5f - new Vector2(WallMargin);
        return new GardenArena(new Vector3(middle.X, hall.FloorY + 1, middle.Y), half.X, half.Y, hall.CeilingY + 1, pillars);
    }

    // The box on the world's ground plane, from the low edge of its first cell to the high edge of its last
    private static (Vector2 Low, Vector2 High) WorldBox(GardenSite site, in GardenBox box)
    {
        var (x0, z0) = site.ToWorld(box.U0, box.V0);
        var (x1, z1) = site.ToWorld(box.U1, box.V1);
        return (new Vector2(Math.Min(x0, x1), Math.Min(z0, z1)), new Vector2(Math.Max(x0, x1) + 1, Math.Max(z0, z1) + 1));
    }
}
