using VoxelEngine.UI.Waystone;
using Xunit;

namespace VoxelEngine.Tests.UI.Waystone;

public sealed class WaystoneViewTests
{
    private static readonly (int X, int Y, int Z) Here = (0, 10, 0);

    [Fact]
    public void OnlyTheFirstDiscovererMayRenameAndTheDialogStartsFromTheCurrentName()
    {
        var view = new WaystoneView();
        view.ShowDiscovery(Here, "Kafuziro", canRename: false);
        Assert.False(view.BeginRename());
        Assert.Equal(WaystonePage.Discovered, view.Page);

        view.ShowDiscovery(Here, "Kafuziro", canRename: true);
        Assert.True(view.BeginRename());
        Assert.Equal(WaystonePage.Rename, view.Page);
        Assert.True(view.HasFocusedField);
        Assert.Equal("Kafuziro", view.RenameField.Text);

        // Typing replaces the selected name; a blank name cannot be saved
        view.RenameField.TryAppend(' ');
        Assert.False(view.CanSubmitRename);
        view.RenameField.TryAppend('H');
        Assert.True(view.CanSubmitRename);

        view.FinishRename("Home");
        Assert.Equal(WaystonePage.Discovered, view.Page);
        Assert.Equal("Home", view.Name);
    }
}
