using System.Numerics;
using VoxelEngine.DevStudio;
using VoxelEngine.WorldGen.Garden.Statues;
using Xunit;

namespace VoxelEngine.Tests.DevStudio;

/// <summary>The STATUES tab's model (<see cref="StatuePreviewState"/>): its sliders stop where a statue's neck does and pose
/// the figure, each sign shows its own plinth, and the gift button goes round every gift and empty hands.</summary>
public sealed class StatuePreviewStateTests
{
    public StatuePreviewStateTests() => TestContent.EnsureLoaded();

    [Fact]
    public void TheHeadSlidersStopWhereANeckDoes()
    {
        var state = new StatuePreviewState { HeadYaw = 500f, HeadPitch = -500f };
        var pose = state.LookAt(0f).Pose;
        Assert.Equal(StatueBody.MaxHeadYaw, pose.HeadYaw, 3);
        Assert.Equal(-StatueBody.MaxHeadPitch, pose.HeadPitch, 3);
        state.HeadYaw = 20f;
        Assert.True(state.LookAt(0f).Pose.HeadYaw < pose.HeadYaw);
    }

    [Fact]
    public void EverySignIsFoundByNameAndHasItsOwnPlinth()
    {
        var state = new StatuePreviewState();
        var blocks = new System.Collections.Generic.HashSet<ushort>();
        foreach (var sign in state.Entries)
        {
            Assert.True(state.SelectByName(StatuePreviewState.NamePrefix + sign));
            Assert.Equal(sign, state.Entries[state.SelectedIndex]);
            Assert.True(blocks.Add(state.Block));
        }
        Assert.False(state.SelectByName("statue/comet"));
    }

    [Fact]
    public void TheGiftButtonGoesRoundEveryGiftAndEmptyHands()
    {
        var state = new StatuePreviewState();
        Assert.Equal(0, state.HeldId);
        foreach (var _ in HoldingStatues.Offerings)
        {
            state.NextGift();
            Assert.NotEqual(0, state.HeldId);
        }
        state.NextGift();
        Assert.Equal(0, state.HeldId);
        Assert.Equal(Vector3.Zero, state.LookAt(0f).Floor);
    }
}
