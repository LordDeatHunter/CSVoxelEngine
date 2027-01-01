using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Magic.Arcana.Casting.Forms;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// A bolt called from the sky: <see cref="TraitEffectConfig.SkyfallDelaySeconds"/> after the landing that called it,
/// it strikes the spot: an arc from high above, the blast's sound, and for every mob within
/// <see cref="TraitEffectConfig.SkyfallRadius"/> the spell's damage over
/// <see cref="TraitEffectConfig.SkyfallDamageSeconds"/> and its traits, as a delivery sent on.
/// </summary>
internal sealed class SkyStrikeBody(FormCast sent, Vector3 where) : SpellBody(sent, where, Vector3.Zero, 0.2f)
{
    public override SpellBodyShape Shape => SpellBodyShape.Creep;

    public override bool Update(float deltaTime)
    {
        if (Age < TraitEffectConfig.SkyfallDelaySeconds) return true;
        var world = Cast.World;
        var at = Position;
        world.Launch(new ArcBody(Cast, at + Vector3.UnitY * TraitEffectConfig.SkyfallBoltBlocks, at, FormFlightConfig.ArcSeconds * 1.5f));
        world.Sound(SfxLibrary.ExplosionGroup, at);
        world.Impact(Cast, at + Vector3.UnitY * 0.5f, TraitEffectConfig.SkyfallRadius * 1.5f);
        var damage = TraitDamage.PerSecond(Cast) * TraitEffectConfig.SkyfallDamageSeconds;
        foreach (var mob in SpellTargeting.Within(world.Mobs, at, TraitEffectConfig.SkyfallRadius))
            world.Hit(Cast, mob, damage, at + Vector3.UnitY * 2f, -Vector3.UnitY);
        world.Touch(Cast, new Vector3(MathF.Floor(at.X), MathF.Floor(at.Y - 0.5f), MathF.Floor(at.Z)));
        return false;
    }
}
