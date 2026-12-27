using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.RandomTicks;
using VoxelEngine.Simulation.SkyFauna;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife.Sky;

/// <summary>
/// The shrine fox, driven headless: its trail stays on its island and ends at natural earth, it keeps watching whoever
/// keeps away, leads one who follows in stages that wait for them, digs up a filled chest at the end and is gone, and a
/// blow or an islet with nowhere to lead only makes it leave.
/// </summary>
public sealed class ShrineFoxTests
{
    public ShrineFoxTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    /// <summary>A fox on an island with somebody about, and the writer of its cache.</summary>
    private sealed class Scene
    {
        public readonly SkyIsle Isle;
        public readonly WildlifeManager Manager = new(WildlifeSpecies.Names.Select(EntityRegistry.Require));
        public readonly DropManager Drops = new();
        public readonly ChestManager Chests = new();
        public readonly FoxCaches Caches;
        public readonly StubTarget Visitor;
        public readonly ShrineFox Fox;
        public readonly List<FoxMood> Moods = [FoxMood.Watching];

        /// <summary>Where and when each mood began, for a failure's message.</summary>
        public string Story { get; private set; } = "";

        private float _time;

        public Scene(SkyIsle isle, float visitorAt)
        {
            Isle = isle;
            var ticks = new RandomTickManager(Drops, new FluidManager(), new LeafDecayManager(), new FallingBlockManager());
            Caches = new FoxCaches(ticks.Cells, Chests);
            Fox = (ShrineFox)Manager.Spawn(ShrineFox.EntityName, SkyIsle.Standing(0.5f, 0.5f, ShrineFoxConfig.Height), spawnIn: false)!;
            Visitor = new StubTarget(new Vector3(visitorAt, SkyIsle.FeetY + 1.6f, 0.5f));
        }

        public void Run(float seconds, Action? eachFrame = null)
        {
            for (var t = 0f; t < seconds && Manager.Mobs.Count > 0; t += Dt)
            {
                eachFrame?.Invoke();
                Manager.Update(Dt, Isle.Chunks, Drops, [Visitor]);
                Caches.Update(Manager.Mobs, Isle.Chunks, null);
                _time += Dt;
                if (Fox.Mood == Moods[^1]) continue;
                Moods.Add(Fox.Mood);
                Story += $"{_time:F1} s {Fox.Mood} at {Fox.Position} facing {Fox.FacingDirection}, visitor {Visitor.Eye}; ";
                if (Fox.Mood == FoxMood.Leading && Fox.Trail is { } trail)
                    Story += $"trail {string.Join(' ', trail.Steps.Select(s => $"{s.X},{s.Z}"))}; ";
            }
        }

        /// <summary>The visitor walks after the fox, never nearer than a few blocks.</summary>
        public void Follow()
        {
            var to = Fox.Position - Visitor.Eye;
            to.Y = 0f;
            if (to.Length() > 5f) Visitor.Eye += Vector3.Normalize(to) * 4.3f * Dt;
        }
    }

    [Fact]
    public void ItsTrailStaysOnItsOwnIslandAndEndsBesideNaturalEarth()
    {
        // Another island lies a jump away, and part of this one is laid by hand
        var isle = new SkyIsle().Lay(-15, -15, 15, 15).Lay(18, -15, 40, 15);
        for (var x = -15; x <= 15; x++)
        for (var z = 0; z <= 15; z++)
            isle.Chunks.MarkPlayerPlaced(x, SkyIsle.FeetY - 1, z);

        for (var seed = 0; seed < 25; seed++)
        {
            var trail = FoxTrail.Find(isle.Chunks, (0, SkyIsle.FeetY, 0), new Random(seed));
            Assert.NotNull(trail);
            Assert.All(trail.Steps, s => Assert.InRange(s.X, -15, 15));
            var before = (0, SkyIsle.FeetY, 0);
            foreach (var step in trail.Steps)
            {
                Assert.Equal(1, Math.Abs(step.X - before.Item1) + Math.Abs(step.Z - before.Item3));
                before = step;
            }
            var last = trail.Steps[^1];
            Assert.Equal(1, Math.Abs(last.X - trail.Cache.X) + Math.Abs(last.Z - trail.Cache.Z));
            Assert.Equal(last.Y - 1, trail.Cache.Y);
            Assert.False(isle.Chunks.IsPlayerPlaced(trail.Cache.X, trail.Cache.Y, trail.Cache.Z));
        }
    }

