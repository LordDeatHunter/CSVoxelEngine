using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Particles.Heave;
using VoxelEngine.Particles.Telegraphs;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>
/// The garden bosses' ground marks: each warns long enough, never moves once shown and hurts only who stands in it when it
/// is due; a boulder comes down inside its disc, on open floor; and a wave passes under whoever jumps it.
/// </summary>
public sealed class GardenMarkTests
{
    [Theory]
    [InlineData(OldBloom.EntityName)]
    [InlineData(AntleredOne.EntityName)]
    public void EveryBlowComesFromAMarkThatWarnedStoodStillAndCoversWhomItHits(string boss)
    {
        var fighters = new[] { GardenFightRig.FighterAt(8f, 0f), GardenFightRig.FighterAt(-4f, 11f) };
        var rig = new GardenFightRig(boss, 11, [GardenFightRig.PillarAt(11f, 9f), GardenFightRig.PillarAt(-11f, -9f)], fighters);
        var laid = new Dictionary<int, GardenMark>();
        var before = new List<GardenMark>();
        var blows = 0;
        for (var frame = 0; frame < (int)(90f / GardenFightRig.Step); frame++)
        {
            before.Clear();
            before.AddRange(rig.Boss.Marks);
            rig.Tick();
            foreach (var mark in rig.Boss.Marks)
            {
                if (!laid.TryAdd(mark.Id, mark))
                {
                    Assert.Equal(laid[mark.Id].Origin, mark.Origin);
                    continue;
                }
                // Thorns are warned of by the seed that brings them; a whip has a shorter warning than anything else
                var least = mark.Kind == GardenMarkKind.RootWhip
                    ? GardenBossConfig.WhipMinAnnounceSeconds
                    : GardenBossConfig.MinAnnounceSeconds;
                if (mark.Kind != GardenMarkKind.ThornPatch)
                    Assert.True(mark.Total - mark.Run >= least - 0.001f, $"{mark.Kind} warns too briefly");
            }
            foreach (var blow in rig.Boss.Fight!.Blows)
            {
                Assert.Contains(before, mark => mark.Covers(blow.Target.Eye)
                    && (mark.StrikesAtEnd ? mark.Left <= GardenFightRig.Step + 0.001f : mark.Left - GardenFightRig.Step < mark.Run));
                blows++;
            }
        }
        Assert.True(blows > 0, "it never hit anybody who stood still");
    }

    [Fact]
    public void EvenTheShortestWhipCanBeWalkedOutOfFromTheMiddleOfItsDisc()
    {
        const float reactionSeconds = 0.25f;
        foreach (var warning in GardenBossConfig.WhipAnnounceSeconds)
        {
            Assert.True(warning >= GardenBossConfig.WhipMinAnnounceSeconds);
            Assert.True((warning - reactionSeconds) * PlayerPhysics.BaseSpeed > GardenBossConfig.WhipRadius);
        }
    }

    [Fact]
    public void BouldersComeDownUnderTheFightersFirstApartFromEachOtherAndNeverInAPillar()
    {
        var pillars = new[] { GardenFightRig.PillarAt(6f, 6f), GardenFightRig.PillarAt(-6f, -6f) };
        var arena = new GardenArena(GardenFightRig.Center, GardenFightRig.Half, GardenFightRig.Half, (int)GardenFightRig.Center.Y + 17, pillars);
        IMobTarget[] fighters = [GardenFightRig.FighterAt(3f, -9f), GardenFightRig.FighterAt(-10f, 4f)];
        for (var seed = 0; seed < 20; seed++)
        {
            var spots = BoulderFall.Spots(arena, fighters, GardenBossConfig.BoulderMax, new Random(seed));
            for (var i = 0; i < fighters.Length; i++)
                Assert.Equal(new Vector2(fighters[i].Eye.X, fighters[i].Eye.Z), spots[i]);
            Assert.All(spots, spot => Assert.True(arena.IsOpen(spot, 0.5f)));
            for (var i = 0; i < spots.Count; i++)
            for (var j = 0; j < i; j++)
                Assert.True(Vector2.Distance(spots[i], spots[j]) >= GardenBossConfig.BoulderSpacing);
        }
    }

