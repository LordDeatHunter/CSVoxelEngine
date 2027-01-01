using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Juice;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Explosives;

/// <summary>
/// What a <see cref="Blast"/> does to the bodies in its reach, on the authoritative side: damage by how near the closest
/// point of the body is to the center (<see cref="Blast.DamageAt"/>) and a shove away from it
/// (<see cref="BlastImpulse"/>). It spares no player for having thrown it; a creative, flying or dead one is immune, a
/// dodge slips it whole, and a tamed animal is only shoved (<see cref="Interaction.MobStrikes.Blast"/>). Main thread only.
/// </summary>
internal sealed class BlastHarm(World world, bool serverMode)
{
    /// <summary>Every blast this frame hurts and shoves the players and mobs in range, and is shown (a server sends it on).</summary>
    internal void StrikeAll(IReadOnlyList<Blast> blasts)
    {
        foreach (var blast in blasts)
        {
            world.ExplosiveEffects.Show(blast);
            Strike(blast);
            world.Populations.MakeNoise(blast.Center, TRexConfig.BlastNoiseBlocks * MathF.Max(1f, blast.Size));
        }
    }

    /// <summary>Hurts and shoves everyone in reach of <paramref name="blast"/>.</summary>
    private void Strike(in Blast blast)
    {
        if (serverMode)
            foreach (var player in world.ServerPlayers)
            {
                if (Shove(blast, player, damage: 0) is var damage and > 0)
                    player.TakeBlow(damage, DamageSource.Explosion);
            }
        else if (Shove(blast, world.Camera, damage: 1) is var damage and > 0)
            world.LocalPlayer.TakeBlow(damage, DamageSource.Explosion);

        foreach (var mob in world.Mobs)
        {
            if (mob.IsDying) continue;
            var damage = blast.DamageAt(DistanceTo(mob, blast));
            if (damage > 0) world.Strikes.Blast(mob, damage, blast.Center, blast.Owner);
            var impulse = BlastImpulse.At(blast.Center, mob.Position, blast.Radius);
            var push = mob.Flies ? impulse : impulse with { Y = 0f };
            if (!mob.IsDying && push.LengthSquared() > 1e-6f) mob.Shove(push, push.Length());
        }
    }

    // One player's share: the shove, aimed at the body's middle rather than its eye, and the damage the caller bills for
    // it, 0 when the blow did not land. damage is what the hit itself is told (a camera turns its damage arc on any)
    private static int Shove(in Blast blast, IMobTarget target, int damage)
    {
        if (target.IsImmune) return 0;
        var min = BodyCollision.BodyMin(target.Eye);
        var max = BodyCollision.BodyMax(target.Eye);
        var billed = blast.DamageAt(Vector3.Distance(blast.Center, Vector3.Clamp(blast.Center, min, max)));
        if (billed <= 0) return 0;
        var impulse = BlastImpulse.At(blast.Center, (min + max) * 0.5f, blast.Radius);
        var sideways = impulse with { Y = 0f };
        return target.TakeHit(damage, HitKind.Area, sideways, sideways.Length(), MathF.Max(0f, impulse.Y)) ? billed : 0;
    }

    // How far the center is from the nearest point of the mob: of its body box, or for a longer body than that (a
    // sandworm's, a centipede's), the smallest box about the center that touches it
    private static float DistanceTo(Mob mob, in Blast blast)
    {
        var half = new Vector3(mob.BodyHalfExtent, mob.BodyHalfHeight, mob.BodyHalfExtent);
        var nearest = Vector3.Distance(blast.Center, Vector3.Clamp(blast.Center, mob.Position - half, mob.Position + half));
        for (var reach = 0.5f; reach < MathF.Min(nearest, blast.Radius); reach += 0.5f)
            if (mob.OverlapsBox(blast.Center, reach)) return reach;
        return nearest;
    }
}
