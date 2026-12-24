using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>The shards stuck in a mob: they ride on it for as long as its mark lasts (<see cref="StuckMetal"/>) and
/// cost it a point of health every <see cref="TraitEffectConfig.StickBleedSeconds"/>, a wound with no knockback
/// and no traits.</summary>
internal sealed class StuckBody(FormCast cast, Mob mob) : SpellBody(cast, mob.Position, mob.Velocity, mob.BodyHalfExtent)
{
    private float _untilBleed = TraitEffectConfig.StickBleedSeconds;

    public override SpellBodyShape Shape => SpellBodyShape.Stuck;

    public override float MaxLifeSeconds => float.PositiveInfinity;

    public override bool Update(float deltaTime)
    {
        if (mob.IsDead || mob.IsDying || !StuckMetal.Has(mob)) return false;
        Position = mob.Position;
        Velocity = mob.Velocity;
        _untilBleed -= deltaTime;
        if (_untilBleed > 0f) return true;
        _untilBleed += TraitEffectConfig.StickBleedSeconds;
        Cast.World.Wound(Cast, mob, 1);
        return true;
    }
}