    [Fact]
    public void ABoulderHangsInTheCeilingFallsFasterAndFasterAndIsDownWhenItsMarkRunsOut()
    {
        var mark = GardenMark.Boulder(GardenFightRig.Center, 17f, 2f);
        Assert.Null(mark.BoulderHeight);
        var heights = Enumerable.Range(1, 40).Select(step => (mark with { Left = 1f - step * 0.025f }).BoulderHeight)
            .OfType<float>().ToArray();
        var drops = heights.Zip(heights.Skip(1), (high, low) => high - low).ToArray();
        Assert.True(drops.Length > 2);
        Assert.All(drops, drop => Assert.True(drop > 0f));
        Assert.True(drops[^1] > drops[0]);
        Assert.Equal(0f, (mark with { Left = 0f }).BoulderHeight!.Value, 3);
    }

    [Fact]
    public void AWaveHitsOnceWhoeverStandsAndPassesUnderWhoeverJumps()
    {
        var standing = GardenFightRig.FighterAt(5f, 0f);
        var jumping = GardenFightRig.FighterAt(0f, 5f, height: 1f);
        jumping.IsGrounded = false;
        var rig = new GardenFightRig(OldBloom.EntityName, 12, [], standing, jumping);
        Assert.True(rig.RunUntil(() => !rig.Boss.Dormant, 5f));

        // While it still makes its entrance nothing else is on the floor
        rig.Boss.Lay(GardenMark.Wave(GardenFightRig.Center, GardenBossConfig.ShockwaveReach, 0.2f));
        rig.Run(1.2f);
        Assert.Equal(1, standing.HitsTaken);
        Assert.Equal(0, jumping.HitsTaken);
    }

    [Fact]
    public void AVineGoesOnceRoundAndHitsEachFighterItComesOverOnce()
    {
        var fighters = Enumerable.Range(0, 4)
            .Select(i => GardenFightRig.FighterAt(8f * MathF.Cos(i * 1.5f + 0.4f), 8f * MathF.Sin(i * 1.5f + 0.4f))).ToArray();
        var rig = new GardenFightRig(OldBloom.EntityName, 13, [], fighters);
        Assert.True(rig.RunUntil(() => !rig.Boss.Dormant, 5f));
        rig.Boss.Lay(GardenMark.Vine(GardenFightRig.Center, 0f, 1.5f, 15f, 0.2f, 1.6f));
        rig.Run(2.2f);
        Assert.All(fighters, fighter => Assert.Equal(1, fighter.HitsTaken));
    }

    [Fact]
    public void AWaveStrikesExactlyWhereItsRaisedFloorStandsAndLeavesNoDecalWhileItRuns()
    {
        const float step = 1f / 60f;
        var fighters = new[] { 3f, 7f, 12f, 17f }.Select(at => GardenFightRig.FighterAt(at, 0f)).ToArray();
        var body = new GardenFightRig(OldBloom.EntityName, 16, []).Boss;
        var fight = new QuietFight(body, body.Arena!.Value);
        fight.Update(step, fighters);
        body.Lay(GardenMark.Wave(GardenFightRig.Center, GardenBossConfig.ShockwaveReach, 0.2f));

        var decals = new List<GroundMark>();
        var struck = new List<IMobTarget>();
        var ran = 0f;
        while (body.Marks.Count > 0)
        {
            if (body.Marks[0].IsRunning) body.Marks[0].AddGround(decals, default, default);
            fight.Update(step, fighters);
            if (body.Marks.Count == 0) break;
            var crest = body.Marks[0].WaveRadius;
            if (body.Marks[0].IsRunning) ran += step;
            Assert.Equal(ran * GardenBossConfig.ShockwaveSpeed, crest, GardenBossConfig.ShockwaveSpeed * step * 1.5f);
            foreach (var blow in fight.Blows)
            {
                var distance = Vector3.Distance(blow.Target.Eye, GardenFightRig.Center with { Y = blow.Target.Eye.Y });
                Assert.True(GroundWave.LiftAt(distance, crest) > 0f, $"struck at {distance} with the crest at {crest}");
                struck.Add(blow.Target);
            }
        }
        // Each once, the nearest first
        Assert.Equal<IMobTarget>(fighters, struck);
        Assert.Empty(decals);
    }

