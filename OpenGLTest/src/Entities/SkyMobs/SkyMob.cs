using System;
using System.Numerics;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Entities.SkyMobs;

/// <summary>
/// A mob of the sky islands (<see cref="Galeraptor"/>, <see cref="Cloudgolem"/>): a <see cref="RealmMob"/>
/// whose health and damage are scaled by the tier of the island zone it spawned in
/// (<see cref="SkyDifficulty"/>, read once where it spawned at the storey of that height; a save keeps it and the wire
/// carries it in the danger byte, so a restore and a client's mirror get the same numbers wherever the mob flew since).
/// Main thread only.
/// </summary>
public abstract class SkyMob : RealmMob
{
    protected SkyMob(EntityType type, Vector3 position, float moveReferenceSpeed, bool spawnIn,
        FlightTuning? flight = null)
        : base(type, position, moveReferenceSpeed, spawnIn, flight)
    {
        Tier = SkyDifficulty.TierAt(position.X, position.Y, position.Z);
        Health = MaxHealth;
    }

    /// <summary>The tier of the island zone this mob spawned in, fixed for life.</summary>
    public int Tier { get; private set; }

    /// <inheritdoc />
    protected override int BaseMaxHealth => SkyDifficulty.Scale(Type.MaxHealth, Tier);

    /// <inheritdoc />
    internal override int CarriedTier => Tier;

    /// <inheritdoc />
    internal override void MirrorDanger(int tier, bool champion, ChampionTrait trait)
    {
        RestoreTier(tier);
        SetDanger(0, champion, trait);
    }

    /// <summary>Takes the tier it spawned with back (a save restore, a client's mirror) without touching the health.</summary>
    internal void RestoreTier(int tier) => Tier = Math.Clamp(tier, 0, SkyZone.BigTier);
}
