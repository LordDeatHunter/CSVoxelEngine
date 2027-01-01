using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Root: holds a mob where it stands for a moment, longer the stronger it is, with two crossed vines over its feet;
/// a big mob is held for a share of that and a boss not at all, and a mob just let go cannot be held again at once
/// (<see cref="HoldResistance"/>). A cell it touches grows by a stage: a crop that is not ripe, a sapling.
/// </summary>
internal sealed class RootTrait : ISpellTrait
{
    /// <summary>The status effect a root leaves.</summary>
    public const string Effect = "rooted";

    public string Id => "root";

    public string? MobEffect => Effect;

    /// <summary>On yourself: plants your feet (<c>anchored</c>): no knockback while it lasts.</summary>
    public void OnSelf(SelfCast cast, int strength) => cast.Apply(SelfEffects.Anchored, strength);

    public void OnMob(in TraitHit hit)
    {
        var effect = StatusEffectRegistry.Require(Effect);
        var seconds = effect.DurationSeconds
                      * (TraitEffectConfig.RootDurationBase + TraitEffectConfig.RootDurationPerStrength * hit.Strength);
        if (!HoldResistance.TryHold(hit.Mob, seconds, out var held)) return;
        if (!StatusEffects.Apply(hit.Mob, Effect, held / effect.DurationSeconds)) return;
        hit.Mob.Shove(FormTargets.Flat(hit.Direction, Vector3.UnitX), 0f);

        var feet = hit.Mob.Position - Vector3.UnitY * (hit.Mob.BodyHalfHeight - 0.1f);
        var span = hit.Mob.BodyHalfExtent + 0.35f;
        var world = hit.Cast.World;
        world.Launch(new VineBody(hit.Cast, feet, Vector3.Normalize(new Vector3(1f, 0f, 1f)), span, held));
        world.Launch(new VineBody(hit.Cast, feet, Vector3.Normalize(new Vector3(1f, 0f, -1f)), span, held));
    }

    public void OnCell(in TraitTouch touch)
    {
        var world = touch.Cast.World;
        if (world.Gate.Open(touch.Cast.Caster, Id, world.Now, TraitEffectConfig.RootGrowGapSeconds))
            world.Grow(touch.Cell);
    }
}