    [Fact]
    public void RightBeforeAWaveStartsARingRunsFromItsMiddleOutToExactlyItsReach()
    {
        const float step = 1f / 60f;
        const float lead = GardenBossConfig.ShockwaveWarnSeconds + 0.5f;
        var wave = GardenMark.Wave(GardenFightRig.Center, 15f, lead);
        var rings = new List<GroundMark>();
        for (var clock = 0f; clock < lead - step * 0.5f; clock += step)
        {
            var before = rings.Count;
            wave.After(clock).AddGround(rings, default, default);
            // Nothing long before it, then one ring all the way to its start
            var due = clock > lead - GardenBossConfig.ShockwaveWarnSeconds + step;
            if (due) Assert.Equal(before + 1, rings.Count);
            else if (clock < lead - GardenBossConfig.ShockwaveWarnSeconds - step) Assert.Empty(rings);
        }
        Assert.All(rings, ring => Assert.Equal(wave.Origin, ring.Origin));
        for (var i = 1; i < rings.Count; i++) Assert.True(rings[i].Outer >= rings[i - 1].Outer, "it shrank");
        Assert.True(rings[0].Inner == 0f && rings[0].Outer < 2f, "it does not start in the middle");
        Assert.Equal(wave.Outer, rings[^1].Outer, 0.01f);
        Assert.True(rings[^1].Inner > wave.Outer * 0.8f, "the last one is a disc, not a ring");
    }

    [Fact]
    public void AWaveOverASectorIsWarnedOfAcrossThatSectorAloneFromItsStartToItsReach()
    {
        const float step = 1f / 60f, lead = GardenBossConfig.ShockwaveWarnSeconds;
        var wave = GardenMark.Wave(GardenFightRig.Center, 2.3f, 0.9f, 2f, 14f, lead);
        var arcs = new List<GroundMark>();
        for (var clock = step; clock < lead; clock += step) wave.After(clock).AddGround(arcs, default, default);
        Assert.NotEmpty(arcs);
        Assert.Equal(wave.Inner, arcs[0].Inner);
        Assert.Equal(wave.Outer, arcs[^1].Outer, 0.3f);
        for (var angle = 0f; angle < MathF.Tau; angle += 0.05f)
        for (var radius = 0.5f; radius < 17f; radius += 0.5f)
        {
            var at = wave.Origin + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * radius;
            if (arcs.Any(arc => arc.Covers(at))) Assert.True(wave.Covers(at), $"{radius} blocks out at {angle}");
        }
        Assert.Equal(wave.Inner, wave.WaveRadius);
        Assert.Equal(wave.Outer, (wave with { Left = 0f }).WaveRadius, 0.001f);
    }

    // A fight that lays nothing by itself: the test lays its marks
    private sealed class QuietFight(GardenBoss body, GardenArena arena) : GardenFight(body, arena)
    {
        protected override void Begin()
        {
        }

        protected override void Advance(float deltaTime)
        {
        }
    }

