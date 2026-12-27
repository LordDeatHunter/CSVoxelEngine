using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using Xunit;

namespace VoxelEngine.Tests.Entities.Sandworms;

/// <summary>
/// The stand, a player's time to hurt the worm: it always comes, in both phases, out of the sand beside its target and not
/// under it, with its body open to every blow, a touch that does nothing, more than one attack, and an end.
/// </summary>
public sealed class SandwormStandTests
{
    public SandwormStandTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const float Ground = 64f;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStandAlwaysComesOpenToBlowsAndEnds(bool enraged)
    {
        var random = new Random(11);
        var worm = new Sandworm(EntityRegistry.Require(Sandworm.EntityName), new Vector3(0f, 59f, 0f), 0f, random.NextSingle);
        worm.Brain.SkipThump();
        worm.Brain.CanCall = true;
        worm.Brain.Enraged = enraged;
        var rounds = new List<List<SandwormPhase>>();
        var before = worm.Phase;
        var hunted = 0f;
        var stood = 0f;
        for (var time = 0f; time < 240f; time += Dt)
        {
            var target = new Vector3(MathF.Cos(time * 0.4f) * 6f, Ground + 1.6f, MathF.Sin(time * 0.4f) * 6f);
            worm.Update(Dt, target, (_, _) => (Ground, true));
            var phase = worm.Phase;
            var stands = SandwormColumn.Holds(phase);
            (hunted, stood) = stands ? (0f, stood + Dt) : (hunted + Dt, 0f);
            Assert.True(hunted < SandwormStandConfig.EverySeconds + 12f, $"no stand for {hunted:0} s at {time:0} s");
            Assert.True(stood < 25f, $"it stood for {stood:0} s, in {phase}");
            if (stands)
            {
                Assert.Equal(SandwormContact.None, worm.Brain.Contact);
                if (worm.IsOpen) Assert.All(Enumerable.Range(0, worm.Chain.Count), i => Assert.True(worm.ScaleBlow(100, target, worm.Chain[i]) > 100));
                if (phase == SandwormPhase.Rise && before != phase)
                {
                    rounds.Add([]);
                    var off = new Vector2(worm.SurfacePoint.X - target.X, worm.SurfacePoint.Z - target.Z).Length();
                    Assert.True(off > 3f, $"it rose {off:0.0} blocks from its target");
                }
                if (phase != before && phase is SandwormPhase.Spew or SandwormPhase.Lob or SandwormPhase.Brood or SandwormPhase.Bow)
                    rounds[^1].Add(phase);
            }
            before = phase;
        }
        Assert.True(rounds.Count >= 4, $"only {rounds.Count} stands");
        Assert.All(rounds.SkipLast(1), round => Assert.True(round.Count >= 2, "a stand with less than two attacks"));
        Assert.All(rounds.Zip(rounds.Skip(1)), pair => Assert.False(pair.First.SequenceEqual(pair.Second), "the same stand twice"));
    }
}
