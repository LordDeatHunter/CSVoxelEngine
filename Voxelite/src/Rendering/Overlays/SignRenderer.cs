using VoxelEngine.Simulation.Signs;
using VoxelEngine.UI;
using VoxelEngine.UI.Sign;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>The sign's edit screen (<see cref="SignView"/>, laid out by <see cref="SignLayout"/>): a title, the alignment
/// buttons (the picked one lit), a field a line, a hint and DONE. Render thread only.</summary>
internal sealed class SignRenderer(UIRenderer ui)
{
    internal void Draw(SignView view, float timeSeconds)
    {
        var canvas = ui.ScreenSize;
        ui.DrawPanelFrame(SignLayout.Panel(canvas));
        var title = SignLayout.Title(canvas);
        ui.DrawTextCenteredY("SIGN", title.Left, title.Center.Y, ui.HeadScale, AccentAmber);
        foreach (var align in SignLayout.Aligns)
            ui.Bevel.Chip(SignLayout.AlignButton(align, canvas), LabelOf(align), on: align == view.Align);
        for (var i = 0; i < view.Fields.Length; i++)
        {
            var field = SignLayout.Field(i, canvas);
            ui.DrawInputField(field.Center, field.Size, view.Fields[i], focused: i == view.Line, "", timeSeconds);
        }
        using (ui.UseFont(UiFont.Body))
            ui.TextBlocks.Draw("Enter goes to the next line", SignLayout.Hint(canvas), ui.CountScale, TextDim, middle: true);
        ui.Bevel.Button(SignLayout.DoneButton(canvas), "DONE", true, ReadyGreen);
    }

    private static string LabelOf(SignAlign align) => align switch
    {
        SignAlign.Left => "LEFT",
        SignAlign.Right => "RIGHT",
        _ => "CENTER",
    };
}
