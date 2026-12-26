using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Sandworms;

/// <summary>
/// A swing lands on whatever of the worm is drawn: through a whole fight, rearing, arching, sliding and diving, a player who
/// looks at a segment within reach strikes the worm, and on a server also where the body stood when the player saw it.
/// </summary>
public sealed class SandwormSwingTests
{
    private const int Top = 64;
    private const float Surface = Top + 1f;
    private const float Dt = 1f / 60f;
    private const float Reach = 3.5f;

    private static readonly Lazy<ChunkManager> Desert = new(() =>
    {
        var sand = ContentRegistry.RequireBlock("sand").Id;
        return FlatMap.Build(new FlatWorldSource(-5, 5, -5, 5, Top, sand, Biome.Desert, 0.8f, 0.1f), Top, sand);
    });

    public SandwormSwingTests() => TestContent.EnsureLoaded();

    // A hunt after a target standing near the middle of the map, so the body stays over loaded sand
    private static SandwormManager Hunt(bool serves, out Sandworm worm, out List<IMobTarget> targets)
    {
        var manager = new SandwormManager(EntityRegistry.Require(Sandworm.EntityName)) { ServesClients = serves };
        worm = manager.Spawn(new Vector3(12f, Surface - SandwormConfig.BurrowDepthBlocks, 0f))!;
        worm.Brain.SkipThump();
        targets = [new StubTarget(StubTarget.EyeAt(new Vector3(0f, Surface, 0f)))];
        return manager;
    }

    // Whether a player beside a point, looking right at it, strikes the worm; side is which side of the body it stands on
    private static bool Strikes(Sandworm worm, Vector3 at, Vector3 along, float side, out SwingTarget struck)
    {
        var across = new Vector3(-along.Z, 0f, along.X);
        across = across.LengthSquared() < 1e-4f ? Vector3.UnitX : Vector3.Normalize(across);
        // A point barely out of the sand is looked at just over it
        at.Y = MathF.Max(at.Y, Surface + 0.2f);
        var eye = at + across * side * Reach;
        eye.Y = MathF.Max(Surface + Camera.EyeHeight, at.Y);
        var targets = new List<SwingTarget>();
        Combat.GatherTargets([worm], eye, Vector3.Normalize(at - eye), cone: true, Combat.PunchReach, Desert.Value, targets);
        struck = targets.Count > 0 ? targets[0] : default;
        return targets.Count > 0;
    }

    [Fact]
    public void ASwingAtAnySegmentThatIsDrawnLandsInEveryPoseOfAFight()
    {
        var manager = Hunt(serves: false, out var worm, out var targets);
        var drops = new DropManager();
        var posesSeen = new HashSet<SandwormPhase>();
        var frame = 0;
        for (var t = 0f; t < 40f; t += Dt)
        {
            manager.Update(Dt, Desert.Value, drops, targets);
            if (frame++ % 9 != 0) continue;
            for (var i = 0; i < worm.Chain.Count; i++)
            {
                if (!worm.IsVisible(i)) continue;
                posesSeen.Add(worm.Phase);
                foreach (var side in (float[])[-1f, 1f])
                    Assert.True(Strikes(worm, worm.Chain[i], SandwormPose.Direction(worm.Chain, i), side, out _),
                        $"segment {i} at {worm.Chain[i]} was missed in {worm.Phase} at {t:0.0} s");
            }
        }
        Assert.Contains(SandwormPhase.Breach, posesSeen);
        Assert.Contains(SandwormPhase.Air, posesSeen);
    }

