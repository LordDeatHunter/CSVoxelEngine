using VoxelEngine.Content;
using VoxelEngine.UI;

namespace VoxelEngine.App.Navigation;

/// <summary>
/// The clock's input: a crouched right-click with it in the main hand switches between its hands and its sun and moon disc,
/// wherever it points. The face is this player's own view, saved with the settings, so a server hears nothing.
/// </summary>
internal static class ClockInput
{
    /// <summary>Whether the clock is in the player's main hand.</summary>
    internal static bool HoldsClock(World w) =>
        w.Inventory.HeldItem is { } held && held.Id == ContentRegistry.RequireItem("clock").Id;

    /// <summary>Shows the other face and saves the choice.</summary>
    internal static void SwitchFace()
    {
        GameSettings.ClockShowsDisc = !GameSettings.ClockShowsDisc;
        GameSettings.Save();
    }
}
