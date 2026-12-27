using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using static VoxelEngine.Rendering.Overlays.Book.BookPageKit;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>
/// A structure's page as a plan: what it does, the blocks it takes, and the blocks themselves in 3D, which a drag turns
/// (<see cref="PlanPose"/>), with a slider for the top layer shown, as on the wiki. A structure whose blocks were not all
/// obtained shows only its name and what is asked. Render thread only.
/// </summary>
internal sealed class GuidePlanRenderer(GL gl, UIRenderer ui, BookPageKit kit)
{
    private const float MaterialsTop = 38f;
    private const float OptionalScale = 0.5f;

    internal void Draw(GuideView view, GuideEntry entry, bool planOpen, Vector2 canvas, float texel, float time)
    {
        var page = BookMenuLayout.RightPage(canvas);
        var pattern = entry.Pattern!;
        kit.Heading(entry.Name, page);
        var top = page.Top + HeadPx + 12f;
        if (!planOpen)
        {
            kit.Wrapped("You have not held every block this is built of yet. Once you have, its plan is drawn here.",
                page.Left, top, page.Size.X, BodyPx, Faded);
            return;
        }
        if (pattern.Anchor.Description is { } use) kit.Wrapped(use, page.Left, top, page.Size.X, SmallPx, Ink);
        DrawMaterials(pattern, page.Left, page.Right, canvas, texel, time);
        DrawStructure(pattern, view, canvas, texel);
        DrawSlider(pattern, view.Layer, canvas, texel);
    }

    private void DrawMaterials(MultiblockPattern pattern, float left, float right, Vector2 canvas, float texel, float time)
    {
        var y = BookMenuLayout.Point(canvas, 0f, MaterialsTop).Y;
        foreach (var material in pattern.Materials)
        {
            var name = Inventory.DisplayName(material.Id);
            Row(material.Id, material.Optional > 0
                ? $"{material.Required} {name}, up to {material.Optional} more inside"
                : $"{material.Required} {name}");
        }
        if (pattern.EmptyCount > 0)
            Note(pattern.EmptyCount == 1 ? "1 place left empty" : $"{pattern.EmptyCount} places left empty");
        // The found part goes in last, by a click on the finished blocks
        if (pattern.Anchor.MultiblockFitting is { } fitting) Row(fitting.ItemId, $"then fit 1 {Inventory.DisplayName(fitting.ItemId)}");
        return;

        void Row(ushort id, string text)
        {
            ui.DrawIdIcon(new Vector2(left + 5f * texel, y), 9f * texel, id, 0f, time);
            Note(text);
        }

        void Note(string text)
        {
            kit.Line(text, left + 12f * texel, y, right - left - 12f * texel, SmallPx, Ink);
            y += 11f * texel;
        }
    }

    // The blocks up to the chosen layer in 3D, as their icons draw them, and the mark before the front
    private void DrawStructure(MultiblockPattern pattern, GuideView view, Vector2 canvas, float texel)
    {
        var plan = GuideLayout.Plan(canvas);
        var size = pattern.Size;
        var toScreen = view.Pose.Fit(plan.Size, size) * UIRenderer.FlipToScreen(plan.Center);
        gl.Enable(EnableCap.DepthTest);
        ui.EnsureDepthCleared();
        ui.DrawMesh(ui.UnitSquare, PlanPose.FrontMark(size) * toScreen, Mark);
        ui.UiShader.SetUniform(ui.AlphaCutoffLocation, 0.5f);
        foreach (var (right, up, back) in pattern.Steps())
        {
            if (up > view.Layer) break;
            var cell = pattern.CellAt(right, up, back);
            if (!cell.IsPart) continue;
            if (ui.BlockCubes.Get(cell.Id) is not { } mesh) continue;
            var center = PlanPose.CellCenter(right, up, back, size);
            // The inside of a shell may stay empty: its block is drawn small, on the floor of its cell
            var scale = cell.Optional ? OptionalScale : 1f;
            center.Y -= (1f - scale) * 0.5f;
            ui.DrawMesh(mesh, Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(center) * toScreen, Rgba.White,
                ui.AtlasTexture, ui.AtlasIsSrgb);
        }
        ui.UiShader.SetUniform(ui.AlphaCutoffLocation, 0f);
        gl.Disable(EnableCap.DepthTest);

        if (!view.Pose.ShowsFront) return;
        using var _ = ui.UseFont(UiFont.Body);
        var foot = Vector3.Transform(PlanPose.FrontFoot(size), toScreen);
        ui.DrawTextCentered("front", foot.X, MathF.Min(foot.Y + texel, plan.Bottom - SmallPx), kit.Px(SmallPx), Mark);
    }

    private void DrawSlider(MultiblockPattern pattern, int layer, Vector2 canvas, float texel)
    {
        var track = GuideLayout.Slider(canvas);
        ui.DrawRect(track.Center, new Vector2(track.Size.X, 2f * texel), Faded);
        for (var i = 0; i < pattern.Size.Y; i++)
            ui.DrawRect(GuideLayout.Knob(canvas, i, pattern.Size.Y).Center, new Vector2(texel, 5f * texel), Faded);
        var knob = GuideLayout.Knob(canvas, layer, pattern.Size.Y);
        ui.DrawRect(knob.Center, knob.Size, Ink);
        ui.DrawRect(knob.Center, knob.Size - new Vector2(2f * texel), ui.IsHovered(knob.Center, knob.Size) ? Mark : Paper);
        using var _ = ui.UseFont(UiFont.Body);
        var plan = GuideLayout.Plan(canvas);
        var text = ui.IsHovered(plan.Center, plan.Size) ? "Drag to turn it" : $"Top layer: {layer + 1} of {pattern.Size.Y}";
        ui.DrawTextCentered(text, track.Center.X, track.Bottom + 4f * texel, kit.Px(SmallPx), Ink);
    }
}