    [Theory]
    [InlineData(0, 2.2f)]
    [InlineData(0, 8f)]
    [InlineData(1, 2.2f)]
    [InlineData(1, 11f)]
    [InlineData(2, 2.2f)]
    [InlineData(2, 15f)]
    public void AJumpClearsEachArmOfASweepAndWhoeverStandsIsHitByOneAtATime(int deadHearts, float radius)
    {
        const float step = 1f / 60f;
        var standing = GardenFightRig.FighterAt(-radius, 0f);
        var jumper = GardenFightRig.FighterAt(radius, 0f);
        var ground = jumper.Eye;
        var body = new GardenFightRig(OldBloom.EntityName, 14, []).Boss;
        var arena = body.Arena!.Value;
        var fight = new QuietFight(body, arena);
        // Its first frame only wakes it, whole and with a clear floor
        fight.Update(step, [standing, jumper]);
        var arms = BloomFight.ArmsAt(deadHearts);
        for (var arm = 0; arm < arms; arm++) body.Lay(BloomFight.ArmOf(arena.Floor, MathF.PI * 0.5f, deadHearts, arm));

        // One jump of a plain player, started so that its middle is when the arm comes by
        const float airSeconds = 2f * PlayerPhysics.JumpSpeed / PlayerPhysics.Gravity;
        var aloft = -1f;
        var jumps = 0;
        var struck = new List<float>();
        for (var clock = 0f; body.Marks.Count > 0; clock += step)
        {
            if (aloft < 0f && body.Marks.Any(mark => SecondsUntil(mark, 0f, radius) <= airSeconds * 0.5f))
            {
                aloft = 0f;
                jumps++;
            }
            else if (aloft >= 0f && (aloft += step) >= airSeconds) aloft = -1f;
            jumper.IsGrounded = aloft < 0f;
            var height = aloft < 0f ? 0f : PlayerPhysics.JumpSpeed * aloft - PlayerPhysics.Gravity * aloft * aloft * 0.5f;
            jumper.Eye = ground + new Vector3(0f, height, 0f);

            fight.Update(step, [standing, jumper]);
            Assert.DoesNotContain(fight.Blows, blow => ReferenceEquals(blow.Target, jumper));
            if (fight.Blows.Count > 0) struck.Add(clock);
        }
        Assert.Equal(arms, jumps);
        Assert.Equal(arms, struck.Count);
        for (var i = 1; i < struck.Count; i++) Assert.True(struck[i] - struck[i - 1] > airSeconds, "two arms in one jump's time");
    }

    // How long until a sweeping arm comes over a spot, forever for one that will not any more
    private static float SecondsUntil(in GardenMark arm, float angle, float radius)
    {
        var ahead = (angle - arm.VineAngle(radius)) % MathF.Tau;
        var turning = (ahead < 0f ? ahead + MathF.Tau : ahead) / MathF.Tau * arm.Run;
        var running = MathF.Min(arm.Left, arm.Run);
        return turning > running ? float.PositiveInfinity : turning + arm.Left - running;
    }

    [Fact]
    public void EveryArmIsPosedWithItsOwnPartsFromItsRootToItsTip()
    {
        var bloom = (OldBloom)new GardenFightRig(OldBloom.EntityName, 15, []).Boss;
        const int pace = GardenBossConfig.Hearts - 1;
        for (var arm = 0; arm < BloomFight.ArmsAt(pace); arm++)
            bloom.Lay(BloomFight.ArmOf(bloom.Feet, 0f, pace, arm) with { Left = 1f });
        var skeleton = new RigSkeleton(PlayerRig.FromBbmodel(bloom.Type.Model));
        var parts = new Matrix4x4[skeleton.Names.Length];
        bloom.PosePartsAt(skeleton, Matrix4x4.Identity, parts);

        var links = Enumerable.Range(1, bloom.Marks.Sum(mark => mark.VineLinks))
            .Select(n => parts[skeleton.IndexOf($"{GardenProps.Vine}_{n}")]).ToArray();
        Assert.All(links, link => Assert.True(link.GetDeterminant() > 0f, "a link is missing"));
        Assert.Equal(links.Length, links.Select(link => link.Translation).Distinct().Count());
    }
}
