using System.Numerics;

namespace VoxelEngine.Entities;

/// <summary>
/// One mob kind's live population as the global caps see it (<see cref="MobCaps"/>): every mob
/// manager registers itself, so a kind added later is counted without a cap of its own.
/// </summary>
public interface IMobPopulation
{
    /// <summary>Mobs of this kind that are alive; a mob playing its death
    /// (<see cref="Mob.IsDying"/>) no longer counts.</summary>
    int LivingCount { get; }

    /// <summary>Whether these are animals of the wild (deer, boars), which fill their own budget
    /// (<see cref="MobCaps.WildlifeCap"/>) instead of the hostile natural cap, so a herd never takes an
    /// enemy's place nor the other way round. False for every hostile kind.</summary>
    bool IsWildlife => false;

    /// <summary>How many of <see cref="LivingCount"/> are critters (the small life: a moth, a beetle), which fill
    /// a third budget (<see cref="MobCaps.CritterCap"/>) beside the animals', so a swarm never takes a herd's
    /// place. 0 for every kind that has none.</summary>
    int LivingCritters => 0;

    /// <summary>How many of <see cref="LivingCount"/> a spawn boost placed (<c>SpawnBoostRule</c>), which fill their
    /// boost's own headroom instead of the natural, wildlife or critter budget, so a crab beach never takes the other
    /// animals' place nor the other way round. 0 for a kind that is never boosted.</summary>
    int LivingBoosted => 0;

    /// <summary>How many of the living ones a player keeps (<see cref="Mob.IsKept"/>, a tamed animal): left out of the
    /// natural caps like the boosted ones, still counted by the hard cap.</summary>
    int LivingKept => 0;

    /// <summary>How many living mobs of a wildlife population are hostile ones that only share its wiring (a rat, a
    /// giant scarab): they fill the hostile natural cap, not the animals' budget. 0 for every other population, whose
    /// mobs all fill the one cap <see cref="IsWildlife"/> names.</summary>
    int LivingUnderHostileCap => 0;

    /// <summary>Whether a living miniboss (<see cref="EntityType.IsMiniboss"/>) of this kind stands within
    /// <paramref name="radius"/> blocks of <paramref name="at"/>. False for a kind that has none.</summary>
    bool HasMinibossWithin(Vector3 at, float radius) => false;

    /// <summary>How many living hostile mobs of this kind stand within <paramref name="radius"/> blocks of
    /// <paramref name="at"/> (in 3D), what the local crowd cap counts (<see cref="MobCaps.AllowsNaturalSpawnAt"/>).
    /// 0 for a kind that never crowds a spawn.</summary>
    int LivingWithin(Vector3 at, float radius) => 0;
}
