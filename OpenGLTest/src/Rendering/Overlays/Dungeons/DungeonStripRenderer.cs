using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Simulation.Dungeons.Readouts;
using VoxelEngine.UI;
using VoxelEngine.UI.Dungeons;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Dungeons;

/// <summary>
/// Draws the <see cref="DungeonStrip"/> where <see cref="DungeonStripLayout"/> puts it: a beveled panel with a bar in the
/// dungeon's color, its emblem in a well, its name and one line of what matters there. A piece shakes, cracks and falls
/// apart, a key just taken flies in from where it floated. Owns its icon textures; draws through the
/// <see cref="UIRenderer"/> primitives. Render thread only.
/// </summary>
internal sealed class DungeonStripRenderer : IDisposable
{
    private const string Folder = "assets/textures/ui/dungeons/";
    // A piece's frames in the sheet: whole, cracked, broken
    private const int PieceFrames = 3;
    private const int BossFrames = 4;
    // The shares of a piece's break after which it cracks and falls apart
    private const float CrackAt = 0.35f;
    private const float BreakAt = 0.7f;
    private const float ShakePixels = 1.5f;
    // Off the left edge while it is out of sight
    private const float SlideDistance = 60f;

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly Dictionary<string, uint> _emblems = [];
    private readonly uint[] _pieces;
    private readonly uint[] _bosses;
    private readonly uint[] _doors;
    private readonly uint _key;
    // The plan of what was drawn last, made again only when that changes
    private (DungeonReadout Readout, Vector2 Canvas)? _plannedFor;
    private DungeonStripPlan _plan = null!;
    private DungeonTheme? _theme;

