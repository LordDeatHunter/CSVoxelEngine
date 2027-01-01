using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Steps;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The steps popup (<see cref="RecipeStepsView"/>, laid out by <see cref="RecipeStepsLayout"/>): a box per step with its
/// station, what to do, where, and what goes in; the ones behind the player ticked, the next one lit. Render thread only.
/// </summary>
internal sealed class RecipeStepsRenderer(GL gl, UIRenderer ui)
{
    private const float CountCapHeight = 11f;
    private const float LineOffset = 11f;
    private const float ProgressWidth = 60f;

    internal void Draw(RecipeStepsView view, float time, float headingDegrees)
    {
        if (view.Plan is not { } plan) return;
        // The blocks drawn in the list under the popup must not show through its own
        ui.ClearDepthForOverlay();
        var layout = new RecipeStepsLayout(ui.ScreenSize, plan.Rows.Count);
        ui.DrawPanelFrame(layout.Panel);
        var title = ui.FitLine($"HOW TO MAKE: {Inventory.DisplayName(plan.ItemId).ToUpperInvariant()}", ui.CountScale, layout.Title.Size.X - Space.Sm);
        ui.DrawTextCenteredY(title.Text, layout.Title.Left + Space.Sm, layout.Title.Center.Y, title.Scale, AccentAmber);

        var list = layout.List;
        var offset = layout.Clamp(view.Scroll.Shown);
        var next = plan.Next;
        var (sx, sy, sw, sh) = UiCanvas.ScissorRect(new Vector2(list.Left, list.Top) + ui.OverlayOffset, list.Size,
            ui.Scale, ui.WindowSize, ui.FramebufferSize);
        gl.Enable(EnableCap.ScissorTest);
        gl.Scissor(sx, sy, (uint)sw, (uint)sh);
        try
        {
            for (var i = 0; i < plan.Rows.Count; i++)
            {
                var box = layout.Row(i, offset);
                if (box.Bottom > list.Top && box.Top < list.Bottom)
                    DrawStep(plan.Rows[i], box, i == next, time, headingDegrees);
            }
        }
        finally
        {
            gl.Disable(EnableCap.ScissorTest);
        }
        ui.Bevel.Scroll(list, layout.Track, layout.Height, list.Size.Y, offset, InventoryPanelRenderer.ListWell);
    }

    private void DrawStep(StepRow step, UiRect box, bool next, float time, float headingDegrees)
    {
        ui.Bevel.Card(box);
        if (next)
        {
            ui.DrawRect(box.Center, box.Size, SelectedBackground);
            ui.DrawBorder(box.Center, box.Size, Border.Standard, AccentAmber);
        }

        DrawNode(RecipeStepsLayout.Icon(box), step.IconId != 0 ? step.IconId : step.Node, time, headingDegrees);
        var (left, width) = RecipeStepsLayout.Text(box, step);
        var hasLine = step.Line.Length > 0 || step.AnyKind;
        using (ui.UseFont(UiFont.Body))
        {
            var titleWidth = width;
            if (!step.Done && step.Have > 0)
            {
                titleWidth -= ProgressWidth;
                var have = ui.FitLine($"{step.Have}/{step.Need}", ui.CountScale, ProgressWidth);
                ui.DrawTextCenteredY(have.Text, left + width - ui.TextWidth(have.Text, have.Scale), box.Center.Y - (hasLine ? LineOffset : 0f),
                    have.Scale, AccentAmber);
            }
            var title = ui.FitLine(step.Title, ui.CountScale, titleWidth);
            ui.DrawTextCenteredY(title.Text, left, box.Center.Y - (hasLine ? LineOffset : 0f), title.Scale,
                step.Done || !next ? Paint : Rgba.White);
            if (hasLine)
            {
                var text = !step.AnyKind ? step.Line : step.Line.Length > 0 ? $"any kind: {step.Line}" : "any kind will do";
                var line = ui.FitLine(text, ui.CountScale, width);
                ui.DrawTextCenteredY(line.Text, left, box.Center.Y + LineOffset, line.Scale, step.Done ? ReadyGreen : TextDim);
            }
        }

        for (var i = 0; i < step.Parts.Count; i++)
        {
            var part = step.Parts[i];
            var rect = RecipeStepsLayout.Part(box, step, i);
            DrawNode(rect, part.Node, time, headingDegrees);
            using var _ = ui.UseFont(StepWay.IsMolten(part.Node) ? UiFont.Body : UiFont.Display);
            var count = ui.FitLine(part.Count.ToString(), ui.CapHeightScale(CountCapHeight), rect.Size.X + 10f);
            ui.DrawTextCenteredY(count.Text, rect.Right + 5f - ui.TextWidth(count.Text, count.Scale),
                rect.Bottom - CountCapHeight * 0.5f + 3f, count.Scale, Rgba.White);
        }
        if (step.Ways.Count > 1)
        {
            var flip = RecipeStepsLayout.Flip(box);
            ui.Bevel.InlineButton(flip, SlotBorderColor);
            using var _ = ui.UseFont(UiFont.Body);
            var label = ui.FitLine($"{step.Ways.Count} WAYS", ui.CountScale, flip.Size.X - 2f * Space.Sm);
            ui.DrawTextMiddle(label.Text, flip.Center, label.Scale, AccentAmber);
        }
        if (step.Done) DrawTick(RecipeStepsLayout.Tick(box).Center);
    }

    private void DrawNode(UiRect rect, int node, float time, float headingDegrees)
    {
        if (!StepWay.IsMolten(node))
        {
            ui.DrawIdIcon(rect.Center, rect.Size.X, (ushort)node, headingDegrees, time);
            return;
        }
        // A liquid has no item: a drop of its color in a dark well
        var ramp = ContentRegistry.MoltenMaterialById((byte)(node - AspectMaking.MaterialBase))!.Ramp;
        var size = rect.Size * 0.7f;
        ui.DrawRect(rect.Center, size + new Vector2(4f), ramp[0]);
        ui.DrawRect(rect.Center, size, ramp[^2]);
        ui.DrawRect(rect.Center - size * new Vector2(0.2f, 0.25f), size * new Vector2(0.35f, 0.2f), ramp[^1]);
    }

    // A pixel tick: a short stroke down, a long one up
    private void DrawTick(Vector2 center)
    {
        const float dot = 3f;
        for (var i = -3; i <= 4; i++)
            ui.DrawRect(center + new Vector2(i, i < -1 ? i + 3 : 1 - i) * dot, new Vector2(dot, dot * 2f), ReadyGreen);
    }
}
