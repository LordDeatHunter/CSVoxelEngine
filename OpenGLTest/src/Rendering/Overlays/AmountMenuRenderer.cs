using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.InventoryPanel;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>The "how many?" popup (<see cref="AmountMenuView"/>, laid out by <see cref="AmountMenuLayout"/>): the item's
/// icon and name with the total, the slider, the count field, 1 / HALF / ALL, CANCEL and the confirm button named for
/// what it does, and the key hint. Render thread only.</summary>
internal sealed class AmountMenuRenderer(UIRenderer ui)
{
    internal void Draw(AmountMenuView view, float timeSeconds, float headingDegrees)
    {
        var canvas = ui.ScreenSize;
        var anchor = view.Anchor;
        ui.DrawPanelFrame(AmountMenuLayout.Panel(anchor, canvas), opaque: true);

        var header = AmountMenuLayout.Header(anchor, canvas);
        var icon = AmountMenuLayout.Icon(anchor, canvas);
        ui.DrawIdIcon(icon.Center, AmountMenuLayout.IconSize, view.Id, headingDegrees, timeSeconds);
        var total = view.Each > 1 ? $"of {view.Available}, {view.Each} each" : $"of {view.Available}";
        var totalWidth = ui.TextWidth(total, ui.CountScale);
        ui.DrawTextCenteredY(total, header.Right - totalWidth, header.Center.Y, ui.CountScale, TextDim);
        var nameLeft = icon.Right + AmountMenuLayout.Gap;
        var name = ui.FitText(Inventory.DisplayName(view.Id), ui.CountScale, header.Right - totalWidth - AmountMenuLayout.Gap - nameLeft);
        ui.DrawTextCenteredY(name, nameLeft, header.Center.Y, ui.CountScale, Rgba.White);

        ui.Bevel.Slider(AmountMenuLayout.SliderTrack(anchor, canvas), view.Fraction, AmountMenuLayout.KnobSize, view.SliderHeld);

        var field = AmountMenuLayout.Field(anchor, canvas);
        ui.Bevel.Field(field, focused: true);
        ui.DrawTextMiddle(view.Text.Length > 0 ? view.Text : "1", field.Center, ui.CountScale,
            view.Text.Length > 0 ? Rgba.White : TextDim);

        ui.Bevel.Button(AmountMenuLayout.QuickButton(0, anchor, canvas), "1", true, SlotBorderColor);
        ui.Bevel.Button(AmountMenuLayout.QuickButton(1, anchor, canvas), "HALF", true, SlotBorderColor);
        ui.Bevel.Button(AmountMenuLayout.QuickButton(2, anchor, canvas), "ALL", true, SlotBorderColor);
        ui.Bevel.Button(AmountMenuLayout.CancelButton(anchor, canvas), "CANCEL", true, SlotBorderColor);
        ui.Bevel.Button(AmountMenuLayout.ConfirmButton(anchor, canvas), $"{Verb(view.Purpose)} {view.Count * view.Each}", true, ReadyGreen);

        var hint = AmountMenuLayout.Hint(anchor, canvas);
        using (ui.UseFont(UiFont.Body))
            ui.DrawTextMiddle(ui.FitText("Enter confirms, Esc cancels", ui.CountScale, hint.Size.X),
                hint.Center, ui.CountScale, TextDim);
    }

    private static string Verb(AmountPurpose purpose) => purpose switch
    {
        AmountPurpose.Take => "TAKE",
        AmountPurpose.Deposit => "DEPOSIT",
        AmountPurpose.Make => "MAKE",
        _ => "THROW",
    };
}
