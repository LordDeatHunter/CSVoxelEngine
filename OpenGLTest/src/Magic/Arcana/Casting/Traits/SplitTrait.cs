using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forms;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Split: where the spell hits it throws out smaller copies of itself, one more than the trait's strength, in an
/// even fan away from the hit (<see cref="SplinterBody"/>). A splinter deals a share of the spell's damage with its
/// other traits and never splits again.
/// </summary>
internal sealed class SplitTrait : ISpellTrait
{
    public string Id => "split";

    public void OnMob(in TraitHit hit) =>
        Scatter(hit.Cast, hit.Mob.SightOrigin, FormTargets.Flat(hit.Direction, Vector3.UnitX), hit.Strength, hit.Mob);

    // Off a cell the splinters come back toward the caster's side
    public void OnCell(in TraitTouch touch) => Scatter(touch.Cast, ZoneTraits.TopOf(touch.Cell) + Vector3.UnitY * 0.4f,
        -FormTargets.Flat(touch.Cast.Direction, Vector3.UnitX), touch.Strength, null);

    private void Scatter(FormCast cast, Vector3 from, Vector3 forward, int strength, Mob? struck)
    {
        if (!ZoneTraits.MayLeave(cast, Id, TraitEffectConfig.SplitGapSeconds)) return;
        var count = strength + 1;
        for (var i = 0; i < count; i++)
        {
            var turn = (i - (count - 1) * 0.5f) * TraitEffectConfig.SplitFanStep;
            var direction = Vector3.Transform(forward, Matrix4x4.CreateRotationY(turn));
            direction = Vector3.Normalize(direction + Vector3.UnitY * TraitEffectConfig.SplitLift);
            cast.World.Launch(new SplinterBody(cast.SentOn(from, direction, TraitEffectConfig.SplitShare), struck));
        }
    }
}
