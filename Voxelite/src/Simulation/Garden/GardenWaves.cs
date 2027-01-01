using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// What a fight room sends, a pure function of the site's hash, the room and how many players stand in it: two or three
/// waves of the garden's five mobs, each a little larger than the last, and larger for more players but never in step with
/// them. Every wave is led by a kind that comes up close, and at most half of it keeps its distance.
/// </summary>
internal static class GardenWaves
{
    internal const string WokenStatue = "woken_statue";
    internal const string Thornling = "thornling";
    internal const string SpitterBloom = "spitter_bloom";
    internal const string MossBoar = "moss_boar";
    internal const string DriftSpore = "drift_spore";

    private const int FightSalt = 0x4649;

    // The kinds a wave is led by, which come up close, and those that back them up from afar
    private static readonly string[] Leaders = [WokenStatue, Thornling, MossBoar];
    private static readonly string[] Backers = [Thornling, SpitterBloom, DriftSpore];

    /// <summary>How many waves the fight of <paramref name="room"/> has.</summary>
    internal static int CountOf(GardenSite site, GardenSpace room) =>
        GardenPlayConfig.MinWaves + Rolls(site, room, 0).NextInt(GardenPlayConfig.MaxWaves - GardenPlayConfig.MinWaves + 1);

    /// <summary>The entity names of wave <paramref name="wave"/> (from 0) for <paramref name="players"/> players
    /// inside.</summary>
    internal static string[] MobsOf(GardenSite site, GardenSpace room, int wave, int players)
    {
        var rng = Rolls(site, room, wave + 1);
        var size = GardenPlayConfig.WaveBaseMobs + wave * GardenPlayConfig.WaveStepMobs
                   + Math.Max(0, players - 1) * GardenPlayConfig.WavePlayerMobs + rng.NextInt(2);
        var mobs = new string[Math.Clamp((int)size, 1, GardenPlayConfig.WaveMaxMobs)];
        var leader = Leaders[rng.NextInt(Leaders.Length)];
        var backer = Backers[rng.NextInt(Backers.Length)];
        for (var i = 0; i < mobs.Length; i++) mobs[i] = (i & 1) == 0 ? leader : backer;
        return mobs;
    }

    private static SplitMix64 Rolls(GardenSite site, GardenSpace room, int roll) =>
        new(SplitMix64.Mix(site.Hash + (ulong)(FightSalt + room.Index * 16 + roll)));
}
