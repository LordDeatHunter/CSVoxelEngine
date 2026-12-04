using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Widgets;

public class SlotMarkersTests
{
    [Fact]
    public void EverySlotMarkerOwnsItsOwnCorner()
    {
        var corners = new[] { SlotMarkers.TwoHanded, SlotMarkers.Count, SlotMarkers.Ammo };
        Assert.Equal(corners.Length, corners.Distinct().Count());
    }

    [Fact]
    public void MarkersInDifferentCornersStayInsideTheSlotAndApart()
    {
        var center = new Vector2(100f, 50f);
        const float slot = 56f;
        var text = new Vector2(12f, 14f);
        var origins = Enum.GetValues<SlotCorner>().Select(c => SlotMarkers.Origin(center, slot, c, text)).ToArray();
        foreach (var o in origins)
        {
            Assert.InRange(o.X, center.X - slot * 0.5f, center.X + slot * 0.5f - text.X);
            Assert.InRange(o.Y, center.Y - slot * 0.5f, center.Y + slot * 0.5f - text.Y);
        }
        Assert.Equal(origins.Length, origins.Distinct().Count());
    }
}
