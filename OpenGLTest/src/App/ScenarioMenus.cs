using System;
using System.IO;
using VoxelEngine.Player.Look;
using VoxelEngine.Saves;
using VoxelEngine.Settings;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Menus.Character;
using VoxelEngine.VisualTest;

namespace VoxelEngine.App;

/// <summary>
/// A visual scenario's menu op (<see cref="VisualTest.IScenarioUi.Menu"/>): it shows a main-menu page, the loading or
/// saving screen in place of the scripted world (<see cref="ShownScreen"/>, which Program's render reads), plays or
/// holds the loading screen's reveal over it, or opens the pause menu over it, and can first fill the menu with long made-up entries so a shot shows how each page copes
/// with long text. Nothing here is saved. Built by Program for a scenario run; main thread only.
/// </summary>
internal sealed class ScenarioMenus(MenuInput menuInput, MainMenuController controller, LoadingScreenView loading)
{
    private readonly MainMenuView menu = controller.View;

    /// <summary>The screen Program draws instead of the world (<see cref="AppScreen.Menu"/> or
    /// <see cref="AppScreen.Loading"/>), null while the world shows.</summary>
    internal AppScreen? ShownScreen { get; private set; }

    /// <summary>Where the run's pause menu keeps its backdrop snapshot: the scripted world has no save folder.</summary>
    internal static string SnapshotPath { get; } = Path.Combine(Path.GetTempPath(), "voxel-scenario-backdrop.png");

    internal void Show(string page, bool sample, string? backdrop, string? tab, float? progress, CharacterPageStep? character)
    {
        if (sample)
            FillSample();
        if (tab != null && page != "character")
            menuInput.ShowSettingsTab(Array.FindIndex(SettingsRows.Tabs, t => t.Name.Equals(tab, StringComparison.OrdinalIgnoreCase)));
        if (backdrop != null)
            menu.BackdropPath = backdrop == "snapshot" && File.Exists(SnapshotPath) ? SnapshotPath : null;
        Close();
        switch (page)
        {
            case "close":
                return;
            case "pause":
                menuInput.SetPauseMenu(PauseMenuPage.Main);
                return;
            case "pause-settings":
                menuInput.SetPauseMenu(PauseMenuPage.Settings);
                return;
            case "borderless-settings":
                // The page as it is with that mode picked: a scripted window itself never changes its mode
                GameSettings.WindowMode = WindowMode.Borderless;
                menuInput.ShowSettingsTab(0);
                menuInput.SetPauseMenu(PauseMenuPage.Settings);
                return;
            case "restart-prompt":
                menuInput.SetPauseMenu(PauseMenuPage.Settings);
                menuInput.ShowRestartPrompt(RendererChoice.Running == RendererKind.OpenGl ? RendererKind.Vulkan : RendererKind.OpenGl);
                return;
            case "loading" or "saving":
                loading.Begin(page == "loading" ? LoadingScreenKind.Loading : LoadingScreenKind.Saving,
                    SampleWorldName,
                    page == "loading" ? "Generating the terrain around the spawn point..." : "Saving the world...",
                    menu.BackdropPath);
                loading.Update(0.42f, false, 1f);
                ShownScreen = AppScreen.Loading;
                return;
            case "reveal":
                // Over the world, as after a real load: Program's update runs it from here
                loading.Begin(LoadingScreenKind.Loading, SampleWorldName, "Loading world...", menu.BackdropPath);
                loading.HoldRevealAt(progress);
                return;
        }

        if (page == "character")
        {
            ShowCharacter(tab, character);
            return;
        }

        menu.Page = page switch
        {
            "main" => MainMenuPage.Main,
            "worlds" => MainMenuPage.Worlds,
            "create" => MainMenuPage.Create,
            "edit" => MainMenuPage.Edit,
            "confirm-delete" => MainMenuPage.ConfirmDelete,
            "settings" => MainMenuPage.Settings,
            "multiplayer" => MainMenuPage.Multiplayer,
            "add-server" => MainMenuPage.AddServer,
            "direct-connect" => MainMenuPage.DirectConnect,
            "confirm-delete-server" => MainMenuPage.ConfirmDeleteServer,
            "host" => MainMenuPage.Host,
            _ => throw new InvalidOperationException($"unknown menu page '{page}'."),
        };
        if (menu.SelectedRow < 0 && menu.Worlds.Count > 0) menu.SelectedRow = 0;
        if (menu.SelectedServerRow < 0 && menu.Servers.Count > 0) menu.SelectedServerRow = 0;
        ShownScreen = AppScreen.Menu;
    }

