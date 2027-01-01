using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Cloud: where the spell lands it leaves a hanging cloud of its element for a while (steam scalds, frost chills:
/// whatever the spell's other traits do to what is inside it), bigger and longer-lived the stronger the trait. See
/// <see cref="ZoneBody"/>.
/// </summary>
internal sealed class CloudTrait : ISpellTrait
{
    public string Id => "cloud";

    /// <summary>On yourself: a cloud of the element around you that keeps mobs back (it never touches a player).</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.Zone(cast, strength, flat: false);

    public void OnMob(in TraitHit hit) => Leave(hit.Cast, hit.Mob.Position, hit.Strength);

    public void OnCell(in TraitTouch touch) =>
        Leave(touch.Cast, ZoneTraits.TopOf(touch.Cell) + Vector3.UnitY * TraitEffectConfig.CloudHoverBlocks, touch.Strength);

    private void Leave(FormCast cast, Vector3 at, int strength)
    {
        if (!ZoneTraits.MayLeave(cast, Id, TraitEffectConfig.ZoneGapSeconds)) return;
        var radius = (TraitEffectConfig.CloudRadius + TraitEffectConfig.CloudRadiusPerStrength * (strength - 1))
                     * (1f + cast.Charge * SpellChargeConfig.SizeAtFull);
        var seconds = TraitEffectConfig.CloudSeconds + TraitEffectConfig.CloudSecondsPerStrength * (strength - 1);
        cast.World.Launch(new ZoneBody(cast.SentOn(at, Vector3.UnitY, 1f), at, radius, seconds, flat: false));
    }
}
