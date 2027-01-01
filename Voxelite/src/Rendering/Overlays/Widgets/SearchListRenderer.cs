using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// Draws a searched list (<see cref="SearchListLayout"/>, <see cref="SearchListState"/>): the search field, the sunken well
/// and the rows in view, clipped to it, each lettered by the caller. The panel, its title and its footer are the page's.
/// Render thread only.
/// </summary>
internal sealed class SearchListRenderer(GL gl, UIRenderer ui)
{
    /// <summary>Draws the field and the list. <paramref name="drawRow"/> gets each visible row's index and box, in the body
    /// font; with no rows <paramref name="none"/> stands in the well, or "Nothing matches" while something is typed.</summary>
    internal void Draw(SearchListLayout layout, SearchListState state, string placeholder, string none, int rowCount,
        float time, Action<int, UiRect> drawRow)
    {
        var search = layout.SearchBox;
        ui.DrawInputField(search.Center, search.Size, state.Search.Text, state.SearchFocused, placeholder, time);

        using var _ = ui.UseFont(UiFont.Body);
        var list = layout.List;
        ui.Bevel.Inset(list);
        if (rowCount == 0)
        {
            ui.TextBlocks.Draw(state.Search.IsEmpty ? none : "Nothing matches", list, ui.CountScale, TextDim, TextAlign.Center,
                middle: true);
            return;
        }

        var offset = layout.ClampedOffset(state.ScrollOffset, rowCount);
        var (first, end) = ScrollList.VisibleRange(offset, SearchListLayout.RowHeight, rowCount, list.Size.Y);
        // A row's buttons light up only where they show: never for a pointer past the well's edge
        var pointer = ui.Pointer;
        if (pointer is { } p && !list.Contains(p)) ui.Pointer = null;

        // The pass's depth clear must happen before the scissor goes on (a clear honors it)
        ui.EnsureDepthCleared();
        var (sx, sy, sw, sh) = UiCanvas.ScissorRect(new Vector2(list.Left, list.Top) + ui.OverlayOffset, list.Size,
            ui.Scale, ui.WindowSize, ui.FramebufferSize);
        gl.Enable(EnableCap.ScissorTest);
        gl.Scissor(sx, sy, (uint)sw, (uint)sh);
        try
        {
            for (var i = first; i < end; i++)
                drawRow(i, layout.RowRect(i, offset));
        }
        finally
        {
            gl.Disable(EnableCap.ScissorTest);
            ui.Pointer = pointer;
        }
    }
}
