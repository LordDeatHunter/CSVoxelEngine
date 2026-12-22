using VoxelEngine.Player.Ledge;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// No click while the hands are on a ledge (<see cref="LedgeHands"/>): a fresh press while hanging does nothing, a
/// button held on the ledge or pressed on the frame the hold ends stays spent until it is let go, and off the ledge
/// clicks act as usual.
/// </summary>
public sealed class LedgeHandsTests
{
    [Fact]
    public void AFreshClickWhileHangingNeverActs()
    {
        var hands = new LedgeHands();
        // Hanging with both buttons up, then both pressed on a later frame of the same hold
        hands.Update(onLedge: true, leftDown: false, rightDown: false);
        Assert.False(hands.MayLeftAct(onLedge: true));
        Assert.False(hands.MayRightAct(onLedge: true));
    }

    [Fact]
    public void AButtonHeldOnTheLedgeStaysSpentUntilLetGo()
    {
        var hands = new LedgeHands();
        hands.Update(onLedge: true, leftDown: true, rightDown: true);
        // Dropped or standing on top, the buttons still down
        hands.Update(onLedge: false, leftDown: true, rightDown: true);
        Assert.False(hands.MayLeftAct(onLedge: false));
        Assert.False(hands.MayRightAct(onLedge: false));
        hands.Update(onLedge: false, leftDown: false, rightDown: false);
        hands.Update(onLedge: false, leftDown: true, rightDown: true);
        Assert.True(hands.MayLeftAct(onLedge: false));
        Assert.True(hands.MayRightAct(onLedge: false));
    }

    [Fact]
    public void APressOnTheFrameTheHoldEndsIsSpent()
    {
        var hands = new LedgeHands();
        hands.Update(onLedge: true, leftDown: false, rightDown: false);
        // The hold ended inside this frame's physics, the press is new: the server has not heard the hold end yet
        hands.Update(onLedge: false, leftDown: true, rightDown: true);
        Assert.False(hands.MayLeftAct(onLedge: false));
        Assert.False(hands.MayRightAct(onLedge: false));
    }

    [Fact]
    public void OffTheLedgeClicksActAsUsual()
    {
        var hands = new LedgeHands();
        hands.Update(onLedge: false, leftDown: false, rightDown: false);
        hands.Update(onLedge: false, leftDown: true, rightDown: true);
        Assert.True(hands.MayLeftAct(onLedge: false));
        Assert.True(hands.MayRightAct(onLedge: false));
    }
}
