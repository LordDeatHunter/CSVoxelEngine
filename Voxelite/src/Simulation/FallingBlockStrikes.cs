using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation;

/// <summary>
/// The blow of a falling cube (sand, gravel) on the players and mobs it comes down on, on the authoritative side: the
/// farther it fell past <see cref="SimulationConfig.FallingBlockSafeBlocks"/>, the harder, on the players' own fall scale
/// and on a share of a mob's pool (<see cref="MobFallDamage"/>). A cube hits each body once a fall
/// (<see cref="FallingBlock.TryStrike"/>). <see cref="FallingBlockManager.Strike"/> calls it for each cube that moved.
/// Main thread only.
/// </summary>
internal sealed class FallingBlockStrikes(World world, bool serverMode)
{
    /// <summary>What a cube that fell <paramref name="dropBlocks"/> onto a player takes off their pool: 0 up to the safe
    /// height, then <see cref="PlayerHealth.HpPerHeart"/> per whole block past it.</summary>
    public static int PlayerDamage(float dropBlocks)
    {
        var blocks = (int)MathF.Floor(dropBlocks - SimulationConfig.FallingBlockSafeBlocks + 1e-3f);
        return Math.Clamp(blocks * PlayerHealth.HpPerHeart, 0, PlayerHealth.MaxHealth);
    }

    /// <summary>Hurts everyone the cube came down on in its last step.</summary>
    public void Strike(FallingBlock cube)
    {
        if (cube.DropBlocks <= SimulationConfig.FallingBlockSafeBlocks) return;
        if (serverMode)
            foreach (var player in world.ServerPlayers)
            {
                if (player.IsImmune || !HitsPlayer(cube, player, player.Position, out var damage)) continue;
                player.TakeBlow(damage, DamageSource.FallingBlock);
            }
        else if (!world.Camera.IsImmune && HitsPlayer(cube, world.Camera, world.Camera.Position, out var damage))
            world.LocalPlayer.TakeBlow(damage, DamageSource.FallingBlock);

        foreach (var mob in world.Mobs)
        {
            if (mob.IsDying || mob.IsAmbient) continue;
            var half = new Vector3(mob.BodyHalfExtent, mob.BodyHalfHeight, mob.BodyHalfExtent);
            if (!cube.TryStrike(mob, mob.Position - half, mob.Position + half, out var drop)) continue;
            var blow = MobFallDamage.Damage(drop, SimulationConfig.FallingBlockSafeBlocks, mob.MaxHealth);
            if (blow > 0) mob.TakeDamage(blow);
        }
    }

    private static bool HitsPlayer(FallingBlock cube, object player, Vector3 eye, out int damage)
    {
        damage = cube.TryStrike(player, BodyCollision.BodyMin(eye), BodyCollision.BodyMax(eye), out var drop)
            ? PlayerDamage(drop)
            : 0;
        return damage > 0;
    }
}
