using VoxelEngine.Audio;
using VoxelEngine.Items;
using VoxelEngine.UI;
using VoxelEngine.UI.Look;

namespace VoxelEngine.App;

/// <summary>
/// Decides which look the interface wears (<see cref="UiTheme.Use"/>): the newest the player has reached
/// (<see cref="UI.InventoryPanel.Inventory.Age"/>, a client's from its server) or the one they picked in the settings, as far as
/// this player has reached it. An age reached in play is told in a line on the screen, and the look changes with it, once
/// nothing is being dragged or typed. The main menu keeps the look of the player last played. Main thread only.
/// </summary>
/// <param name="remembers">Whether ages reached go into the settings file (not in a scripted run).</param>
internal sealed class LookDirector(bool remembers)
{
    private World? _world;
    private MaterialAge _told;

    /// <summary>A frame of the main menu: no player, so the picked look, or the last player's.</summary>
    internal void UpdateMenu()
    {
        _world = null;
        UiTheme.Use(UiLook.Of(GameSettings.UiLook ?? GameSettings.LastAge));
    }

    /// <summary>A frame of play in <paramref name="world"/>; <paramref name="busy"/> while a drag or a typed field must not be
    /// disturbed.</summary>
    internal void Update(World world, bool busy)
    {
        var age = world.Inventory.Age;
        // What a player had reached when the world opened is no news
        var opened = !ReferenceEquals(world, _world);
        if (busy && !opened) return;
        if (opened)
        {
            _world = world;
            _told = age;
        }
        UiTheme.Use(UiLook.Of(GameSettings.UiLook is { } picked && picked < age ? picked : age));
        if (age > _told)
        {
            world.Hud.Toast.Show(UiLook.Of(age).Greeting);
            world.Sounds.Play(SfxLibrary.QuestCompleteGroup);
        }
        _told = age;
        Remember(age);
    }

    private void Remember(MaterialAge age)
    {
        if (!remembers || (GameSettings.LastAge == age && GameSettings.ReachedAge >= age)) return;
        GameSettings.LastAge = age;
        if (age > GameSettings.ReachedAge) GameSettings.ReachedAge = age;
        GameSettings.Save();
    }
}
