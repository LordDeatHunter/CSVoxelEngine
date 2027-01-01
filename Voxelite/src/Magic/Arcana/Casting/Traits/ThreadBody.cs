using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>The thread of life a leech draws: only seen, it flies from the mob to the caster's chest, wherever the
/// caster has moved to, and is over when it arrives.</summary>
internal sealed class ThreadBody(FormCast cast, Vector3 from) : SpellBody(cast, from, Vector3.Zero, 0.12f)
{
    public override SpellBodyShape Shape => SpellBodyShape.Thread;

    public override bool Update(float deltaTime)
    {
        var chest = Cast.Caster.Eye - Vector3.UnitY * 0.45f;
        var way = chest - Position;
        var distance = way.Length();
        var step = TraitEffectConfig.ThreadSpeed * MathF.Max(0f, deltaTime);
        if (distance <= MathF.Max(step, 0.3f)) return false;
        Velocity = way / distance * TraitEffectConfig.ThreadSpeed;
        Position += Velocity * deltaTime;
        return true;
    }
}
