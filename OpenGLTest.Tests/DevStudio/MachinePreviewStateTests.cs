using System;
using System.Linq;
using VoxelEngine.Content.Models;
using VoxelEngine.DevStudio;
using Xunit;

namespace VoxelEngine.Tests.DevStudio;

/// <summary>
/// The MACHINES tab's model (<see cref="MachinePreviewState"/>): it lists every block with moving parts, every mode of
/// every one seeks reproducibly, a running machine works, an idle one runs its stroke out and rests while its rotors
/// keep turning, a stopped one holds a stroke under way, and a facing wraps within the block's shapes.
/// </summary>
public sealed class MachinePreviewStateTests
{
    private const float Dt = AnimationClock.Step;

    public MachinePreviewStateTests() => TestContent.EnsureLoaded();

    private static MachinePreviewState Showing(string name, string mode)
    {
        var state = new MachinePreviewState();
        Assert.True(state.SelectByName(MachinePreviewState.NamePrefix + name));
        Assert.True(state.SetMode(mode));
        return state;
    }

    private static bool Works(BlockType type) => type.BakedModel!.Parts.Any(p => p.Drive == PartDrive.Work);

    [Fact]
    public void EveryBlockWithMovingPartsIsListedAndSelectableByName()
    {
        var state = new MachinePreviewState();
        var expected = BlockType.Types.Values.Where(t => t.BakedModel is { Parts.Length: > 0 }).ToList();
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, state.Entries.Count);
        foreach (var type in expected)
        {
            Assert.True(state.SelectByName(type.Name));
            Assert.Same(type, state.Selected);
        }
        Assert.False(state.SelectByName("no such machine"));
        Assert.False(state.SetMode("no such mode"));
    }

    [Fact]
    public void EveryModeOfEveryMachineSeeksToTheFrameThatPlayingReaches()
    {
        var probe = new MachinePreviewState();
        foreach (var type in probe.Entries)
        foreach (var mode in probe.Modes)
        {
            var played = Showing(type.Name, mode);
            var clock = new AnimationClock();
            clock.Attach(played);
            var target = played.Duration * 0.6f;
            for (var t = 0f; t + Dt <= target + 1e-4f; t += Dt) clock.Update(Dt);

            var sought = Showing(type.Name, mode);
            var seeker = new AnimationClock();
            seeker.Attach(sought);
            seeker.Seek(target);
            Assert.Equal(played.Turn, sought.Turn, 4);
            Assert.Equal(played.Work, sought.Work, 4);
        }
    }

    [Fact]
    public void ARunningMachineTurnsAndWorksThroughItsWholeCycle()
    {
        var probe = new MachinePreviewState();
        foreach (var type in probe.Entries)
        {
            var state = Showing(type.Name, MachinePreviewState.RunMode);
            Assert.Equal(0f, state.Work);
            var furthest = 0f;
            for (var t = 0f; t < state.Duration * 0.95f; t += Dt)
            {
                state.Update(Dt);
                furthest = MathF.Max(furthest, state.Work);
            }
            Assert.True(state.Turn > 0f, $"{type.Name} never turned");
            Assert.Equal(Works(type), furthest > 0.9f);
        }
    }

    [Fact]
    public void AnIdleMachineRunsItsStrokeOutAndRestsWhileItsRotorsKeepTurning()
    {
        var probe = new MachinePreviewState();
        foreach (var type in probe.Entries.Where(Works))
        {
            var state = Showing(type.Name, MachinePreviewState.IdleMode);
            Assert.True(state.Work > 0f, $"{type.Name} starts idle with no stroke under way");
            var turn = state.Turn;
            for (var t = 0f; t < state.Duration; t += Dt) state.Update(Dt);
            Assert.Equal(0f, state.Work);
            Assert.True(state.Turn > turn);
        }
    }

    [Fact]
    public void AStoppedMachineHoldsTheStrokeUnderWay()
    {
        var probe = new MachinePreviewState();
        foreach (var type in probe.Entries)
        {
            var state = Showing(type.Name, MachinePreviewState.StoppedMode);
            var (turn, work) = (state.Turn, state.Work);
            Assert.True(turn > 0f);
            Assert.Equal(Works(type), work > 0f);
            for (var i = 0; i < 120; i++) state.Update(Dt);
            Assert.Equal(turn, state.Turn);
            Assert.Equal(work, state.Work);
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
}
