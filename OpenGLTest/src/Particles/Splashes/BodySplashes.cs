using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Networking.Client;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Explosives;

namespace VoxelEngine.Particles.Splashes;

/// <summary>
/// Follows every body one side sees across the surface of a fluid (<see cref="WaterSplash.Track"/>): the local player by its
/// swim state, and the other players, mobs, drops, projectiles, falling cubes and primed blocks by their lowest point. Water
/// throws droplets, a ripple and a sound at every crossing, and any fluid a standing splash (<see cref="FluidSplashSystem"/>)
/// off a body that falls in. A client's bodies are mirrors that keep their trackers across snapshots, so nothing of this is on
/// the wire. Cosmetic: never on a headless server. Main thread only.
/// </summary>
internal sealed class BodySplashes(World world, ChunkManager chunks, BlockDebrisSystem debris, RippleSystem ripples,
    DropManager drops, FallingBlockManager falling, ExplosionManager explosions, List<Mob> mobs,
    List<ThrownProjectile> projectiles)
{
    // The local player's memory (its swim state, Camera.IsInWater)
    private readonly WaterSplashTracker _player = new();

    /// <summary>The splashes standing on the surfaces right now.</summary>
    public FluidSplashSystem Standing { get; } = new();

    /// <summary>One frame of every body; the same walk over the mobs advances what only the eye sees of each
    /// (<see cref="Mob.AnimateCosmetics"/>).</summary>
    public void Update(float deltaTime)
    {
        var camera = world.Camera;
        Standing.Update(deltaTime, camera.RenderEye);

        var eyeHeight = new Vector3(0f, Camera.EyeHeight, 0f);
        var feet = camera.Position - eyeHeight;
        Follow(_player, feet, feet, 1f, deltaTime, camera.IsInWater);
        foreach (var other in world.Others.Players)
            Follow(other.Splash, other.Eye - eyeHeight, other.Eye - eyeHeight, 1f, deltaTime);
        foreach (var mob in mobs)
        {
            Follow(mob.Splash, mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f), mob.Position,
                mob.BodyHalfExtent / PlayerPhysics.PlayerRadius, deltaTime);
            mob.AnimateCosmetics(deltaTime, chunks);
        }
        foreach (var drop in drops.Drops)
            if (!drop.IsAttracted)
                Follow(drop.Splash, drop.Position - new Vector3(0f, ItemDrop.Size * 0.5f, 0f), drop.Position,
                    JuiceConfig.WaterSplashSmallScale, deltaTime);
        foreach (var projectile in projectiles)
            Follow(projectile.Splash, projectile.Position, projectile.Position, JuiceConfig.WaterSplashSmallScale, deltaTime);
        foreach (var cube in falling.Falling)
            Follow(cube.Splash, cube.Position - new Vector3(0f, FallingBlock.HalfExtent, 0f), cube.Position,
                JuiceConfig.WaterSplashCubeScale, deltaTime);
        foreach (var primed in explosions.Primed)
            Follow(primed.Splash, primed.Position - new Vector3(0f, PrimedBlock.HalfExtent, 0f), primed.Position,
                JuiceConfig.WaterSplashCubeScale, deltaTime);
    }

    // A crossing hard enough to throw droplets is heard: a splash for a body going in, water streaming off one coming
    // out, a plop for something small either way; a fluid that is no water has its own (flow.sounds). Like the droplets, each side makes its own from the bodies it sees
    private void Follow(WaterSplashTracker tracker, Vector3 bottom, Vector3 at, float scale, float deltaTime, bool? inWater = null)
    {
        var droplets = WaterSplash.Track(tracker, bottom, deltaTime, scale, chunks, debris, inWater, ripples: ripples,
            standing: Standing);
        if (droplets > 0)
            world.Sounds.PlayAt(SfxLibrary.SplashGroupFor(scale, tracker.InWater), at);
        else if (tracker.Crossed != 0 && BlockType.ById[tracker.Crossed]?.FluidSounds is { } fluid
                 && (tracker.InWater ? fluid.Enter : fluid.Exit) is { } group)
            world.Sounds.PlayAt(group, at, volume: MathUtils.Clamp01(scale), pitch: scale < AudioConfig.SplashMinScale ? 1.4f : 1f);
    }
}
