using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Stations;

/// <summary>The bronze-framed glass between a machine and what stands at its sides, with the items in it, always running to
/// the right, and the collar the pipes meet the machine in. Render thread only.</summary>
internal sealed class SupplyPipeRenderer(GL gl, UIRenderer ui)
{
    private const float Rail = 9f;
    private const float Spacing = 74f;
    private const float Speed = 46f;
    private const float CollarWidth = 16f;

    private static Rgba Outline => Look.Ring[0];
    private static Rgba Light => Look.Ring[1];
    private static Rgba Metal => Look.Ring[2];
    private static readonly Rgba AlarmGlass = Rgba.Lerp(Bevels.Inset.Outline, DangerRed, 0.4f);

    /// <summary>One pipe filling <paramref name="rect"/>, carrying <paramref name="items"/> in turn (none: empty).</summary>
    internal void Glass(UiRect rect, IReadOnlyList<ushort> items, SupplyFlow flow, bool alarm, float time)
    {
        if (rect.Size.X <= 0f) return;
        ui.DrawRect(rect.Center, rect.Size, Outline);
        var inside = new UiRect(rect.Center, new Vector2(rect.Size.X, rect.Size.Y - 2f * Rail));
        ui.DrawRect(inside.Center, inside.Size, alarm ? AlarmGlass : Bevels.Inset.FillTop);
        if (items.Count > 0) Items(inside, items, flow, time);
        // The glass catches the light along its top
        ui.DrawRect(new Vector2(rect.Center.X, inside.Top + 5f), new Vector2(rect.Size.X, 2f), Rgba.White.WithAlpha(0.14f));
        RailAt(rect, rect.Top + 2f);
        RailAt(rect, rect.Bottom - Rail);
    }

    private void RailAt(UiRect rect, float top)
    {
        ui.DrawRect(new Vector2(rect.Center.X, top + 1.5f), new Vector2(rect.Size.X, 3f), Light);
        ui.DrawRect(new Vector2(rect.Center.X, top + 5f), new Vector2(rect.Size.X, 4f), Metal);
    }

    /// <summary>The upright collar at the machine's side that every one of <paramref name="pipes"/> ends in.</summary>
    internal void Collar(IReadOnlyList<UiRect> pipes, bool input)
    {
        var top = pipes.Min(p => p.Top) - 4f;
        var bottom = pipes.Max(p => p.Bottom) + 4f;
        var x = input ? pipes[0].Right : pipes[0].Left;
        var center = new Vector2(x, (top + bottom) * 0.5f);
        ui.DrawRect(center, new Vector2(CollarWidth, bottom - top), Outline);
        ui.DrawRect(center, new Vector2(CollarWidth - 4f, bottom - top - 4f), Metal);
        ui.DrawRect(center - new Vector2(CollarWidth * 0.5f - 4f, 0f), new Vector2(4f, bottom - top - 4f), Light);
    }

    private void Items(UiRect inside, IReadOnlyList<ushort> items, SupplyFlow flow, float time)
    {
        var size = MathF.Min(34f, inside.Size.Y - 4f);
        var spacing = flow == SupplyFlow.Packed ? size * 1.05f : Spacing;
        var run = flow == SupplyFlow.Moving ? time * Speed : 0f;
        // An item keeps its place in the line as it runs, so a mix's parts never change on the way
        var first = (int)MathF.Floor(-run / spacing) - 1;
        // The pass's one depth clear has to come before the scissor
        ui.EnsureDepthCleared();
        var (x, y, w, h) = UiCanvas.ScissorRect(new Vector2(inside.Left, inside.Top) + ui.OverlayOffset, inside.Size, ui.Scale,
            ui.WindowSize, ui.FramebufferSize);
        gl.Enable(EnableCap.ScissorTest);
        gl.Scissor(x, y, (uint)w, (uint)h);
        try
        {
            using var _ = ui.UseFont(UiFont.Display);
            for (var i = first; ; i++)
            {
                var at = inside.Left + spacing * 0.5f + i * spacing + run;
                if (at - spacing > inside.Right) break;
                var item = items[(i % items.Count + items.Count) % items.Count];
                ui.DrawIdIcon(new Vector2(at, inside.Center.Y), size, item, 0f, time);
                if (flow != SupplyFlow.Packed)
                    ui.DrawTextMiddle(">", new Vector2(at + spacing * 0.5f, inside.Center.Y), ui.CountScale, AccentAmber);
            }
        }
        finally
        {
            gl.Disable(EnableCap.ScissorTest);
        }
    }
}
