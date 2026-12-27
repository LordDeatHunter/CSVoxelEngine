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

/// <summary>The shrine fox, driven headless.</summary>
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
}