    [Fact]
    public void ASwingAtTheOpenLipsStrikesTheHeadThoughItsCenterIsFartherOff()
    {
        var worm = InOpenAir();
        var ahead = SandwormPose.Direction(worm.Chain, 0);
        // Right in front of the lips, looking down the throat
        var lips = worm.Chain[0] + ahead * SandwormConfig.HeadReachBlocks;
        var eye = lips + ahead * 5f;
        var targets = new List<SwingTarget>();
        Combat.GatherTargets([worm], eye, -ahead, cone: true, Combat.PunchReach, Desert.Value, targets);
        var struck = Assert.Single(targets);
        Assert.Equal(worm.Chain[0], worm.PartAt(struck.At));
        Assert.Equal(100, worm.ScaleBlow(100, eye, struck.At));
    }

    [Fact]
    public void TheSegmentLookedAtTakesTheBlowNotTheOneNearestToTheEye()
    {
        var worm = InOpenAir();
        var along = SandwormPose.Direction(worm.Chain, 1);
        var across = Vector3.Normalize(new Vector3(-along.Z, 0f, along.X));
        // Beside the first plates, looking along the body at the head
        var eye = worm.Chain[1] + across * 3f;
        var targets = new List<SwingTarget>();
        var look = Vector3.Normalize(worm.Chain[0] + SandwormPose.Direction(worm.Chain, 0) - eye);
        Combat.GatherTargets([worm], eye, look, cone: true, Combat.PunchReach, Desert.Value, targets);
        var struck = Assert.Single(targets);
        Assert.Equal(100, worm.ScaleBlow(100, eye, struck.At));
        Assert.Equal(0, worm.StruckSegment);
        // The same swing judged by the eye alone would have rung off the plates
        Assert.True(worm.ScaleDamage(100, eye) < 100);
    }

    [Fact]
    public void OnAServerASwingLandsWhereThePlayerSawTheBodyAMomentAgo()
    {
        var manager = Hunt(serves: true, out var worm, out var targets);
        var drops = new DropManager();
        var late = (int)(SandwormConfig.TrailSeconds * 0.6f / Dt);
        var seen = new Queue<List<(int Segment, Vector3 At, Vector3 Along)>>();
        var judged = 0;
        for (var t = 0f; t < 30f; t += Dt)
        {
            manager.Update(Dt, Desert.Value, drops, targets);
            var pose = new List<(int, Vector3, Vector3)>();
            for (var i = 0; i < worm.Chain.Count; i++)
                if (worm.IsVisible(i)) pose.Add((i, worm.Chain[i], SandwormPose.Direction(worm.Chain, i)));
            seen.Enqueue(pose);
            if (seen.Count <= late) continue;
            foreach (var (segment, at, along) in seen.Dequeue())
            {
                judged++;
                Assert.True(Strikes(worm, at, along, 1f, out _),
                    $"segment {segment}, seen at {at}, was missed in {worm.Phase} at {t:0.0} s");
            }
        }
        Assert.True(judged > 0);
    }

    [Fact]
    public void AClientsCopyFlinchesWhereTheServersWormWasStruck()
    {
        var server = InOpenAir();
        var mirror = new Sandworm(server.Type, server.Position);
        mirror.MarkMirror();
        mirror.MirrorBlow(server.PackBlow(), fresh: true);
        Assert.True(mirror.SinceStruck > 1f);

        var plate = server.Chain.Count / 2;
        server.ScaleBlow(10, server.Position, server.Chain[plate]);
        mirror.MirrorBlow(server.PackBlow());
        Assert.Equal(plate, mirror.StruckSegment);
        Assert.Equal(0f, mirror.SinceStruck);
        Assert.NotNull(mirror.LastDeflect);

        // The same state heard again is no new blow
        mirror.AnimateMirror(0.5f);
        mirror.MirrorBlow(server.PackBlow());
        Assert.True(mirror.SinceStruck > 0f);
    }

    // A whole worm laid straight in open air, high over the sand
    private static Sandworm InOpenAir()
    {
        var worm = new Sandworm(EntityRegistry.Require(Sandworm.EntityName), new Vector3(0.5f, 200f, 0.5f));
        worm.Update(0.001f, null, (_, _) => (Surface, true));
        return worm;
    }
}
