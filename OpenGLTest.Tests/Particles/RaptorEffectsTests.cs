using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Particles;
using Xunit;

namespace VoxelEngine.Tests.Particles;

/// <summary>
/// The tell of a galeraptor's boulder (<see cref="RaptorEffects"/>), read from no more than a client's mirror knows: the rock
/// crumbles while it is aimed, from under the talons it hangs in, and at no other time.
/// </summary>
public sealed class RaptorEffectsTests
{
    public RaptorEffectsTests() => TestContent.EnsureLoaded();

    [Fact]
    public void TheRockCrumblesExactlyWhileItIsAimed()
    {
        var mirror = new Galeraptor(EntityRegistry.Require(Galeraptor.EntityName), new Vector3(8f, 12f, 8f), spawnIn: false);
        foreach (var phase in Enum.GetValues<RaptorPhase>())
        {
            mirror.MirrorPhase((ushort)phase);
            var debris = new BlockDebrisSystem();
            new RaptorEffects(debris).Update(1f, [mirror], mirror.Position - new Vector3(0f, 6f, 0f));
            Assert.Equal(phase == RaptorPhase.BoulderAim, debris.Debris.Count > 0);
            Assert.All(debris.Debris, crumb => Assert.True(crumb.Position.Y < mirror.RockPoint.Y, "a crumb left the top of the rock"));
        }
    }
}
