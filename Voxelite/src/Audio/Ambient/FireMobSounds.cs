using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Particles;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// The sounds of the Charred province's mobs that no clip of theirs times: a scorchback's ball rolling, louder and higher the
/// faster it goes, the crack of its lunge against the ground, a wall or a body, and a fire wisp's bolt bursting where it ends.
/// Read off the bodies and projectiles each side shows, so nothing is sent. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class FireMobSounds(World world)
{
    private readonly ProjectileEnds _bolts = new(ContentRegistry.RequireItem(FireWisp.BoltItemName).Id, world.Projectiles);
    // The lunging balls' velocities a frame ago
    private Dictionary<Scorchback, Vector3> _lunging = [];
    private Dictionary<Scorchback, Vector3> _spare = [];

    /// <summary>One frame of them all.</summary>
    internal void Tick()
    {
        _spare.Clear();
        foreach (var animal in world.Populations.Wildlife)
            if (animal is Scorchback { IsDying: false, IsBall: true } ball) Roll(ball);
        (_lunging, _spare) = (_spare, _lunging);
        foreach (var bolt in _bolts.Take()) world.Sounds.PlayAt(SfxLibrary.FireboltImpactGroup, bolt.Position);
    }

    private void Roll(Scorchback ball)
    {
        var velocity = ball.Velocity;
        var share = MathUtils.Clamp01(new Vector2(velocity.X, velocity.Z).Length() / WildlifeConfig.ScorchbackRollSpeed);
        if (ball.State == Scorchback.Stance.Launched)
        {
            _spare[ball] = velocity;
            // Only a blow turns it this sharply in a frame; gravity alone never does
            if (_lunging.TryGetValue(ball, out var before)
                && Vector3.Distance(before, velocity) >= AudioConfig.ScorchbackImpactSpeed)
                world.Sounds.PlayAt(SfxLibrary.ScorchbackImpactGroup, ball.Position);
            return;
        }
        if (share < AudioConfig.ScorchbackRollMinShare) return;
        world.Sounds.Hold(SfxLibrary.ScorchbackRollGroup, ball.Position, share, AudioConfig.ScorchbackRollRangeBlocks,
            MathUtils.Lerp(AudioConfig.ScorchbackRollSlowPitch, 1.1f, share));
    }
}
