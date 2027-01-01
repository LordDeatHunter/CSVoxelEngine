using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Linger: where the spell lands it leaves a patch of its element on the ground for a while (burning ground, ice,
/// vines, magma: whatever the spell's other traits make of it), bigger and longer-lived the stronger the trait. The
/// patch lies on the ground under the landing; a landing high in the air leaves none. See <see cref="ZoneBody"/>.
/// </summary>
internal sealed class LingerTrait : ISpellTrait
{
    public string Id => "linger";

    /// <summary>On yourself: the patch forms around your feet and does not touch you.</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.Zone(cast, strength, flat: true);

    public void OnMob(in TraitHit hit) => Leave(hit.Cast, hit.Mob.Position - Vector3.UnitY * hit.Mob.BodyHalfHeight, hit.Strength);

    public void OnCell(in TraitTouch touch) => Leave(touch.Cast, ZoneTraits.TopOf(touch.Cell), touch.Strength);

    private void Leave(FormCast cast, Vector3 at, int strength)
    {
        if (cast.Secondary || ZoneTraits.GroundUnder(cast.World, at) is not { } ground) return;
        if (!ZoneTraits.MayLeave(cast, Id, TraitEffectConfig.ZoneGapSeconds)) return;
        var radius = (TraitEffectConfig.PatchRadius + TraitEffectConfig.PatchRadiusPerStrength * (strength - 1))
                     * (1f + cast.Charge * SpellChargeConfig.SizeAtFull);
        var seconds = TraitEffectConfig.PatchSeconds + TraitEffectConfig.PatchSecondsPerStrength * (strength - 1);
        cast.World.Launch(new ZoneBody(cast.SentOn(ground, Vector3.UnitY, 1f), ground + Vector3.UnitY * 0.06f, radius,
            seconds, flat: true));
    }
}
