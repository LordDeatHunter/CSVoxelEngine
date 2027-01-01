using System;
using VoxelEngine.WorldGen.Sky.Caves;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// The built islands (<see cref="SkyIslandBody"/>), a large one's caves carved into it last
/// (<see cref="SkyCaveCarver"/>), cached: an island spans dozens of chunk columns and is built once for
/// all of them. Each thread keeps the few it read last at hand, since the stamp, the trees and the structures ask the
/// same island column after column.
/// </summary>
internal static class SkyIslandBodies
{
    private const int Recent = 8;

    private static readonly GenerationalCache<SkyIslandPlan, SkyIslandBody> Cache =
        new(SkyIslandBodyConfig.BodyCacheCapacity, SkyIslandBodyConfig.CacheGenerations);

    private static readonly Func<SkyIslandPlan, SkyIslandBody> Build = static plan => SkyCaveCarver.Carve(plan, SkyIslandBuilder.Build(plan));

    [ThreadStatic] private static (SkyIslandPlan? Plan, SkyIslandBody? Body, int Generation)[]? t_recent;
    [ThreadStatic] private static int t_next;

    /// <summary>Drops every built island (<see cref="WorldSeed.Apply"/>): they depend on the seed's noises.</summary>
    internal static void ResetCache() => Cache.Clear();

    internal static SkyIslandBody Of(SkyIslandPlan plan)
    {
        var recent = t_recent ??= new (SkyIslandPlan?, SkyIslandBody?, int)[Recent];
        var generation = SkyIslands.Generation;
        foreach (ref readonly var entry in recent.AsSpan())
            if (ReferenceEquals(entry.Plan, plan) && entry.Generation == generation) return entry.Body!;

        var body = Cache.GetOrAdd(plan, Build);
        recent[t_next] = (plan, body, generation);
        t_next = (t_next + 1) % Recent;
        return body;
    }
}