    internal DungeonStripRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        foreach (var theme in DungeonThemes.All)
            if (!_emblems.ContainsKey(theme.Icon))
                _emblems[theme.Icon] = TextureLoader.LoadFromFile(gl, Folder + theme.Icon + ".png");
        _pieces = TextureLoader.LoadCells(gl, Folder + "pieces.png", PieceFrames, Enum.GetValues<DungeonPiece>().Length);
        _bosses = TextureLoader.LoadCells(gl, Folder + "bosses.png", BossFrames, Enum.GetValues<DungeonBossFace>().Length);
        _doors = TextureLoader.LoadCells(gl, Folder + "doors.png", 2, 1);
        _key = TextureLoader.LoadFromFile(gl, "assets/textures/ui/garden_key.png");
    }

    /// <summary>Draws the strip and the keys flying to it, which <paramref name="viewProjection"/> places on the screen;
    /// nothing while it is out of sight.</summary>
    internal void Draw(DungeonStrip strip, in Matrix4x4 viewProjection)
    {
        if (strip.Visibility <= 0f || _ui.Font == null) return;
        var shown = strip.Shown;
        if (_plannedFor != (shown, _ui.ScreenSize)) Replan(shown);
        if (_theme is not { } theme) return;
        var plan = _plan;

        _ui.SetOverlay(new Vector2(-SlideDistance * (1f - strip.Visibility), 0f), strip.Visibility);
        _ui.Bevel.Raised(plan.Panel, Bevels.Panel with { Chamfer = 1 });
        _ui.DrawRect(new Vector2(plan.Panel.Left + Space.Sm, plan.Panel.Center.Y),
            new Vector2(DungeonStripLayout.BarWidth, plan.Panel.Size.Y - Space.Lg), theme.Accent);
        _ui.Bevel.Inset(plan.Emblem);
        _ui.DrawTexture(plan.Emblem.Center, new Vector2(DungeonStripLayout.EmblemSize), _emblems[theme.Icon]);

        var title = _ui.FitLine(theme.Title, _ui.CountScale, plan.TitleWidth);
        _ui.DrawTextCenteredY(title.Text, plan.TextLeft, plan.TitleY, title.Scale, theme.Accent);
        using (_ui.UseFont(UiFont.Body)) DrawLine(strip, shown, plan, theme);
        _ui.ClearOverlay();

        if (plan.Key is { } key) DrawFlights(strip, key.Center, viewProjection);
    }

    private void Replan(in DungeonReadout shown)
    {
        _plannedFor = (shown, _ui.ScreenSize);
        _theme = DungeonThemes.Find(shown.Theme);
        if (_theme == null) return;
        _plan = DungeonStripLayout.Plan(shown, _theme.Title, _ui.ScreenSize, text => _ui.TextWidth(text, _ui.CountScale),
            text =>
            {
                using var _ = _ui.UseFont(UiFont.Body);
                return _ui.TextWidth(text, _ui.CountScale);
            });
    }

    private void DrawLine(DungeonStrip strip, in DungeonReadout shown, DungeonStripPlan plan, DungeonTheme theme)
    {
        var scale = _ui.CountScale;
        _ui.DrawTextCenteredY(shown.Place, plan.TextLeft, plan.LineY, scale, Rgba.Lerp(Paint, theme.Accent, strip.PlaceGlow));
        DrawRow(strip.Main, plan.Main, strip.Time);
        DrawRow(strip.Extra, plan.Extra, strip.Time);
        if (plan.Key is { } key && shown.Keys is { } keys)
        {
            _ui.DrawTexture(key.Center, key.Size * strip.KeyScale, _key, keys > 0 ? Rgba.White : Rgba.Gray(0.45f, 0.8f));
            _ui.DrawTextCenteredY(keys.ToString(), key.Right + Space.Xs, plan.LineY, scale, keys > 0 ? Rgba.White : TextDim);
        }
        if (plan.Door is { } door)
            _ui.DrawTexture(door.Center, door.Size * strip.DoorScale, _doors[shown.Door == DungeonDoor.Open ? 1 : 0]);
        if (plan.Boss is { } boss && theme.Boss is { } face) DrawBoss(boss, face, shown.Boss, strip);
    }

    private void DrawRow(DungeonTally tally, in DungeonRowPlan plan, float time)
    {
        if (plan.Icons == 0) return;
        if (!plan.IsCounted)
        {
            for (var i = 0; i < plan.Icons; i++) DrawPiece(tally.Row.Piece, plan.IconAt(i), tally.BreakOf(i), time);
            return;
        }
        // One icon stands for them all: it breaks for each that falls and is whole again for the next
        DrawPiece(tally.Row.Piece, plan.IconAt(0), tally.Row.IsCleared && tally.Breaking <= 0f ? 1f : tally.Breaking, time);
        _ui.DrawTextCenteredY(DungeonStripLayout.CountText(tally.Done, tally.Row.Total), plan.CountLeft, plan.CenterY,
            _ui.CountScale, tally.Row.IsCleared ? ReadyGreen : Rgba.White);
    }

    private void DrawPiece(DungeonPiece piece, UiRect room, float broken, float time)
    {
        var frame = broken >= BreakAt ? 2 : broken >= CrackAt ? 1 : 0;
        var center = room.Center;
        var size = room.Size;
        if (broken is > 0f and < BreakAt)
            center.X += MathF.Round(MathF.Sin(time * 70f)) * ShakePixels;
        else if (broken is >= BreakAt and < 1f)
            size *= 1f + 0.4f * (1f - MathUtils.EaseOutCubic((broken - BreakAt) / (1f - BreakAt)));
        _ui.DrawTexture(center, size, _pieces[(int)piece * PieceFrames + frame]);
    }

    private void DrawBoss(UiRect room, DungeonBossFace face, DungeonBoss state, DungeonStrip strip)
    {
        var center = room.Center;
        // A sleeper breathes, one that stirs trembles
        if (state == DungeonBoss.Sleeping) center.Y += MathF.Round(MathF.Sin(strip.Time * 1.6f));
        if (state == DungeonBoss.Stirring) center.X += MathF.Round(MathF.Sin(strip.Time * 40f));
        _ui.DrawTexture(center, room.Size * strip.BossScale,
            _bosses[(int)face * BossFrames + (int)state - (int)DungeonBoss.Sleeping]);
    }

    private void DrawFlights(DungeonStrip strip, Vector2 target, in Matrix4x4 viewProjection)
    {
        var screen = _ui.ScreenSize;
        foreach (var (from, progress) in strip.Flights)
        {
            var clip = Vector4.Transform(new Vector4(from, 1f), viewProjection);
            var start = clip.W > 0.001f
                ? new Vector2((clip.X / clip.W * 0.5f + 0.5f) * screen.X, (0.5f - clip.Y / clip.W * 0.5f) * screen.Y)
                : screen * 0.5f;
            _ui.DrawTexture(PickupFlyIcons.Arc(start, target, progress),
                new Vector2(DungeonStripLayout.KeySize * MathUtils.Lerp(1.6f, 1f, progress)), _key);
        }
    }

    public void Dispose()
    {
        foreach (var texture in _emblems.Values) _gl.DeleteTexture(texture);
        foreach (var texture in _pieces) _gl.DeleteTexture(texture);
        foreach (var texture in _bosses) _gl.DeleteTexture(texture);
        foreach (var texture in _doors) _gl.DeleteTexture(texture);
        _gl.DeleteTexture(_key);
    }
}
