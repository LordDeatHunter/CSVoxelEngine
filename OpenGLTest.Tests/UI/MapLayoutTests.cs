using System;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.UI.Groups;
using VoxelEngine.UI.Map;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI;

public sealed class MapLayoutTests
{
    private static readonly Vector2 Canvas = new(1920f, 1080f);

    [Fact]
    public void OpeningTheMapStartsOnThePlayerAfterAPan()
    {
        var view = new MapScreenView();
        view.Open();
        view.PanTo(new Vector2(500f, -300f));
        Assert.False(view.Following);
        view.Close();
        view.Open();
        Assert.True(view.Following);
        var player = new Vector2(12f, 34f);
        view.Follow(player);
        Assert.Equal(player, view.Center);
        view.PanTo(new Vector2(1f, 1f));
        Assert.False(view.Following);
    }

    [Fact]
    public void ALayersCircleGrowsFromNothingToOverTheWholeMinimapInBothShapes()
    {
        var inner = MapLayout.Minimap(Canvas).Inset(MapConfig.MinimapFrame);
        foreach (var round in new[] { true, false })
        {
            Assert.Equal(0f, MapLayout.RevealRadius(inner, round, 0f));
            // What it has to cover at the end, inside its own bright rim
            var farthest = round ? inner.Size.X * 0.5f : Vector2.Distance(inner.Center, new Vector2(inner.Left, inner.Top));
            Assert.True(MapLayout.RevealRadius(inner, round, 1f) - MapConfig.RevealRim >= farthest - 1e-3f);
        }
    }

