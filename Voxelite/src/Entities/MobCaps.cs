using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Effects.Sky;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Shrines;

namespace VoxelEngine.Entities;

/// <summary>
/// The global mob caps every kind spawns under, judged against the living mobs of every
/// registered <see cref="IMobPopulation"/> together. A natural spawn (a manager's ring spawner) is
/// refused once <see cref="NaturalCap"/> hostile mobs live (<see cref="MobConfig.MobNaturalCap"/> for each of
/// the <see cref="Players"/> in play), and the wild animals (<see cref="IMobPopulation.IsWildlife"/>) fill a
/// budget of their own beside it (<see cref="WildlifeCap"/>), as the critters among them do beside both
/// (<see cref="CritterCap"/>); a forced spawn (a slime
/// splitting, a scenario, a save restore, a client mirroring its server) may pass that, but never
/// <see cref="MobConfig.MobHardCap"/>, which is also what the healthbar buffers are sized
/// by (<see cref="MobConfig.MobsMaxAlive"/>). <see cref="World"/> owns one and hands it to
/// every manager it builds; a manager built alone makes its own. Main thread only.
/// </summary>
public sealed class MobCaps
{
    private readonly List<IMobPopulation> _populations = [];

    /// <summary>Counts <paramref name="population"/> from now on (once, however often it registers).</summary>
    public void Register(IMobPopulation population)
    {
        ArgumentNullException.ThrowIfNull(population);
        if (!_populations.Contains(population))
            _populations.Add(population);
    }

    /// <summary>Living mobs of every registered kind together.</summary>
    public int Living
    {
        get
        {
            var living = 0;
            for (var i = 0; i < _populations.Count; i++)
                living += _populations[i].LivingCount;
            return living;
        }
    }

    /// <summary>How many players the mobs spawn around (the world sets it each frame); the natural cap grows
    /// with it, up to <see cref="MobConfig.MobNaturalCapMaxPlayers"/> of them.</summary>
    public int Players { get; set; } = 1;

    /// <summary>The most living mobs the ring spawners fill up to: <see cref="MobConfig.MobNaturalCap"/> for
    /// each player in play.</summary>
    public int NaturalCap =>
        MobConfig.MobNaturalCap * Math.Clamp(Players, 1, MobConfig.MobNaturalCapMaxPlayers);

    /// <summary>The most living wild animals their spawner fills up to: <see cref="WildlifeConfig.WildlifeCap"/>
    /// for each player in play, like <see cref="NaturalCap"/>.</summary>
    public int WildlifeCap =>
        WildlifeConfig.WildlifeCap * Math.Clamp(Players, 1, MobConfig.MobNaturalCapMaxPlayers);

    /// <summary>The most living critters their spawner fills up to: <see cref="WildlifeConfig.CritterCap"/> for
    /// each player in play, like <see cref="NaturalCap"/>.</summary>
    public int CritterCap =>
        WildlifeConfig.CritterCap * Math.Clamp(Players, 1, MobConfig.MobNaturalCapMaxPlayers);

    /// <summary>Whether the spawners populate the world at all (on by default). A profiling test world turns it off,
    /// so its scenario's forced spawns are the only mobs; forced spawns never read it.</summary>
    public bool NaturalSpawns { get; set; } = true;

    /// <summary>Whether a ring spawner may add a hostile mob: fewer than the natural cap are alive.</summary>
    public bool AllowsNaturalSpawn => NaturalSpawns && LivingOf(wildlife: false) < NaturalCap;

    /// <summary>Whether a ring spawner may add a hostile mob at <paramref name="at"/>: the natural cap has room
    /// (<see cref="AllowsNaturalSpawn"/>) and fewer than <see cref="MobConfig.MobLocalCap"/> living hostile mobs stand
    /// within <see cref="MobConfig.MobLocalCapRadiusBlocks"/> of it, so one cave or island never fills with the
    /// whole world's share. A pack asks at its leader, so it stops growing once the spot is crowded. Nothing hostile spawns
    /// naturally inside a desert pyramid or a jungle shrine, nor anything at all in a Lost Garden (<see cref="IsClosedToNature"/>): their
    /// halls read as cave floor, but each raises only its own.</summary>
    public bool AllowsNaturalSpawnAt(Vector3 at)
    {
        if (!AllowsNaturalSpawn || PyramidPlacement.TryFindHolding(at, out _)) return false;
        var (x, y, z) = at.BlockCell();
        if (JungleShrinePlacement.TryFindHolding(x, y, z, out _)) return false;
        if (IsClosedToNature(at)) return false;
        var crowd = 0;
        for (var i = 0; i < _populations.Count; i++)
        {
            crowd += _populations[i].LivingWithin(at, MobConfig.MobLocalCapRadiusBlocks);
            if (crowd >= MobConfig.MobLocalCap) return false;
        }
        return true;
    }

