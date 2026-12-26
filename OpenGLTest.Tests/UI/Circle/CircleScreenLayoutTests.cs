using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.UI.Circle;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Circle;

/// <summary>
/// The circle screen's layout (<see cref="CircleScreenLayout"/>) on every canvas the game can have: the table stays on
/// the screen, everything that can be clicked answers to its own center, and no two of them overlap.
/// </summary>
public sealed class CircleScreenLayoutTests
{
    public CircleScreenLayoutTests() => TestContent.EnsureLoaded();

    private static int Aspects => ArcanaRegistry.Catalog.All.Count;

    private static int BaseCount => ArcanaRegistry.Catalog.Base.Count;

    public static TheoryData<float, float> Canvases => new()
    {
        { 1920f, 1080f }, { 2560f, 1080f }, { 1920f, 1440f }, { 3840f, 2160f }, { 2880f, 1620f }, { 5120f, 1440f },
    };

    private static List<(CircleScreenHit Hit, UiRect Rect)> Targets(Vector2 canvas, int slots)
    {
        var targets = new List<(CircleScreenHit, UiRect)>
        {
            (new CircleScreenHit(CircleScreenHitKind.Heart), CircleScreenLayout.Heart(canvas)),
            (new CircleScreenHit(CircleScreenHitKind.Bind), CircleScreenLayout.Bind(canvas)),
            (new CircleScreenHit(CircleScreenHitKind.Clear), CircleScreenLayout.Clear(canvas)),
            (new CircleScreenHit(CircleScreenHitKind.Close), CircleScreenLayout.Close(canvas)),
        };
        for (var place = 0; place < ArcanaConfig.RingPlaces; place++)
            targets.Add((new CircleScreenHit(CircleScreenHitKind.Place, place), CircleScreenLayout.Place(canvas, place)));
        for (var i = 0; i < Aspects; i++)
            targets.Add((new CircleScreenHit(CircleScreenHitKind.Orb, i), CircleScreenLayout.PackCellAt(canvas, i, BaseCount)));
        for (var slot = 0; slot < slots; slot++)
            targets.Add((new CircleScreenHit(CircleScreenHitKind.Slot, slot), CircleScreenLayout.Slot(canvas, slot, slots)));
        return targets;
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void EveryTargetAnswersToItsOwnCenterAndNoTwoOverlap(float width, float height)
    {
        var canvas = new Vector2(width, height);
        for (var slots = 1; slots <= SpellConfig.StaffMaxSlots; slots++)
            AssertTargetsApart(canvas, slots);
    }

    /// <summary>Every staff the game ships shows its whole slot row on the rail, no plaque over another.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void EveryShippedStaffsSlotsStandOnTheRailApart(float width, float height)
    {
        var canvas = new Vector2(width, height);
        var staffs = ItemRegistry.All.OfType<StaffItem>().ToList();
        Assert.NotEmpty(staffs);
        foreach (var staff in staffs)
        {
            AssertTargetsApart(canvas, staff.Slots);
            var shelf = CircleScreenLayout.SlotShelf(canvas);
            for (var slot = 0; slot < staff.Slots; slot++)
            {
                var rect = CircleScreenLayout.Slot(canvas, slot, staff.Slots);
                Assert.True(rect.Left >= shelf.Left && rect.Right <= shelf.Right && rect.Top >= shelf.Top
                            && rect.Bottom <= shelf.Bottom, $"slot {slot} of {staff.Name} leaves the rail on {canvas}");
            }
        }
    }

    private static void AssertTargetsApart(Vector2 canvas, int slots)
    {
        var targets = Targets(canvas, slots);
        foreach (var (hit, rect) in targets)
            Assert.Equal(hit, CircleScreenLayout.HitAt(rect.Center, canvas, Aspects, BaseCount, slots));

        for (var a = 0; a < targets.Count; a++)
        for (var b = a + 1; b < targets.Count; b++)
        {
            var (first, second) = (targets[a].Rect, targets[b].Rect);
            var gap = Vector2.Abs(first.Center - second.Center) - (first.Size + second.Size) / 2f;
            var apart = gap.X >= 0f || gap.Y >= 0f;
            Assert.True(apart, $"{targets[a].Hit} and {targets[b].Hit} overlap on {canvas} with {slots} slots");
        }
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheTableAndItsCloseTabStayOnTheScreenAtAWholeScale(float width, float height)
    {
        var canvas = new Vector2(width, height);
        var scale = CircleScreenLayout.Scale(canvas);
        Assert.Equal(MathF.Floor(scale), scale);
        Assert.True(scale >= 1f);
        foreach (var rect in new[] { CircleScreenLayout.Table(canvas), CircleScreenLayout.Close(canvas) })
        {
            var (min, max) = (rect.Center - rect.Size / 2f, rect.Center + rect.Size / 2f);
            Assert.True(min.X >= 0f && min.Y >= 0f && max.X <= width && max.Y <= height, $"{rect} leaves {canvas}");
        }
        // A point off the table is on nothing
        Assert.Equal(default, CircleScreenLayout.HitAt(new Vector2(-5f, -5f), canvas, Aspects, BaseCount, SpellConfig.StaffMaxSlots));
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheRingPlacesSitEvenlyAroundTheHeart(float width, float height)
    {
        var canvas = new Vector2(width, height);
        var heart = CircleScreenLayout.Heart(canvas).Center;
        var radius = CircleScreenLayout.RingRadius(canvas);
        for (var place = 0; place < ArcanaConfig.RingPlaces; place++)
        {
            var at = CircleScreenLayout.Place(canvas, place).Center;
            Assert.True(MathF.Abs(Vector2.Distance(at, heart) - radius) < 1f);
            var next = CircleScreenLayout.Place(canvas, (place + 1) % ArcanaConfig.RingPlaces).Center;
            // Neighbors are a quarter turn apart
            Assert.True(MathF.Abs(Vector2.Dot(at - heart, next - heart)) < radius);
        }
    }
}
