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
/// boulder flies as a mob missile (<see cref="Boulders"/>) that hurts and throws back the one it lands on. GL-free,
/// authoritative side only, main thread only.
/// </summary>
internal sealed class FrostAttacks(FrostAttacks.Biller hit)
{
    /// <summary>The manager's hit (<c>RealmMobManager.Hit</c>): bills one blow and says whether it landed.</summary>
    internal delegate bool Biller(IMobTarget target, int damage, HitKind kind, Vector3 from, float knockbackSpeed,
        float lift, string? attacker);

    private readonly MobMissiles _boulders = new();
    private ushort _boulderItem;

    /// <summary>The yetis' boulders in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Boulders => _boulders.Flying;

    /// <summary>Takes what <paramref name="mob"/>'s clips reached this frame: a roar chills every target in reach
    /// (never an immune one), a throw's release launches its boulder.</summary>
    public void Take(Animal mob, IReadOnlyList<IMobTarget> targets)
    {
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

    /// <summary>Flies the boulders one frame and bills each one that landed on somebody, in
    /// <paramref name="thrower"/>'s name (the yeti's display name).</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, string? thrower)
    {
        _boulders.Update(deltaTime, chunks, targets);
        foreach (var landed in _boulders.Hits)
            hit(landed.Target, landed.Damage, HitKind.Projectile, landed.Position, YetiConfig.BoulderKnockbackSpeed,
                YetiConfig.BoulderKnockbackLift, thrower);
    }
}
