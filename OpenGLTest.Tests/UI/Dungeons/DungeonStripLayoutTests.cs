using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation.Dungeons.Readouts;
using VoxelEngine.UI;
using VoxelEngine.UI.Dungeons;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Map;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Dungeons;

/// <summary>
/// Where the dungeon strip's parts go (<see cref="DungeonStripLayout"/>): at every GUI scale it keeps clear of the boss
/// bar, the minimap and the chat log, nothing on it overlaps or leaves it, and a row with too many pieces is counted.
/// </summary>
public sealed class DungeonStripLayoutTests
{
    public DungeonStripLayoutTests() => TestContent.EnsureLoaded();

    private static float TitleWidth(string text) => UiFonts.DisplayWidth(text, UiFonts.CountScale);

    private static float LineWidth(string text) => UiFonts.BodyWidth(text, UiFonts.CountScale);

    private static DungeonStripPlan Plan(DungeonReadout readout, Vector2 canvas, string title = "Battle Tower") =>
        DungeonStripLayout.Plan(readout, title, canvas, TitleWidth, LineWidth);

    // The canvases of small and large windows at the smallest and largest scales
    private static IEnumerable<Vector2> Canvases()
    {
        foreach (var window in new[] { new Vector2(1280f, 720f), new Vector2(1920f, 1080f), new Vector2(1080f, 1920f), new Vector2(3840f, 2160f) })
        foreach (var requested in new float?[] { 0.25f, 1f, 8f, null })
            yield return UiCanvas.CanvasSizeFor(window, UiCanvas.EffectiveScale(requested, window, UiCanvas.ReferenceSize));
    }

    // From a bare igloo to more than any dungeon says at once
    private static IEnumerable<DungeonReadout> Readouts()
    {
        yield return new DungeonReadout("a", "");
        yield return new DungeonReadout("a", "", new DungeonRow(DungeonPiece.Yeti, 0, 1));
        foreach (var total in new[] { 1, 6, DungeonStripLayout.MaxIcons, DungeonStripLayout.MaxIcons + 1, DungeonRow.MaxTotal })
            yield return new DungeonReadout("a", "Magma chamber", new DungeonRow(DungeonPiece.Skeleton, 1, total),
                new DungeonRow(DungeonPiece.Chest, 0, total), DungeonDoor.Locked, DungeonBoss.Sleeping, 9);
    }

    // Everything on the line, left to right
    private static List<UiRect> Parts(DungeonReadout readout, DungeonStripPlan plan)
    {
        var parts = new List<UiRect> { plan.Emblem };
        if (readout.Place.Length > 0) parts.Add(Text(plan.TextLeft, readout.Place));
        AddRow(plan.Main, readout.Main);
        AddRow(plan.Extra, readout.Extra);
        if (plan.Key is { } key)
        {
            parts.Add(key);
            parts.Add(Text(key.Right, readout.Keys.ToString()!));
        }
        if (plan.Door is { } door) parts.Add(door);
        if (plan.Boss is { } boss) parts.Add(boss);
        return parts;

        UiRect Text(float left, string text) =>
            UiRect.FromTopLeft(new Vector2(left, plan.LineY - 1f), new Vector2(LineWidth(text), 2f));

        void AddRow(DungeonRowPlan row, DungeonRow of)
        {
            for (var i = 0; i < row.Icons; i++) parts.Add(row.IconAt(i));
            if (row.IsCounted) parts.Add(Text(row.CountLeft, DungeonStripLayout.CountText(of.Total, of.Total)));
        }
    }

    [Fact]
    public void ItKeepsClearOfTheBossBarTheMinimapAndTheChatAtEveryScale()
    {
        foreach (var canvas in Canvases())
        foreach (var readout in Readouts())
        {
            var panel = Plan(readout, canvas, "A Dungeon With A Very Long Name Nobody Would Give It").Panel;
            Assert.True(panel.Right < (canvas.X - HudConfig.BossBarWidth) * 0.5f, $"over the boss bar on {canvas}");
            Assert.True(panel.Right < MapLayout.Minimap(canvas).Left, $"over the minimap on {canvas}");
            Assert.True(panel.Bottom < ChatLayout.LineTop(canvas, true, ChatLayout.VisibleMessages - 1), $"over the chat on {canvas}");
            Assert.True(panel.Left >= 0f && panel.Top >= 0f);
        }
    }

    [Fact]
    public void NothingOnItOverlapsOrLeavesThePanel()
    {
        foreach (var canvas in Canvases())
        foreach (var readout in Readouts())
        {
            var plan = Plan(readout, canvas);
            var parts = Parts(readout, plan);
            for (var i = 0; i < parts.Count; i++)
            {
                Assert.True(parts[i].Right <= plan.Panel.Right && parts[i].Left >= plan.Panel.Left, $"part {i} of {readout} sticks out");
                Assert.True(parts[i].Top >= plan.Panel.Top - 4f && parts[i].Bottom <= plan.Panel.Bottom + 4f, $"part {i} of {readout} is off its line");
                if (i > 0) Assert.True(parts[i].Left >= parts[i - 1].Right, $"parts {i - 1} and {i} of {readout} overlap");
            }
        }
    }

    [Fact]
    public void ARowOfTooManyPiecesIsCountedAndAShorterOneIsNot()
    {
        var most = new DungeonReadout("a", "Floor 1/5", new DungeonRow(DungeonPiece.Skeleton, 0, DungeonStripLayout.MaxIcons));
        var plan = Plan(most, UiCanvas.ReferenceSize);
        Assert.False(plan.Main.IsCounted);
        Assert.Equal(DungeonStripLayout.MaxIcons, plan.Main.Icons);

        plan = Plan(most with { Main = most.Main with { Total = most.Main.Total + 1 } }, UiCanvas.ReferenceSize);
        Assert.True(plan.Main.IsCounted);
        Assert.Equal(1, plan.Main.Icons);
    }

    [Fact]
    public void WhatADungeonDoesNotHaveTakesNoRoom()
    {
        var plan = Plan(new DungeonReadout("a", "Floor 1/5"), UiCanvas.ReferenceSize);
        Assert.Equal(0, plan.Main.Icons + plan.Extra.Icons);
        Assert.True(plan.Key == null && plan.Door == null && plan.Boss == null);

        var more = Plan(new DungeonReadout("a", "Floor 1/5", Main: new DungeonRow(DungeonPiece.Skeleton, 0, 9), Keys: 0,
            Door: DungeonDoor.Open), UiCanvas.ReferenceSize);
        Assert.True(more.Panel.Size.X > plan.Panel.Size.X);
    }

    [Fact]
    public void EveryDungeonsNameFitsTheWidestStrip()
    {
        foreach (var theme in DungeonThemes.All)
            Assert.True(TitleWidth(theme.Title) <= Plan(new DungeonReadout(theme.Key, ""), UiCanvas.ReferenceSize, theme.Title).TitleWidth + 0.5f,
                $"{theme.Title} is cut off");
    }

    [Fact]
    public void EveryDungeonHasItsOwnThemeAndEmblem()
    {
        var themes = DungeonThemes.All.ToList();
        Assert.Equal(themes.Count, themes.Select(t => t.Key).Distinct().Count());
        foreach (var theme in themes)
        {
            Assert.Same(theme.Title, DungeonThemes.Find(theme.Key)!.Title);
            Assert.True(System.IO.File.Exists($"assets/textures/ui/dungeons/{theme.Icon}.png"), $"{theme.Key} has no emblem");
        }
        Assert.Null(DungeonThemes.Find("no_such_dungeon"));
    }
}