    // The character page over the scenario's own look, on a tab and posed as asked
    private void ShowCharacter(string? tab, CharacterPageStep? step)
    {
        controller.OpenCharacter();
        ShownScreen = AppScreen.Menu;
        if (Enum.TryParse<CharacterCategory>(tab, ignoreCase: true, out var category)) controller.Character.Show(category);
        if (step == null) return;
        var page = menu.Character;
        if (step.Style != null) ClickCharacter(CharacterHitKind.Tile, TileOf(page, step.Style));
        if (step.Body != null) ClickCharacter(CharacterHitKind.BodyType, (int)Enum.Parse<BodyType>(step.Body, ignoreCase: true));
        if (step.Bust is { } bust) ClickCharacter(CharacterHitKind.Bust, bust);
        if (step.Side != null) ClickCharacter(CharacterHitKind.EyewearSide, step.Side == "left" ? 0 : 1);
        if (step.TwoColors) ClickCharacter(CharacterHitKind.EyeColors, 1);
        if (step.ClosedEye is { } closed) ClickCharacter(CharacterHitKind.ClosedEye, closed);
        foreach (var id in step.Scars ?? [])
        {
            var scar = Scars.Find(id) ?? throw new InvalidOperationException($"there is no scar '{id}'.");
            ClickCharacter(CharacterHitKind.ScarRegion, (int)scar.Region);
            ClickCharacter(CharacterHitKind.Tile, TileOf(page, id));
        }
        if (step.Region != null) ClickCharacter(CharacterHitKind.ScarRegion, (int)Enum.Parse<ScarRegion>(step.Region, ignoreCase: true));
        if (step.Accent) ClickCharacter(CharacterHitKind.Part, 1);
        if (step.Yaw != null || step.Zoom != null) page.Turntable.Hold(step.Yaw ?? page.Turntable.Yaw, step.Zoom ?? 1f);
        if (step.Rows != 0f) menuInput.Character.Scroll(step.Rows);
        if (step.Hex != null)
        {
            page.HexFocused = true;
            page.Picker.Hex.Set(step.Hex);
            controller.Character.ReadHex();
        }
        if (step.Default) ClickCharacter(CharacterHitKind.DefaultColor);
        if (step.Randomize) ClickCharacter(CharacterHitKind.Randomize);
        if (step.Leave) ClickCharacter(CharacterHitKind.Back);
    }

    private void ClickCharacter(CharacterHitKind kind, int index = -1) => controller.Character.Click(new CharacterHit(kind, index));

    private static int TileOf(CharacterView page, string style)
    {
        for (var i = 0; i < page.Options.Count; i++)
            if (page.Options[i].Style == style) return i;
        throw new InvalidOperationException($"the {page.Category} tab has no style '{style}'.");
    }

    private string SampleWorldName => menu.Worlds.Count > 0 ? menu.Worlds[0].Name : "New World";

    // Puts the world back: no menu page, no pause menu, no loading screen
    private void Close()
    {
        ShownScreen = null;
        menuInput.SetPauseMenu(PauseMenuPage.Closed);
        loading.Finish();
    }

    // Long names and addresses in every list and field, and a long notice, so the shots stress the layout
    private void FillSample()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        menu.Worlds.Clear();
        string[] worlds =
        [
            "The Endless Copper Valley Of Forgotten Kings", "Home", "Sky Islands Survival (hardcore attempt 3)",
            "Building Test", "A World Whose Name Fills The Whole Field",
        ];
        for (var i = 0; i < worlds.Length; i++)
        {
            var directory = Path.Combine(Path.GetTempPath(), $"sample-{i}");
            // Some rows with the run's own snapshot, some without one
            if (i % 2 == 0 && File.Exists(SnapshotPath))
                File.Copy(SnapshotPath, Path.Combine(Directory.CreateDirectory(directory).FullName, WorldBackdrop.FileName), true);
            menu.Worlds.Add(new WorldInfo($"sample-{i}", worlds[i], 1234567 * (i + 1), now - i * 86_400_000L,
                now - i * 3_600_000L, 1, directory));
        }
        menu.Servers.Clear();
        menu.Servers.Add(new ServerInfo("s0", "The Unreasonably Long Community Server Name",
            "play.a-very-long-hostname-for-testing.example.net", 25565, now));
        menu.Servers.Add(new ServerInfo("s1", "Friends", "192.168.1.20", 41234, now - 86_400_000L));
        menu.Servers.Add(new ServerInfo("s2", "Creative Build Server", "build.example.org", 41234, 0));
        menu.Name.Set("A World Whose Name Fills The Whole Field");
        menu.Seed.Set("-2147483648");
        menu.ServerName.Set("The Unreasonably Long Community Server Name");
        menu.Address.Set("play.a-very-long-hostname-for-testing.example.net:25565");
        menu.PlayerName.Set("SomeoneWithALongName");
        menu.Notice = "Could not reach play.a-very-long-hostname-for-testing.example.net: the connection timed out.";
        menu.SelectedRow = 0;
        menu.SelectedServerRow = 0;
    }
}
