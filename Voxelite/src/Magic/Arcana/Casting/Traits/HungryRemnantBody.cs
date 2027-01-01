using System;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// What is left of a devouring spell that ate nothing: a small maw in the spell's strip that flies home through
/// anything at <see cref="FieldTraitsConfig.DevourReturnSpeed"/> and bites its caster for
/// <see cref="FieldTraitsConfig.DevourStarvedShare"/> of the spell's damage, or gives up after a few seconds.
/// </summary>
internal sealed class HungryRemnantBody(FormCast cast, Vector3 at)
    : SpellBody(cast, at, Vector3.UnitY * FieldTraitsConfig.DevourReturnSpeed, 0.25f)
{
    public override SpellBodyShape Shape => SpellBodyShape.Maw;

    public override bool Update(float deltaTime)
    {
        if (Age > 4f) return false;
        var to = Cast.Caster.Eye - Vector3.UnitY * 0.5f - Position;
        if (to.LengthSquared() < 0.8f)
        {
            Cast.World.HurtCaster(Cast, Math.Max(1, (int)MathF.Round(Cast.Damage * FieldTraitsConfig.DevourStarvedShare)), Position);
            Cast.World.Impact(Cast, Position, 0.8f);
            return false;
        }
        Velocity = Seeking.Turn(Velocity, to, 7f * deltaTime) * FieldTraitsConfig.DevourReturnSpeed;
        Position += Velocity * deltaTime;
        return true;
    }
}
