using System;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>The block of ice around an encased mob, only seen: it stays on the mob for as long as the hold lasts and
/// breaks with the cast's landing when it ends or the mob dies.</summary>
internal sealed class IceBody(FormCast cast, Mob mob, float seconds)
    : SpellBody(cast, mob.Position, mob.Velocity, MathF.Max(mob.BodyHalfExtent, mob.BodyHalfHeight) + 0.2f)
{
    public override SpellBodyShape Shape => SpellBodyShape.Ice;

    public override float MaxLifeSeconds => seconds + 1f;

    public override bool Update(float deltaTime)
    {
        Position = mob.Position;
        Velocity = mob.Velocity;
        if (Age < seconds && !mob.IsDead && !mob.IsDying) return true;
        Cast.World.Impact(Cast, Position, Radius * 2f);
        return false;
    }
}
