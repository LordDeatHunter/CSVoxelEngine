using System;
using System.Numerics;
using VoxelEngine.Particles;
using Xunit;

namespace VoxelEngine.Tests.Particles;

/// <summary>
/// The cloud boots' air jump poof (<see cref="FireParticleKind.Cloud"/>): a flat ring flung out from the feet that
/// the drag brakes to a stop, each puff shrinking away within its brief life.
/// </summary>
public sealed class AirJumpPoofTests
{
    private const float Dt = 1f / 60f;

    [Fact]
    public void TheRingSpreadsOutFlatStopsShortAndShrinksAway()
    {
        var fire = new FireParticleSystem();
        var feet = new Vector3(10f, 70f, -4f);
        fire.Puff(feet, JuiceConfig.AirJumpPoofCount, JuiceConfig.AirJumpPoofSpread, FireParticleKind.Cloud,
            new Random(7));
        var none = Array.Empty<Vector3>();

        // Each puff flies out to the side far more than up or down: a ring, not a column
        var spawned = new Vector3[fire.Particles.Count];
        for (var i = 0; i < spawned.Length; i++) spawned[i] = fire.Particles[i].Position;
        for (var i = 0; i < 6; i++) fire.Update(Dt, none, feet, new Random(1));
        for (var i = 0; i < spawned.Length; i++)
        {
            var flown = fire.Particles[i].Position - spawned[i];
            var across = new Vector2(flown.X, flown.Z).Length();
            Assert.True(across > 5f * MathF.Abs(flown.Y), $"puff flew {flown}, off the ring");
        }

        // The drag brakes it: however long it flew, no puff passes the distance its top speed would brake to
        var reach = JuiceConfig.AirJumpPoofMaxSpeed / JuiceConfig.AirJumpPoofDrag + JuiceConfig.AirJumpPoofSpread;
        var shrinking = new float[fire.Particles.Count];
        for (var i = 0; i < shrinking.Length; i++) shrinking[i] = fire.Particles[i].Size;
        for (var i = 0; i < 12; i++) fire.Update(Dt, none, feet, new Random(1));
        for (var i = 0; i < fire.Particles.Count; i++)
        {
            var offset = fire.Particles[i].Position - feet;
            Assert.True(new Vector2(offset.X, offset.Z).Length() <= reach, $"puff flew to {offset}");
            Assert.True(fire.Particles[i].Size < shrinking[i], "a puff grew instead of shrinking");
        }

        // Gone well within a second: a burst, not a lingering cloud
        for (var t = 0f; t < 2f * JuiceConfig.AirJumpPoofLifetime; t += Dt) fire.Update(Dt, none, feet, new Random(1));
        Assert.Empty(fire.Particles);
    }
}
