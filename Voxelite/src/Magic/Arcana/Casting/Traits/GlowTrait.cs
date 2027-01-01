using System.Numerics;
using System;
using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Glow: the spell hurts the undead double (<see cref="FormTuning.UndeadDamage"/>), blinds what it hits for a moment,
/// and leaves glowing motes where it lands and where a held form touches (<see cref="MoteBody"/>), each lighting the
/// cells around it with a point light, the way the game lights a held torch or a primed charge, so no block light is
/// left behind. A caster's motes keep <see cref="FieldTraitsConfig.GlowMoteSpacing"/> apart.
/// </summary>
internal sealed class GlowTrait : ISpellTrait
{
    public string Id => "glow";

    /// <summary>On yourself: you shine (<c>radiant</c>), a light around you for its duration.</summary>
    public void OnSelf(SelfCast cast, int strength) => cast.Apply(SelfEffects.Radiant, strength);

    public void Tune(ref FormTuning tuning, int strength) =>
        tuning.UndeadDamage = MathF.Max(tuning.UndeadDamage, FieldTraitsConfig.GlowUndeadFactor);

    public void OnMob(in TraitHit hit) => hit.Mob.Blind(FieldTraitsConfig.GlowBlindSeconds);

    public void OnCell(in TraitTouch touch) =>
        Leave(touch.Cast, touch.Cell + new Vector3(0.5f), touch.Strength);

    public void OnLand(in TraitLand land) => Leave(land.Cast, land.At + Vector3.UnitY * 0.4f, land.Strength);

    private static void Leave(FormCast cast, Vector3 at, int strength)
    {
        var world = cast.World;
        foreach (var body in world.Bodies)
            if (body is MoteBody && ReferenceEquals(body.Cast.Caster, cast.Caster)
                && Vector3.DistanceSquared(body.Position, at) < FieldTraitsConfig.GlowMoteSpacing * FieldTraitsConfig.GlowMoteSpacing)
                return;
        world.Launch(new MoteBody(cast, at,
            FieldTraitsConfig.GlowMoteSeconds + FieldTraitsConfig.GlowMotePerStrength * (strength - 1)));
    }
}
