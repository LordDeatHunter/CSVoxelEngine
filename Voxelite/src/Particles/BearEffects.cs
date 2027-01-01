using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Juice;

namespace VoxelEngine.Particles;

/// <summary>
/// What a bear's slam throws up (<see cref="Bear.TryTakeSlamLanded"/>): chips of the ground it struck and a jolt of a camera
/// near it. Played from what the body itself reports, so the authoritative world and a client's mirror show the same with
/// nothing sent; its sounds are its entity file's <c>voice</c>. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class BearEffects(World world, BlockDebrisSystem debris, ChunkManager chunks)
{
    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(Vector3 eye)
    {
        foreach (var animal in world.Populations.Wildlife)
        {
            if (animal is not Bear bear || !bear.TryTakeSlamLanded(out var at)) continue;
            var distance = Vector3.Distance(at, eye);
            if (distance > BearConfig.EffectRangeBlocks) continue;
            GroundDust.Burst(at, BearConfig.SlamDustCount, BearConfig.SlamDustSpeed, chunks, debris);
            world.Camera.AddShake(ShakeFalloff.Trauma(BearConfig.SlamShakeStrength, BearConfig.SlamShakeNearBlocks,
                BearConfig.SlamShakeRangeBlocks, distance));
        }
    }
}
