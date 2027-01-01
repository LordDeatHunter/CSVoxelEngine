using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation;

/// <summary>
/// What the frost lands' animals do to players beyond a plain blow, billed for the <see cref="WildlifeManager"/>: a
/// <see cref="Yeti"/>'s roar builds the cold gauge of everybody it reaches (<see cref="IMobTarget.Chill"/>) and its
/// boulder flies as a mob missile (<see cref="Boulders"/>) that hurts and throws back the one it lands on; a
/// <see cref="FrostWisp"/>'s bolt (<see cref="Bolts"/>) hurts and chills the one it touches, and the wisp itself drains
/// the warmth of whoever stands near it. GL-free, authoritative side only, main thread only.
/// </summary>
internal sealed class FrostAttacks(FrostAttacks.Biller hit)
{
    /// <summary>The manager's hit (<c>RealmMobManager.Hit</c>): bills one blow and says whether it landed.</summary>
    internal delegate bool Biller(IMobTarget target, int damage, HitKind kind, Vector3 from, float knockbackSpeed,
        float lift, string? attacker);

    private readonly MobMissiles _boulders = new();
    private readonly MobMissiles _bolts = new();
    private ushort _boulderItem;
    private ushort _boltItem;

    /// <summary>The yetis' boulders in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Boulders => _boulders.Flying;

    /// <summary>The frost wisps' bolts in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Bolts => _bolts.Flying;

    /// <summary>Takes what <paramref name="mob"/>'s clips reached this frame: a yeti's roar chills every target in
    /// reach (never an immune one) and its throw's release launches a boulder; a frost wisp's cast launches a bolt.</summary>
    public void Take(Animal mob, IReadOnlyList<IMobTarget> targets)
    {
        if (mob is FrostWisp wisp)
        {
            if (!wisp.TryTakeBolt(out var from, out var boltVelocity)) return;
            if (_boltItem == 0) _boltItem = ContentRegistry.RequireItem(FrostWisp.BoltItemName).Id;
            _bolts.Launch(_boltItem, from, boltVelocity, wisp.DangerDamage(FrostMobConfig.WispBoltDamage),
                FrostMobConfig.WispBoltGravityScale, FrostMobConfig.WispBoltLifeSeconds);
            return;
        }

        if (mob is not Yeti yeti) return;
        if (yeti.TryTakeRoar())
        {
            for (var t = 0; t < targets.Count; t++)
            {
                var target = targets[t];
                if (!target.IsImmune && Yeti.RoarReaches(yeti.Position, target.Eye)) target.Chill(YetiConfig.RoarChill);
            }
        }

        if (!yeti.TryTakeBoulder(out var origin, out var velocity)) return;
        if (_boulderItem == 0) _boulderItem = ContentRegistry.RequireItem(Yeti.BoulderItemName).Id;
        _boulders.Launch(_boulderItem, origin, velocity, yeti.DangerDamage(YetiConfig.BoulderDamage),
            touchHalfExtent: YetiConfig.BoulderTouchHalfExtent);
    }

    /// <summary>Flies the boulders and bolts one frame and bills each one that landed on somebody, in the name of
    /// <paramref name="thrower"/> (the yeti's display name) or <paramref name="caster"/> (the frost wisp's); then
    /// every living frost wisp among <paramref name="animals"/> drains the warmth of the targets near it.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        IReadOnlyList<Animal> animals, string? thrower, string? caster)
    {
        _boulders.Update(deltaTime, chunks, targets);
        foreach (var landed in _boulders.Hits)
            hit(landed.Target, landed.Damage, HitKind.Projectile, landed.Position, YetiConfig.BoulderKnockbackSpeed,
                YetiConfig.BoulderKnockbackLift, thrower);

        _bolts.Update(deltaTime, chunks, targets);
        foreach (var struck in _bolts.Hits)
            if (hit(struck.Target, struck.Damage, HitKind.Projectile, struck.Position,
                    FrostMobConfig.WispBoltKnockbackSpeed, 0f, caster))
                struck.Target.Chill(FrostMobConfig.WispBoltChill);

        Drain(deltaTime, targets, animals);
    }

    // The wisps' cold: each one near a target adds its share, so a swarm chills faster than one
    private static void Drain(float deltaTime, IReadOnlyList<IMobTarget> targets, IReadOnlyList<Animal> animals)
    {
        for (var i = 0; i < animals.Count; i++)
        {
            if (animals[i] is not FrostWisp { IsDying: false, IsDead: false } wisp) continue;
            for (var t = 0; t < targets.Count; t++)
            {
                var target = targets[t];
                if (target.IsImmune || !FrostWisp.DrainReaches(wisp.Position, target.Eye)) continue;
                target.Chill(FrostMobConfig.WispDrainPerSecond * deltaTime);
            }
        }
    }
}