    [Fact]
    public void BareRockAndASmallIsletHideNothing()
    {
        var rock = new SkyIsle().Lay(-15, -15, 15, 15, ContentRegistry.RequireBlock("stone").Id);
        Assert.Null(FoxTrail.Find(rock.Chunks, (0, SkyIsle.FeetY, 0), new Random(1)));
        var islet = new SkyIsle().Lay(-2, -2, 2, 2);
        Assert.Null(FoxTrail.Find(islet.Chunks, (0, SkyIsle.FeetY, 0), new Random(1)));
    }

    [Fact]
    public void ItsTrailKeepsClearOfWhoeverSentItOff()
    {
        var isle = new SkyIsle().Lay(-30, -30, 30, 30);
        var visitor = new Vector3(4f, SkyIsle.FeetY + 1.6f, 0.5f);
        for (var seed = 0; seed < 40; seed++)
        {
            var trail = FoxTrail.Find(isle.Chunks, (0, SkyIsle.FeetY, 0), new Random(seed), visitor);
            Assert.NotNull(trail);
            Assert.All(trail.Steps, s =>
            {
                var way = FoxTrail.FloorOf(s) - visitor;
                Assert.True(new Vector2(way.X, way.Z).Length() >= ShrineFoxConfig.TrailMinClearBlocks, $"seed {seed}: {s}");
            });
        }
    }

    [Fact]
    public void SomebodyStandingInItsWayIsLedRoundThem()
    {
        var scene = new Scene(new SkyIsle().Lay(-30, -30, 30, 30), ShrineFoxConfig.ApproachBlocks - 1f);
        var held = 0f;
        scene.Run(150f, () =>
        {
            // In front of its nose as soon as it is under way, and there they stay a while
            if (held == 0f && scene.Fox.Mood == FoxMood.Leading && scene.Fox.Velocity.Length() > 2f)
                scene.Visitor.Eye = scene.Fox.Position + scene.Fox.FacingDirection * 1.5f + Vector3.UnitY;
            if (scene.Fox.Mood == FoxMood.Leading && scene.Fox.Velocity.Length() > 2f || held > 0f) held += Dt;
            if (held > 6f) scene.Follow();
        });
        Assert.True(scene.Moods.Contains(FoxMood.Digging), scene.Story);
    }

    [Fact]
    public void OverTerracedHillsItStillGetsToItsCache()
    {
        static int Rise(int x, int z) => (int)MathF.Round(3f * MathF.Sin(x * 0.35f) + 3f * MathF.Cos(z * 0.3f) - 3f);

        for (var run = 0; run < 15; run++)
        {
            var isle = new SkyIsle();
            for (var x = -30; x <= 30; x++)
            for (var z = -30; z <= 30; z++)
            for (var y = Rise(x, z) - 3; y < Rise(x, z); y++)
                isle.Set(x, SkyIsle.FeetY + y, z, SkyIsle.Turf);

            var scene = new Scene(isle, ShrineFoxConfig.ApproachBlocks - 1f);
            scene.Run(150f, () =>
            {
                scene.Follow();
                var (x, _, z) = scene.Visitor.Eye.BlockCell();
                scene.Visitor.Eye = scene.Visitor.Eye with { Y = SkyIsle.FeetY + Rise(x, z) + 1.6f };
            });
            Assert.True(scene.Moods.Contains(FoxMood.Digging), $"run {run}: {scene.Story}");
        }
    }

    [Fact]
    public void ItWatchesWhoeverKeepsTheirDistance()
    {
        var scene = new Scene(new SkyIsle().Lay(-30, -30, 30, 30), ShrineFoxConfig.ApproachBlocks + 8f);
        var at = scene.Fox.Position;
        scene.Run(20f);
        Assert.Equal([FoxMood.Watching], scene.Moods);
        Assert.True(scene.Fox.IsSitting);
        Assert.True(Vector3.Distance(at, scene.Fox.Position) < 0.5f);
        Assert.True(scene.Fox.FacingDirection.X > 0.95f, "it does not face them");
    }

