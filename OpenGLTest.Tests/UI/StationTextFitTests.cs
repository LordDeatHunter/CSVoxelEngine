using System.Collections.Generic;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI;
using VoxelEngine.UI.Forge;
using VoxelEngine.UI.Groups;
using VoxelEngine.UI.Map;
using VoxelEngine.UI.SideConfig;
using VoxelEngine.UI.Waypoints;
using VoxelEngine.UI.Waystone;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI;

/// <summary>
/// No station screen's button label is shrunk or cut: every fixed label fits its button at full size in the display
/// font, measured with the game's real fonts (<see cref="UiFonts"/>).
/// </summary>
public sealed class StationTextFitTests
{
    private static IEnumerable<(string Label, UiRect Button)> Buttons()
    {
        var screen = UiCanvas.ReferenceSize;
        foreach (var role in SideConfigLayout.RoleOrder)
            yield return (SideConfigRenderer.LabelOf(role), SideConfigLayout.RoleButton(0, 0, screen));
        foreach (var label in new[] { "LINKED", "CUT" })
            yield return (label, SideConfigLayout.Toggle(0, screen));
        yield return ("CLOSE", SideConfigLayout.CloseButton(screen));
        yield return ("SIDES", SideConfigLayout.RecipeButton(screen));
        yield return ("CONFIRM", WaystoneLayout.ConfirmButton(screen, canRename: true));
        yield return ("RENAME", WaystoneLayout.RenameOk(screen));
        yield return ("CANCEL", WaystoneLayout.RenameCancel(screen));
        yield return ("WAYPOINTS", MapLayout.WaypointsButton(screen));
        yield return ("CREATE", WaypointLayout.OkButton(screen));
        yield return ("CANCEL", WaypointLayout.CancelButton(screen));
        yield return ("GROUP *", GroupLayout.Button(screen));
        yield return ("CREATE GROUP", GroupLayout.CreateButton(screen));
        yield return ("JOIN", GroupLayout.JoinButton(screen));
        yield return ("LEAVE GROUP", GroupLayout.LeaveButton(screen));
        yield return ("CLOSE", GroupLayout.CloseButton(screen));
        yield return ("CLOSE", ForgeLayout.CloseButton(screen));
    }

    [Fact]
    public void EveryStationButtonLabelFitsItsButtonAtFullSize()
    {
        var scale = UiFonts.CountScale;
        foreach (var (label, button) in Buttons())
            Assert.True(UiFonts.DisplayWidth(label, scale) <= UiFonts.ButtonLabelRoom(button.Size.X),
                $"'{label}' does not fit a {button.Size.X}-wide button");
    }
}
