using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.DevStudio;
using VoxelEngine.DevStudio.Machines;
using Xunit;

namespace VoxelEngine.Tests.DevStudio;

/// <summary>
/// The model behind both tabs of the MACHINES section (<see cref="MachinePreviewState"/>): one lists every block with moving
/// parts and every arcana work, the other every multiblock; every mode of every one seeks reproducibly, a running machine
/// works, an idle one runs its stroke out and rests while its rotors keep turning, a stopped one holds a stroke under way,
/// a hearth glows only while it is lit, and a facing wraps within the block's shapes.
/// </summary>
public sealed class MachinePreviewStateTests
{
    private const float Dt = AnimationClock.Step;

    public MachinePreviewStateTests() => TestContent.EnsureLoaded();

    private static MachinePreviewState Showing(string name, string mode, MachineGroup group = MachineGroup.Machines)
    {
        var state = new MachinePreviewState(group);
        Assert.True(state.SelectByName(name));
        Assert.True(state.SetMode(mode));
        return state;
    }

    private static bool Works(BlockType type) => type.BakedModel!.Parts.Any(p => p.Drive == PartDrive.Work);

    private static IEnumerable<BlockType> Moving() =>
        new MachinePreviewState(MachineGroup.Machines).Entries.Where(t => t.BakedModel is { Parts.Length: > 0 });

    [Fact]
    public void EveryMachineAndArcanaWorkIsListedAndSelectableByName() => AssertLists(MachineGroup.Machines,
        t => (t.BakedModel is { Parts.Length: > 0 } && !FloodedBlocks.IsFlooded(t.Id)) || t.ArcanaWork != null);

    [Fact]
    public void EveryMultiblockIsListedAndSelectableByName() =>
        AssertLists(MachineGroup.Multiblocks, t => t.Renderer == BlockRenderer.Multiblock);

    private static void AssertLists(MachineGroup group, Func<BlockType, bool> belongs)
    {
        var state = new MachinePreviewState(group);
        var expected = BlockType.Types.Values.Where(belongs).ToList();
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, state.Entries.Count);
        foreach (var type in expected)
        {
            Assert.True(state.SelectByName(type.Name));
            Assert.Same(type, state.Selected);
            Assert.Contains(state.Mode, state.Modes);
            Assert.NotNull(state.ShownModel);
        }
        Assert.False(state.SelectByName("no such machine"));
        Assert.False(state.SetMode("no such mode"));
    }

    [Theory]
    [InlineData(MachineGroup.Machines)]
    [InlineData(MachineGroup.Multiblocks)]
    public void EveryModeOfEveryBlockSeeksToTheFrameThatPlayingReaches(MachineGroup group)
    {
        var probe = new MachinePreviewState(group);
        for (var i = 0; i < probe.Entries.Count; i++)
        {
            probe.Select(i);
            foreach (var mode in probe.Modes)
            {
                var played = Showing(probe.Entries[i].Name, mode, group);
                var clock = new AnimationClock();
                clock.Attach(played);
                var target = played.Duration * 0.6f;
                for (var t = 0f; t + Dt <= target + 1e-4f; t += Dt) clock.Update(Dt);

                var sought = Showing(probe.Entries[i].Name, mode, group);
                var seeker = new AnimationClock();
                seeker.Attach(sought);
                seeker.Seek(target);
                Assert.Equal(played.Turn, sought.Turn, 4);
                Assert.Equal(played.Cycle, sought.Cycle, 4);
                Assert.Equal(played.Work?.GasUnits, sought.Work?.GasUnits);
                Assert.Equal(played.Work?.Angle ?? 0f, sought.Work?.Angle ?? 0f, 4);
                Assert.Equal(played.Work?.Orb, sought.Work?.Orb);
            }
        }
    }

    [Fact]
    public void ARunningMachineTurnsAndWorksThroughItsWholeCycle()
    {
        foreach (var type in Moving())
        {
            var state = Showing(type.Name, MachinePreviewState.RunMode);
            Assert.Equal(0f, state.Cycle);
            var furthest = 0f;
            for (var t = 0f; t < state.Duration * 0.95f; t += Dt)
            {
                state.Update(Dt);
                furthest = MathF.Max(furthest, state.Cycle);
            }
            Assert.True(state.Turn > 0f, $"{type.Name} never turned");
            Assert.Equal(Works(type), furthest > 0.9f);
        }
    }

    [Fact]
    public void AnIdleMachineRunsItsStrokeOutAndRestsWhileItsRotorsKeepTurning()
    {
        foreach (var type in Moving().Where(Works))
        {
            var state = Showing(type.Name, MachinePreviewState.IdleMode);
            Assert.True(state.Cycle > 0f, $"{type.Name} starts idle with no stroke under way");
            var turn = state.Turn;
            for (var t = 0f; t < state.Duration; t += Dt) state.Update(Dt);
            Assert.Equal(0f, state.Cycle);
            Assert.True(state.Turn > turn);
        }
    }

    [Fact]
    public void AStoppedMachineHoldsTheStrokeUnderWay()
    {
        foreach (var type in Moving())
        {
            var state = Showing(type.Name, MachinePreviewState.StoppedMode);
            var (turn, work) = (state.Turn, state.Cycle);
            Assert.True(turn > 0f);
            Assert.Equal(Works(type), work > 0f);
            for (var i = 0; i < 120; i++) state.Update(Dt);
            Assert.Equal(turn, state.Turn);
            Assert.Equal(work, state.Cycle);
        }
    }

    [Fact]
    public void AFacingWrapsWithinTheBlocksShapesAndPosesItsPartsThere()
    {
        var state = Showing("shaft", MachinePreviewState.StoppedMode);
        Assert.True(state.ShapeCount > 1);
        var north = state.PartMatrix(0);
        state.SetShape(state.ShapeCount + 2);
        Assert.Equal(2, state.Shape);
        Assert.NotEqual(north, state.PartMatrix(0));
        state.SetShape(-1);
        Assert.Equal(state.ShapeCount - 1, state.Shape);
    }

    [Fact]
    public void AHearthGlowsInsideItsBlockWhileLitAndNotWhenCold()
    {
        var hearths = new MachinePreviewState(MachineGroup.Multiblocks).Entries
            .Where(t => t.Kiln != null || t.Bloomery != null).ToList();
        Assert.NotEmpty(hearths);
        foreach (var type in hearths)
        {
            var state = Showing(type.Name, MachinePreviewState.LitMode, MachineGroup.Multiblocks);
            for (var shape = 0; shape < state.ShapeCount; shape++)
            {
                state.SetShape(shape);
                Assert.NotEmpty(state.Embers);
                Assert.All(state.Embers, bed =>
                {
                    Assert.InRange(bed.Center.X, 0f, (float)state.Size.X);
                    Assert.InRange(bed.Center.Y, 0f, (float)state.Size.Y);
                    Assert.InRange(bed.Center.Z, 0f, (float)state.Size.Z);
                    Assert.True(bed.Alpha > 0f);
                });
            }
            Assert.True(state.SetMode(MachinePreviewState.ColdMode));
            Assert.Empty(state.Embers);
        }
    }
}