    [Fact]
    public void AFollowerIsLedInStagesToACacheAndTheFoxIsGone()
    {
        var scene = new Scene(new SkyIsle().Lay(-30, -30, 30, 30), ShrineFoxConfig.ApproachBlocks - 1f);
        (int X, int Y, int Z)? cache = null;
        scene.Run(120f, () =>
        {
            scene.Follow();
            cache ??= scene.Fox.Trail?.Cache;
        });

        Assert.NotNull(cache);
        Assert.True(scene.Moods.Count(m => m == FoxMood.Leading) >= 2, scene.Story);
        Assert.Equal([FoxMood.Waiting, FoxMood.Digging, FoxMood.Guarding, FoxMood.Leaving, FoxMood.Vanishing], scene.Moods.TakeLast(5));
        Assert.Empty(scene.Manager.Mobs);

        // An ordinary chest, laid as by hand (so no save seals it again) and already filled
        var (x, y, z) = cache.Value;
        Assert.Equal(ContentRegistry.RequireBlock(FoxCaches.ChestBlock).Id, scene.Isle.At(x, y, z));
        Assert.True(scene.Isle.Chunks.IsPlayerPlaced(x, y, z));
        var chest = Assert.IsType<ChestState>(scene.Chests.Peek(x, y, z));
        Assert.Contains(Enumerable.Range(0, chest.SlotCount), i => !chest[i].IsEmpty);
        Assert.Empty(scene.Drops.Drops);
    }

    [Fact]
    public void LeftBehindItWaitsAndThenOnlyWatchesAgain()
    {
        var scene = new Scene(new SkyIsle().Lay(-30, -30, 30, 30), ShrineFoxConfig.ApproachBlocks - 1f);
        // Nobody follows: each time it is seen waiting, they step back
        scene.Run(ShrineFoxConfig.GiveUpSeconds + 15f, () =>
        {
            if (scene.Fox.Mood == FoxMood.Waiting)
                scene.Visitor.Eye = scene.Fox.Position + Vector3.UnitX * (ShrineFoxConfig.ApproachBlocks + 8f);
        });
        Assert.Equal([FoxMood.Watching, FoxMood.Leading, FoxMood.Waiting, FoxMood.Watching], scene.Moods);
        Assert.Equal(0, scene.Chests.Count);
    }

    [Fact]
    public void HurtItBoltsAndIsGoneWithoutLeadingAnywhere()
    {
        var scene = new Scene(new SkyIsle().Lay(-30, -30, 30, 30), ShrineFoxConfig.ApproachBlocks + 4f);
        scene.Run(1f);
        scene.Fox.TakeDamage(1);
        scene.Run(15f);
        Assert.Equal([FoxMood.Watching, FoxMood.Bolting, FoxMood.Vanishing], scene.Moods);
        Assert.Empty(scene.Manager.Mobs);
        Assert.Empty(scene.Drops.Drops);
    }

    [Fact]
    public void OneWhoseCacheIsDugComesBackFromASaveWithNothingToShow()
    {
        var scene = new Scene(new SkyIsle().Lay(-30, -30, 30, 30), ShrineFoxConfig.ApproachBlocks - 1f);
        Assert.Null(MobSaveCodec.Capture(scene.Fox, null).Habit);
        scene.Run(120f, () =>
        {
            if (scene.Fox.Mood != FoxMood.Guarding) scene.Follow();
        });
        var saved = MobSaveCodec.Capture(scene.Fox, null).Habit;
        Assert.True(saved != null, scene.Story);

        var later = new Scene(new SkyIsle().Lay(-30, -30, 30, 30), ShrineFoxConfig.ApproachBlocks - 1f);
        later.Fox.RestoreHabit(saved.Value);
        later.Run(30f, later.Follow);
        Assert.Null(later.Fox.Trail);
        Assert.Empty(later.Manager.Mobs);
        Assert.Equal(0, later.Chests.Count);
    }

    [Fact]
    public void AMirrorSitsAndVanishesWithTheServersFox()
    {
        var type = EntityRegistry.Require(ShrineFox.EntityName);
        var mirror = new ShrineFox(type, Vector3.Zero, spawnIn: false);
        mirror.MirrorNetPosture(mirror.PostureShowing(ShrineFox.SitClip));
        Assert.True(mirror.IsSitting);

        mirror.MirrorAttackCount(0);
        var vanish = Enumerable.Range(1, 6).First(n => mirror.AttackClipFor(n) == ShrineFox.VanishClip);
        mirror.MirrorAttackCount(vanish);
        Assert.False(mirror.HasStrayed);
        for (var i = 0; i < 120; i++) mirror.AnimateMirror(Dt);
        Assert.True(mirror.HasStrayed, "nothing of it should show once it is gone");
    }
}