    /// <summary>Whether <paramref name="at"/> lies in a Lost Garden (its hill and all of its dungeon), where no spawner
    /// places anything, hostile or not: every natural spawn asks this at the spot of each body, a pack's every member
    /// included. A forced spawn (the garden's own garrisons, bosses and what its water brings back) never does.</summary>
    public static bool IsClosedToNature(Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        return GardenPlacement.TryFindHolding(x, y, z, out _);
    }

    /// <summary>Whether the wildlife spawner may add an animal: fewer than the wildlife cap are alive, the
    /// critters not counted.</summary>
    public bool AllowsWildlifeSpawn => NaturalSpawns && LivingOf(wildlife: true) < WildlifeCap;

    /// <summary>Whether the critter spawner may add a critter: fewer than the critter cap are alive.</summary>
    public bool AllowsCritterSpawn => NaturalSpawns && LivingCritters < CritterCap;

    /// <summary>How fast the hostile ring spawners' timers run: 1 at the natural cap, rising evenly to
    /// 1 + <see cref="MobConfig.MobSpawnRefillHaste"/> with nothing alive, so an emptied world refills
    /// quickly and a full one only tops up.</summary>
    public float SpawnHaste => Haste(LivingOf(wildlife: false), NaturalCap);

    /// <summary><see cref="SpawnHaste"/> for the wildlife spawner, against the wildlife cap.</summary>
    public float WildlifeSpawnHaste => Haste(LivingOf(wildlife: true), WildlifeCap);

    /// <summary><see cref="SpawnHaste"/> for the critter spawner, against the critter cap.</summary>
    public float CritterSpawnHaste => Haste(LivingCritters, CritterCap);

    private static float Haste(int living, int cap) =>
        1f + MobConfig.MobSpawnRefillHaste * (1f - Math.Min(1f, living / (float)cap));

    // Living animals of the wildlife populations (their critters and their hostile kinds apart), or the living mobs of
    // all the others with those hostile kinds; what a spawn boost placed fills that boost's headroom instead, so it is
    // not counted either
    private int LivingOf(bool wildlife)
    {
        var living = 0;
        for (var i = 0; i < _populations.Count; i++)
        {
            var population = _populations[i];
            if (population.IsWildlife == wildlife)
                living += population.LivingCount - population.LivingCritters - population.LivingBoosted - population.LivingKept;
            living += wildlife ? -population.LivingUnderHostileCap : population.LivingUnderHostileCap;
        }
        return living;
    }

    // Living critters of every population together
    private int LivingCritters
    {
        get
        {
            var living = 0;
            for (var i = 0; i < _populations.Count; i++)
                living += _populations[i].LivingCritters;
            return living;
        }
    }

    /// <summary>The world's lighting clock (<see cref="WorldClock.LightingTime"/>), which the world sets each frame; a manager
    /// built alone keeps 0, in the first morning.</summary>
    public double WorldTime { get; set; }

    /// <summary>Whether a miniboss may spawn naturally at <paramref name="at"/>: the world is past its first
    /// <see cref="MobConfig.MinibossGraceSeconds"/>, and no living miniboss of any registered kind stands within
    /// <see cref="MobConfig.MinibossSpacingBlocks"/>. A forced spawn (a scenario, a save restore) never asks.</summary>
    public bool AllowsMiniboss(Vector3 at)
    {
        if (WorldTime - DayCycle.NewWorldTime < MobConfig.MinibossGraceSeconds) return false;
        for (var i = 0; i < _populations.Count; i++)
            if (_populations[i].HasMinibossWithin(at, MobConfig.MinibossSpacingBlocks)) return false;
        return true;
    }

    /// <summary>Whether a living miniboss among <paramref name="mobs"/> stands within <paramref name="radius"/> blocks
    /// of <paramref name="at"/>: the one rule every population's <see cref="IMobPopulation.HasMinibossWithin"/> runs.</summary>
    public static bool AnyMinibossWithin<TMob>(IReadOnlyList<TMob> mobs, Vector3 at, float radius) where TMob : Mob
    {
        var radiusSquared = radius * radius;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.Type.IsMiniboss && !mob.IsDying && Vector3.DistanceSquared(mob.Position, at) <= radiusSquared)
                return true;
        }
        return false;
    }

    /// <summary>How many living mobs among <paramref name="mobs"/> stand within <paramref name="radius"/> blocks of
    /// <paramref name="at"/> in 3D, of those <paramref name="counts"/> admits when given: the one rule every
    /// population's <see cref="IMobPopulation.LivingWithin"/> runs.</summary>
    public static int CountLivingWithin<TMob>(IReadOnlyList<TMob> mobs, Vector3 at, float radius,
        Func<TMob, bool>? counts = null) where TMob : Mob
    {
        var radiusSquared = radius * radius;
        var count = 0;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (!mob.IsDying && Vector3.DistanceSquared(mob.Position, at) <= radiusSquared && counts?.Invoke(mob) != false)
                count++;
        }
        return count;
    }

    /// <summary>How many forced spawns still fit under the hard cap (0 once it is full).</summary>
    public int ForcedRoom => Math.Max(0, MobConfig.MobHardCap - Living);
}