    [Fact]
    public void APinsNameStaysUnderItAndInsideTheMap()
    {
        var box = MapLayout.Minimap(Canvas);
        var text = new Vector2(80f, 14f);
        const float pin = 16f;
        var middle = MapLayout.PinName(box.Center, pin, text, box);
        Assert.Equal(box.Center.X, middle.X);
        Assert.True(middle.Y - text.Y * 0.5f >= box.Center.Y + pin * 0.5f);

        // Held to the rim at a side or the bottom, the whole name still reads inside the map and off the pin
        foreach (var way in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, Vector2.One })
        {
            var at = box.Center + way * 5000f;
            MapLayout.ClampToRim(ref at, box, round: false, pin * 0.5f);
            var name = MapLayout.PinName(at, pin, text, box);
            Assert.True(MathF.Abs(name.X - box.Center.X) + text.X * 0.5f <= box.Size.X * 0.5f + 1e-3f);
            Assert.True(MathF.Abs(name.Y - box.Center.Y) + text.Y * 0.5f <= box.Size.Y * 0.5f + 1e-3f);
            Assert.True(MathF.Abs(name.Y - at.Y) >= (pin + text.Y) * 0.5f);
        }
    }

    [Fact]
    public void AWorldPointRoundTripsThroughTheMapScreen()
    {
        var center = new Vector2(-123.5f, 456.25f);
        foreach (var zoom in new[] { MapConfig.MinZoom, 1f, MapConfig.MaxZoom })
        foreach (var world in new[] { center, new Vector2(0f, 0f), new Vector2(-900f, 37f) })
        {
            var back = MapLayout.ToWorld(MapLayout.ToCanvas(world, center, zoom, Canvas * 0.5f), center, zoom, Canvas);
            Assert.True(Vector2.Distance(world, back) < 1e-2f, $"{world} came back as {back} at zoom {zoom}");
        }
    }

    [Fact]
    public void NorthIsUpAndEastIsRight()
    {
        var center = new Vector2(10f, 10f);
        var mid = Canvas * 0.5f;
        Assert.True(MapLayout.ToCanvas(center - Vector2.UnitY, center, 2f, mid).Y < mid.Y);
        Assert.True(MapLayout.ToCanvas(center + Vector2.UnitX, center, 2f, mid).X > mid.X);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFarPinIsHeldInsideTheMinimapAndANearOneIsLeftAlone(bool round)
    {
        var box = MapLayout.Minimap(Canvas);
        const float inset = 8f;
        var half = box.Size.X * 0.5f - inset;
        for (var angle = 0f; angle < MathF.Tau; angle += 0.3f)
        {
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var far = box.Center + direction * 1000f;
            Assert.True(MapLayout.ClampToRim(ref far, box, round, inset));
            var offset = far - box.Center;
            if (round) Assert.True(offset.Length() <= half + 1e-3f);
            else Assert.True(MathF.Abs(offset.X) <= half + 1e-3f && MathF.Abs(offset.Y) <= half + 1e-3f);
            // Held on the rim along the way to the pin, so it still points at it
            Assert.True(Vector2.Dot(Vector2.Normalize(offset), direction) > 0.7f);

            var near = box.Center + direction * (half * 0.5f);
            var before = near;
            Assert.False(MapLayout.ClampToRim(ref near, box, round, inset));
            Assert.Equal(before, near);
        }
    }

    [Fact]
    public void AnOffScreenPinIsHeldOnTheMapScreenExactlyTheWayItLiesAndClearOfTheButtons()
    {
        var center = Canvas * 0.5f;
        for (var angle = 0f; angle < MathF.Tau; angle += 0.1f)
        {
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var held = MapLayout.HeldOnScreen(center + direction * 5000f, Canvas);
            Assert.True(new UiRect(center, Canvas).Contains(held));
            Assert.False(MapLayout.OnButton(held, Canvas) || GroupLayout.Button(Canvas).Contains(held));
            Assert.True(Vector2.Dot(Vector2.Normalize(held - center), direction) > 0.9999f);

            // One the canvas shows stays on its place
            var shown = center + direction * (Canvas.Y * 0.49f);
            Assert.Equal(shown, MapLayout.HeldOnScreen(shown, Canvas));
        }
    }

    [Fact]
    public void TheMinimapSitsInsideTheCanvasTopRight()
    {
        var box = MapLayout.Minimap(Canvas);
        Assert.True(box.Left > Canvas.X * 0.5f && box.Right <= Canvas.X && box.Top >= 0f);
        Assert.True(box.Bottom < Canvas.Y * 0.5f);
    }

    [Fact]
    public void TheMapScreenButtonsAreHitAndApart()
    {
        var center = MapLayout.CenterButton(Canvas);
        var shape = MapLayout.ShapeButton(Canvas);
        Assert.True(MapLayout.OnButton(center.Center, Canvas));
        Assert.True(MapLayout.OnButton(shape.Center, Canvas));
        Assert.False(MapLayout.OnButton(Canvas * 0.5f, Canvas));
        Assert.True(shape.Right < center.Left || center.Right < shape.Left);
        Assert.True(shape.Left >= 0f && center.Right <= Canvas.X);
    }

    [Fact]
    public void ZoomingKeepsTheWorldPointUnderThePointerAndStaysInRange()
    {
        var view = new MapScreenView { Center = new Vector2(40f, -20f) };
        var pointer = new Vector2(1500f, 300f);
        var anchor = MapLayout.ToWorld(pointer, view.Center, view.Zoom, Canvas);

        view.ZoomAbout(pointer, Canvas, 1.7f);
        Assert.True(Vector2.Distance(anchor, MapLayout.ToWorld(pointer, view.Center, view.Zoom, Canvas)) < 1e-2f);

        for (var i = 0; i < 50; i++) view.ZoomAbout(pointer, Canvas, 2f);
        Assert.Equal(MapConfig.MaxZoom, view.Zoom);
        for (var i = 0; i < 50; i++) view.ZoomAbout(pointer, Canvas, 0.5f);
        Assert.Equal(MapConfig.MinZoom, view.Zoom);
    }

    [Fact]
    public void APanStopsFollowingThePlayerAndCenterResumesIt()
    {
        var view = new MapScreenView();
        view.Follow(new Vector2(5f, 5f));
        Assert.Equal(new Vector2(5f, 5f), view.Center);

        // A press that travels past the threshold pans the map with the pointer
        view.BeginPress(new Vector2(500f, 500f));
        view.TrackPress(new Vector2(500f + MapConfig.DragThreshold * 0.5f, 500f));
        Assert.False(view.Dragging);
        view.TrackPress(new Vector2(600f, 500f));
        Assert.True(view.Dragging);
        Assert.True(view.Center.X < 5f);
        Assert.False(view.Following);

        view.Follow(new Vector2(50f, 50f));
        Assert.NotEqual(new Vector2(50f, 50f), view.Center);

        view.Recenter();
        view.Follow(new Vector2(50f, 50f));
        Assert.Equal(new Vector2(50f, 50f), view.Center);
        Assert.Equal(MapConfig.DefaultZoom, view.Zoom);
    }

    [Fact]
    public void AHoveredPinTellsItsNameAndItsDistanceInWholeBlocks()
    {
        var self = new Vector2(100f, -40f);
        var text = MapLayout.HoverText("Battle Tower", self, self + new Vector2(30f, -40f));
        Assert.StartsWith("Battle Tower", text);
        Assert.Contains("50 blocks", text);

        // A nameless pin still tells how far it is, and the way back is as long
        var there = self + new Vector2(12.3f, 7.9f);
        Assert.Equal(MapLayout.HoverText(null, self, there), MapLayout.HoverText(null, there, self));
        Assert.EndsWith(" block", MapLayout.HoverText(null, self, self + Vector2.UnitX));
    }

    [Theory]
    [InlineData(12, -7, 2f)]
    [InlineData(-300, 41, 0.5f)]
    public void ABlockColumnIsReadBackFromWhereverItsSquareIsDrawn(int x, int z, float zoom)
    {
        var center = new Vector2(-20.25f, 13.75f);
        foreach (var inside in new[] { new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.9f), new Vector2(0.1f, 0.9f) })
        {
            var drawn = MapLayout.ToCanvas(new Vector2(x, z) + inside, center, zoom, Canvas * 0.5f);
            Assert.Equal((x, z), MapLayout.BlockAt(drawn, center, zoom, Canvas));
        }
    }

    [Fact]
    public void AMapTeleportKeepsTheHeightAndLandsInsideTheClickedColumn()
    {
        var feet = new Vector3(3.2f, 71.37f, -9.6f);
        var landed = MapTeleport.FeetOver(-41, 12, feet);
        Assert.Equal(feet.Y, landed.Y);
        Assert.Equal((-41, 12), (MathUtils.FloorToInt(landed.X), MathUtils.FloorToInt(landed.Z)));
    }
}
