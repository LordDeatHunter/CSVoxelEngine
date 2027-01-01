using System.Collections.Generic;
using VoxelEngine.Networking;
using VoxelEngine.Rendering.Overlays.Menus;
using VoxelEngine.Saves;
using VoxelEngine.UI.Menus.Character;

namespace VoxelEngine.UI.Menus;

/// <summary>Which main-menu page is showing (the menu the game boots to, with no world loaded).</summary>
public enum MainMenuPage
{
    Main,
    Worlds,
    Create,
    Edit,
    ConfirmDelete,
    Settings,
    Multiplayer,
    AddServer,
    DirectConnect,
    ConfirmDeleteServer,
    Host,
    Character,
}

/// <summary>What a click on the main menu landed on.</summary>
public enum MainMenuHitKind
{
    None,
    Start,
    Multiplayer,
    Character,
    Settings,
    Exit,
    Back,
    Create,
    Play,
    Edit,
    Delete,
    ConfirmDelete,
    CancelDelete,
    NameField,
    SeedField,
    Confirm,
    AddServer,
    DirectConnect,
    Connect,
    DeleteServer,
    ServerNameField,
    AddressField,
    ConfirmDeleteServer,
    CancelDeleteServer,
    OpenHost,
    HostWorld,
    PortField,
    ToggleUpnp,
    PlayerNameField,
    SavePlayerName,
}

/// <summary>
/// A main-menu hit: its kind plus, for the per-world PLAY / EDIT / DELETE buttons and the per-server
/// CONNECT / DELETE buttons, the row of <see cref="MainMenuView.Worlds"/> or
/// <see cref="MainMenuView.Servers"/> it belongs to (-1 otherwise).
/// </summary>
public readonly record struct MainMenuHit(MainMenuHitKind Kind, int Row = -1);

/// <summary>Which text field has keyboard focus on the create / edit / add-server pages.</summary>
public enum MenuField
{
    None,
    Name,
    Seed,
    ServerName,
    Address,
    Port,
    PlayerName,
}

/// <summary>
/// The four non-character keys the main menu reacts to, Silk-free so
/// <see cref="MainMenuController"/> can be driven by tests.
/// </summary>
public enum MenuKey
{
    Backspace,
    Tab,
    Enter,
    Escape,
}

/// <summary>What Program has to do after a main-menu click or key.</summary>
public enum MainMenuAction
{
    None,
    Play,
    Exit,
    Connect,
    Host,
}

/// <summary>A server the menu asked Program to connect to, until <see cref="MainMenuController.TakeConnectRequest"/>.</summary>
public readonly record struct ConnectTarget(string Name, ServerAddress Address);

/// <summary>A world the menu asked Program to host, until <see cref="MainMenuController.TakeHostRequest"/>: the
/// world, the port to listen on and whether to ask the router for a UPnP mapping.</summary>
public readonly record struct HostTarget(WorldInfo World, int Port, bool Upnp);

/// <summary>
/// Selection and text state of the main menu. Owned by Program's <see cref="MainMenuController"/>;
/// <see cref="MenuRenderer"/> only reads it.
/// </summary>
public sealed class MainMenuView
{
    /// <summary>Most characters the seed field accepts.</summary>
    public const int SeedMaxLength = 32;

    /// <summary>Most characters the server address field accepts.</summary>
    public const int AddressMaxLength = 64;

    /// <summary>Most digits the host page's port field accepts (65535).</summary>
    public const int PortMaxLength = 5;

    public MainMenuPage Page { get; set; } = MainMenuPage.Main;

    /// <summary>The worlds page's rows, as <see cref="WorldStore.List"/> returned them.</summary>
    public List<WorldInfo> Worlds { get; } = [];

    /// <summary>Whether the latest world-list read failed, so an empty failure is not shown as no worlds.</summary>
    internal bool WorldListFailed { get; set; }

    /// <summary>
    /// Raw scroll of the worlds list in canvas units; draw and hit-test clamp it on read with
    /// that frame's row count (<see cref="MenuListLayout.Scroll"/>), as the inventory does.
    /// </summary>
    public float ScrollOffset { get; set; }

    /// <summary>The row an edit or delete acts on, -1 for none.</summary>
    public int SelectedRow { get; set; } = -1;

    public WorldInfo? SelectedWorld =>
        SelectedRow >= 0 && SelectedRow < Worlds.Count ? Worlds[SelectedRow] : null;

    /// <summary>The multiplayer page's rows, as <see cref="ServerStore.List"/> returned them.</summary>
    public List<ServerInfo> Servers { get; } = [];

    /// <summary>Whether the latest multiplayer list could not be read.</summary>
    public bool ServerListFailed { get; set; }

    /// <summary>Raw scroll of the server list in canvas units, clamped like the worlds list.</summary>
    public float ServerScrollOffset { get; set; }

    /// <summary>The server row a delete acts on, -1 for none.</summary>
    public int SelectedServerRow { get; set; } = -1;

    public ServerInfo? SelectedServer =>
        SelectedServerRow >= 0 && SelectedServerRow < Servers.Count ? Servers[SelectedServerRow] : null;

    public TextFieldState Name { get; } = new(WorldNames.MaxNameLength);

    public TextFieldState Seed { get; } = new(SeedMaxLength);

    /// <summary>The add-server page's display name field.</summary>
    public TextFieldState ServerName { get; } = new(WorldNames.MaxNameLength);

    /// <summary>The add-server and direct-connect page's host[:port] field.</summary>
    public TextFieldState Address { get; } = new(AddressMaxLength);

    /// <summary>The host page's port, digits only; empty means <see cref="ServerAddress.DefaultPort"/>.</summary>
    public TextFieldState Port { get; } = new(PortMaxLength, digitsOnly: true);

    /// <summary>The multiplayer page's player-name field (<see cref="PlayerNames"/>), saved by its SAVE button.</summary>
    public TextFieldState PlayerName { get; } = new(PlayerNames.MaxLength);

    /// <summary>Whether the host page asks the router for a UPnP port mapping.</summary>
    public bool Upnp { get; set; }

    /// <summary>Whether the create page was opened from the host page, so CREATE hosts the new world.</summary>
    public bool CreateThenHost { get; set; }

    public MenuField Focus { get; set; }

    /// <summary>The character page.</summary>
    public CharacterView Character { get; } = new();

    public TextFieldState? FocusedField => Focus switch
    {
        _ when Page == MainMenuPage.Character => Character.HexFocused ? Character.Picker.Hex : null,
        MenuField.Name => Name,
        MenuField.Seed => Seed,
        MenuField.ServerName => ServerName,
        MenuField.Address => Address,
        MenuField.Port => Port,
        MenuField.PlayerName => PlayerName,
        _ => null,
    };

    /// <summary>
    /// One line shown under a list (a store error, the seed-lock message, a bad address); callers
    /// keep it short enough to fit the page, since it is fitted rather than wrapped.
    /// </summary>
    public string? Notice { get; set; }

    /// <summary>The snapshot the menu draws behind its cards (<see cref="WorldBackdrop.Latest"/>); null draws the look's floor.</summary>
    public string? BackdropPath { get; set; }

    /// <summary>True once PLAY and CREATE are refused for the rest of the process (seed locked).</summary>
    public bool WorldsLocked { get; set; }
}
