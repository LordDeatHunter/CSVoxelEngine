using System.Numerics;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Widgets;

/// <summary>A press-drag-release (<see cref="PointerDrag{T}"/>): a release in place is a click, one after leaving the press is a drop.</summary>
public class PointerDragTests
{
    private static readonly Vector2 Start = new(100f, 100f);

    [Fact]
    public void AReleaseInPlaceIsAClickAndNothingRidesThePointer()
    {
        var drag = new PointerDrag<int>();
        drag.Press(7, Start);
        drag.Move(Start + new Vector2(PointerDrag<int>.LiftDistance * 0.5f, 0f));

        Assert.False(drag.TryGetLifted(out _));
        Assert.True(drag.Release(out var payload, out var lifted));
        Assert.Equal(7, payload);
        Assert.False(lifted);
    }

    [Fact]
    public void LeavingThePressLiftsThePayloadAndItStaysLifted()
    {
        var drag = new PointerDrag<int>();
        drag.Press(7, Start);
        drag.Move(Start + new Vector2(0f, PointerDrag<int>.LiftDistance * 2f));
        // Coming back over the press point does not put it down again
        drag.Move(Start);

        Assert.True(drag.TryGetLifted(out var riding));
        Assert.Equal(7, riding);
        Assert.True(drag.Release(out var payload, out var lifted));
        Assert.Equal(7, payload);
        Assert.True(lifted);
    }

    [Fact]
    public void NothingIsHeldBeforeAPressAfterAReleaseOrAfterACancel()
    {
        var drag = new PointerDrag<int>();
        drag.Move(Start * 4f);
        Assert.False(drag.Release(out _, out _));

        drag.Press(1, Start);
        Assert.True(drag.Release(out _, out _));
        Assert.False(drag.IsDown);
        Assert.False(drag.Release(out _, out _));

        drag.Press(2, Start);
        drag.Move(Start * 4f);
        drag.Cancel();
        Assert.False(drag.TryGetLifted(out _));
        Assert.False(drag.Release(out _, out _));
    }
}
