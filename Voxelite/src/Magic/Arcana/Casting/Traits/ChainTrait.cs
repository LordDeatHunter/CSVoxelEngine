using System.Numerics;
using System;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Chain: after a hit the spell jumps on as lightning to the next mob in reach, once per point of strength, further
/// through water, wet mobs and metal (<see cref="ChainJumps"/>); a jump carries the spell's other traits but starts
/// nothing of its own. Cast while the caster stands in water it shocks the caster too, for a share of the cast.
/// </summary>
internal sealed class ChainTrait : ISpellTrait
{
    public string Id => ChainForm.ChainTraitId;

    /// <summary>On yourself: a static crackle that shocks the next mob that hits you; in water it shocks you too.</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.Charge(cast, strength);

    public void OnCast(FormCast cast, int strength)
    {
        var world = cast.World;
        if (cast.Secondary || cast.Echo || !world.Wades(cast.Caster.Eye)) return;
        // A held form shocks now and then, for what it deals in between; a form cast once shocks with every cast
        var share = FormFlightConfig.ChainSelfShockShare;
        var damage = cast.Reading.Power * share;
        if (cast.Reading.Held)
        {
            if (!world.Gate.Open(cast.Caster, "chain-self", world.Now, TraitEffectConfig.ChainSelfShockGapSeconds)) return;
            damage = TraitDamage.PerSecond(cast) * TraitEffectConfig.ChainSelfShockGapSeconds * share;
        }
        world.Backlash(cast.Caster, Math.Max(1, (int)MathF.Round(damage)), FormFlightConfig.ChainSelfDeathMessage);
        world.Launch(new ArcBody(cast, cast.Origin, cast.Caster.Eye - Vector3.UnitY * Player.Camera.EyeHeight));
    }

    public void OnMob(in TraitHit hit)
    {
        if (ChainJumps.Jumping || hit.Cast.Secondary) return;
        var world = hit.Cast.World;
        var from = hit.Mob.SightOrigin;
        ChainJumps.Run(hit.Cast.SentOn(from, hit.Direction, 1f), from, hit.Mob, ChainJumps.Conducts(world, hit.Mob),
            hit.Strength, TraitEffectConfig.ChainTraitReachBlocks, hit.Damage * TraitEffectConfig.ChainTraitShare);
    }
}
