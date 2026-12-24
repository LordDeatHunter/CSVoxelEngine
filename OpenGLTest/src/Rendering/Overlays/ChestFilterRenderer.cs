using VoxelEngine.UI;
using VoxelEngine.UI.ChestFilter;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>The magnifying glass's search screen (<see cref="ChestFilterView"/>, laid out by
/// <see cref="ChestFilterLayout"/>). Render thread only.</summary>
internal sealed class ChestFilterRenderer(UIRenderer ui)
{
    internal void Draw(ChestFilterView view, float timeSeconds)
    {
        var canvas = ui.ScreenSize;
        ui.DrawPanelFrame(ChestFilterLayout.Panel(canvas));
        var title = ChestFilterLayout.Title(canvas);
        ui.DrawTextCenteredY("SEARCH CHESTS", title.Left, title.Center.Y, ui.HeadScale, AccentAmber);
        var field = ChestFilterLayout.Field(canvas);
        ui.DrawInputField(field.Center, field.Size, view.Field, focused: true, "Item name", timeSeconds);
        using (ui.UseFont(UiFont.Body))
            ui.TextBlocks.Draw("Nearby chests without a match go dark", ChestFilterLayout.Hint(canvas), ui.CountScale, TextDim,
                middle: true);
        ui.Bevel.Button(ChestFilterLayout.ClearButton(canvas), "CLEAR", true, SlotBorderColor);
        ui.Bevel.Button(ChestFilterLayout.ConfirmButton(canvas), "CONFIRM", true, ReadyGreen);
    }
}
