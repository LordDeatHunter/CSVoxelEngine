using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.UI.OrbTable;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.OrbTable;

/// <summary>
/// The orb table screen's layout (<see cref="OrbTableLayout"/>) on every canvas the game can have and however many gases
/// the pipes deliver: the table stays on the screen, everything that can be clicked answers to its own center, no two of
/// them overlap, the gases and orbs stay inside their tray and shelf, and a gas answers in its round well alone.
/// </summary>
public sealed class OrbTableLayoutTests
{
    public OrbTableLayoutTests() => TestContent.EnsureLoaded();

    private static int Aspects => ArcanaRegistry.Catalog.All.Count;

    public static TheoryData<float, float> Canvases => new()
    {
        { 1920f, 1080f }, { 2560f, 1080f }, { 1920f, 1440f }, { 3840f, 2160f }, { 2880f, 1620f }, { 5120f, 1440f },
    };

    private static List<(OrbTableHit Hit, UiRect Rect)> Targets(Vector2 canvas, int piped)
    {
        var targets = new List<(OrbTableHit, UiRect)>
        {
            (new OrbTableHit(OrbTableHitKind.Close), OrbTableLayout.Close(canvas)),
            (new OrbTableHit(OrbTableHitKind.Cradle), OrbTableLayout.Cradle(canvas)),
            (new OrbTableHit(OrbTableHitKind.Clear), OrbTableLayout.Clear(canvas)),
            (new OrbTableHit(OrbTableHitKind.Infuse), OrbTableLayout.Infuse(canvas)),
            (new OrbTableHit(OrbTableHitKind.Empties), OrbTableLayout.Empties(canvas)),
        };
        for (var i = 0; i < OrbTableLayout.FilledWells; i++)
            targets.Add((new OrbTableHit(OrbTableHitKind.Filled, i), OrbTableLayout.Filled(canvas, i)));
        for (var i = 0; i < OrbTableLayout.ShelfWells; i++)
            targets.Add((new OrbTableHit(OrbTableHitKind.Carried, i), OrbTableLayout.Carried(canvas, i)));
        for (var i = 0; i < Aspects; i++)
            targets.Add((new OrbTableHit(OrbTableHitKind.Pick, i), OrbTableLayout.Pick(canvas, i, piped)));
        return targets;
    }

    private static bool Holds(UiRect outer, UiRect inner) => inner.Left >= outer.Left - 0.01f && inner.Right <= outer.Right + 0.01f
        && inner.Top >= outer.Top - 0.01f && inner.Bottom <= outer.Bottom + 0.01f;

    [Theory]
    [MemberData(nameof(Canvases))]
    public void AGasAnswersAllRoundItsWellAndNotInTheCornersBetween(float width, float height)
    {
        var canvas = new Vector2(width, height);
        var piped = Aspects / 2;
        for (var i = 0; i < Aspects; i++)
        {
            var rect = OrbTableLayout.Pick(canvas, i, piped);
            var reach = OrbTableLayout.PickRadius * OrbTableLayout.Scale(canvas);
            for (var turn = 0; turn < 16; turn++)
            {
                var way = new Vector2(MathF.Cos(turn * MathF.Tau / 16f), MathF.Sin(turn * MathF.Tau / 16f));
                Assert.Equal(new OrbTableHit(OrbTableHitKind.Pick, i), HitAt(rect.Center + way * reach * 0.98f));
            }
            foreach (var (x, y) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
                Assert.Equal(OrbTableHitKind.Table, HitAt(rect.Center + new Vector2(x, y) * rect.Size * 0.48f).Kind);
        }

        OrbTableHit HitAt(Vector2 point) =>
            OrbTableLayout.HitAt(point, canvas, Aspects, piped, OrbTableLayout.FilledWells, OrbTableLayout.ShelfWells);
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void EveryTargetAnswersToItsOwnCenterStaysInItsFieldAndCoversNoOther(float width, float height)
    {
        var canvas = new Vector2(width, height);
        Assert.True(Holds(new UiRect(canvas / 2f, canvas), OrbTableLayout.Table(canvas)));
        for (var piped = 0; piped <= Aspects; piped++)
        {
            var targets = Targets(canvas, piped);
            for (var a = 0; a < targets.Count; a++)
            {
                var (hit, rect) = targets[a];
                Assert.Equal(hit, OrbTableLayout.HitAt(rect.Center, canvas, Aspects, piped, OrbTableLayout.FilledWells, OrbTableLayout.ShelfWells));
                var field = hit.Kind switch
                {
                    OrbTableHitKind.Pick => OrbTableLayout.Tray(canvas),
                    OrbTableHitKind.Empties or OrbTableHitKind.Filled or OrbTableHitKind.Carried => OrbTableLayout.Shelf(canvas),
                    OrbTableHitKind.Close => new UiRect(canvas / 2f, canvas),
                    _ => OrbTableLayout.Table(canvas),
                };
                Assert.True(Holds(field, rect), $"{hit} leaves its field on {canvas} with {piped} gases delivered");
                for (var b = a + 1; b < targets.Count; b++)
                {
                    var gap = Vector2.Abs(rect.Center - targets[b].Rect.Center) - (rect.Size + targets[b].Rect.Size) / 2f;
                    Assert.True(gap.X >= -0.01f || gap.Y >= -0.01f, $"{hit} and {targets[b].Hit} overlap on {canvas} with {piped} gases delivered");
                }
            }
        }
    }
}
