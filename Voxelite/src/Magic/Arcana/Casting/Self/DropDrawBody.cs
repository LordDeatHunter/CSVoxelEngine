using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// Void or pull cast on yourself: for its seconds the item drops within <see cref="SelfCastConfig.DrawReach"/> of the
/// target drift to its feet, where the pickup takes them. Drawn as a small singularity in the spell's strip that rides
/// at the target's waist.
/// </summary>
internal sealed class DropDrawBody(SelfCast self, float seconds) : SpellBody(self.Form, self.Feet + Vector3.UnitY * 0.8f,
    Vector3.Zero, 0.3f)
{
    public override SpellBodyShape Shape => SpellBodyShape.Singularity;

    public override float MaxLifeSeconds => seconds + 0.5f;

    public override bool Update(float deltaTime)
    {
        Position = self.Feet + Vector3.UnitY * 0.8f;
        var drops = Cast.World.Drops;
        const float reach = SelfCastConfig.DrawReach;
        for (var i = 0; i < drops.Count; i++)
        {
            var to = self.Feet + Vector3.UnitY * 0.3f - drops[i].Position;
            if (to.LengthSquared() > reach * reach || to.LengthSquared() < 0.04f) continue;
            var pull = Vector3.Normalize(to) + Vector3.UnitY * SelfCastConfig.DrawLift;
            drops[i].Push(Vector3.Normalize(pull) * (SelfCastConfig.DrawSpeed * deltaTime));
        }
        return Age < MathF.Max(0.2f, seconds);
    }
}
