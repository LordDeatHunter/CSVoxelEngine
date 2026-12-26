using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>A book's cover colors, which its tabs are cut from: the outline, the leather (or bark) and its light tone.</summary>
internal readonly record struct BookCovers(Rgba Dark, Rgba Body, Rgba Light)
{
    /// <summary>The Codex Arcana's leather (tools/generate-codex-arcana-art.py).</summary>
    public static readonly BookCovers Codex = new(new Rgba(0x44, 0x29, 0x23), new Rgba(0x8A, 0x4E, 0x3A), new Rgba(0xA2, 0x61, 0x4B));

    /// <summary>The Field Guide's bark (tools/generate-field-guide-art.py).</summary>
    public static readonly BookCovers FieldGuide = new(new Rgba(0x33, 0x2B, 0x1C), new Rgba(0x76, 0x66, 0x40), new Rgba(0x93, 0x81, 0x54));

    /// <summary>A tab: a slip of paper for the open page's, else of the cover, lighter under the pointer.</summary>
    public void DrawSlip(UIRenderer ui, UiRect rect, bool isOpen)
    {
        ui.DrawRect(rect.Center, rect.Size, Dark);
        ui.DrawRect(rect.Center + new Vector2(0f, 1f), rect.Size - new Vector2(4f, 2f),
            isOpen ? BookPageKit.Paper : ui.IsHovered(rect.Center, rect.Size) ? Light : Body);
    }
}
