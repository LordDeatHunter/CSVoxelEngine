using System.Numerics;

namespace VoxelEngine.VisualTest;

/// <summary>
/// What a visual scenario may do to the live UI, so the director drives panels the way input would without
/// holding the app's input components. Implemented by the app (<c>Program</c> builds it from its own
/// components); every method throws <see cref="System.InvalidOperationException"/> when the UI cannot do it.
/// </summary>
public interface IScenarioUi
{
    /// <summary>Opens or closes the [E] panel.</summary>
    void SetPanelOpen(bool open);

    /// <summary>Opens the [E] panel on its crafting page, as a click on a workbench does.</summary>
    void OpenCraftingPage();

    /// <summary>Switches the [E] panel to a tab by name (<c>blocks</c>, <c>tools</c>, <c>misc</c>, <c>gear</c>, <c>crafting</c>).</summary>
    void SelectTab(string tab);

    /// <summary>Types into the [E] panel's search field, first emptying it when <paramref name="clear"/> is set.</summary>
    void TypeSearch(string text, bool clear);

    /// <summary>Clicks a listed row of the [E] panel, 0-based.</summary>
    void PickRow(int row);

    /// <summary>Holds the pointer at a canvas point for hover (tooltips, hovered rows), or null to give it back
    /// to the mouse.</summary>
    void SetPointer(Vector2? canvasPoint);

    /// <summary>Opens or closes the circle screen; opening needs a staff in hand. <paramref name="slot"/> (0-based)
    /// shows that slot of the staff instead of the selected one.</summary>
    void SetCircleOpen(bool open, int? slot);

    /// <summary>Writes an aspect (by id) into the player's study as learned, as enough scans would.</summary>
    void LearnAspect(string aspect);

    /// <summary>Lays an orb of an aspect (by id) into a place of the open circle screen (-1 the heart, 0 to 3 the
    /// ring, null the first free one); throws when the screen refuses it.</summary>
    void PlaceOrb(string aspect, int? place);

    /// <summary>Presses the open circle screen's BIND button; throws when the bind is refused (a press that only
    /// asks about a used slot is not a refusal).</summary>
    void BindSpell();

    /// <summary>Opens the chest at a cell (the [E] list opens beside it); throws when the cell is not a chest in reach.</summary>
    void OpenChest(int x, int y, int z);

    /// <summary>Opens the nearest chest cart's chest, as a right-click on it does; throws when none is in reach.</summary>
    void OpenCartChest();

    /// <summary>Opens the chests of the nearest animal that carries some, as a right-click on them does; throws when none is
    /// in reach.</summary>
    void OpenMountChests();

    /// <summary>Closes the chest panel.</summary>
    void CloseChest();

    /// <summary>Right-clicks the held or aimed lantern, then opens its fuel panel.</summary>
    void OpenLantern();

    /// <summary>Clicks a row of the open chest's list, 0-based: it moves one unit (the whole slot when
    /// <paramref name="all"/>) into the inventory.</summary>
    void PickChestRow(int row, bool all);

    /// <summary>Drives the "how many?" popup as a player's ctrl-click or Ctrl+Q does: <c>take</c> a chest row,
    /// <c>deposit</c> or <c>throw</c> an inventory list row (0-based <paramref name="row"/>, opened at the scripted
    /// pointer), <c>type</c> the digits of <paramref name="text"/>, <c>press</c> one of its buttons (<c>one</c>,
    /// <c>half</c>, <c>all</c>, <c>cancel</c>, <c>confirm</c>) or <c>wheel</c> it <paramref name="row"/> notches up
    /// (down when negative).</summary>
    void Amount(string action, int row, string? text);

    /// <summary>Works the [E] panel at the scripted pointer as a player's hand does: <c>press</c> and <c>release</c> the left
    /// button (a drag when the pointer moved between them), <c>click</c> it with the keys <paramref name="hold"/> names
    /// (<c>shift</c>, <c>ctrl</c> or null), or press the number <c>key</c> of hotbar slot <paramref name="slot"/> (0-based).</summary>
    void PanelInput(string action, string? hold, int slot);

    /// <summary>
    /// Drives the waystone screen: <c>open</c> right-clicks the waystone at <paramref name="cell"/> (discovering it),
    /// <c>confirm</c> and <c>rename</c> press the popup's buttons, <c>type</c> types <paramref name="text"/> into the
    /// focused field, <c>submit</c> saves the rename, <c>back</c> is Escape, <c>close</c> closes, and <c>teleport</c>
    /// clicks list row <paramref name="row"/> (0-based).
    /// </summary>
    void Waystone(string action, Vector3? cell, string? text, int row);

    /// <summary>
    /// Drives the anvil's recipe list: <c>open</c> opens it on the anvil at <paramref name="cell"/> (a smithing hammer
    /// in hand and a metal stack on the anvil, as a right-click needs), <c>pick</c> clicks recipe card
    /// <paramref name="card"/> (0-based) and <c>close</c> closes it.
    /// </summary>
    void Forge(string action, Vector3? cell, int card);

    /// <summary>
    /// Drives the fishing rod's bait menu: <c>menu</c> opens it (a rod in hand, as a crouched right-click needs) and
    /// <c>bait</c> picks the bait item named <paramref name="item"/> (a file name) in it.
    /// </summary>
    void Fish(string action, string? item);

    /// <summary>
    /// Drives the Codex Arcana or Field Guide in hand: <c>hold</c> and <c>release</c> are its scan button, <c>menu</c> opens its menu on
    /// the page named <paramref name="text"/> and <c>close</c> closes it, <c>aspect</c> chooses the aspect with that id,
    /// <c>study</c> studies the inventory item of that name, <c>rename</c> names the spell at <paramref name="row"/>
    /// (1-based) and <c>discover</c> writes the spell circle with that text form into the study. On the guide's pages, in
    /// either book: <c>guide</c> turns to <paramref name="section"/> and the page of the thing named, <c>search</c> types,
    /// <c>layer</c> shows layer <paramref name="row"/> (1-based), <c>notes</c> turns a structure's page over, <c>show</c>
    /// presses its SHOW IN WORLD button, <c>fix</c> right-clicks the block looked at and <c>meet</c> notes that creature as hit.
    /// </summary>
    void Book(string action, string? section, string? text, int row);

    /// <summary>A big machine's ghost: "show" gives the one of <paramref name="block"/> as picking its row in the crafting
    /// list does, "place" sets it down where the player looks.</summary>
    void Site(string action, string? block);

    /// <summary>
    /// Drives the wrench's side configuration: <c>open</c> opens it on the pipe or machine at <paramref name="cell"/> (a
    /// wrench in hand, as a right-click needs), <c>set</c> gives side <paramref name="face"/> (0-based,
    /// <c>SideRoles.Faces</c> order) the role named <paramref name="role"/> (pull, push, both or none) and the connection
    /// <paramref name="linked"/>, and <c>close</c> closes it.
    /// </summary>
    void SideConfig(string action, Vector3? cell, int face, string? role, bool linked, string? port);

    /// <summary>
    /// Drives a crafting station's window of tools: <c>open</c> opens it on the station half at <paramref name="cell"/>,
    /// <c>hover</c> rests the pointer on slot <paramref name="slot"/> (0-based), <c>take</c> takes that slot's tool and
    /// <c>close</c> closes it.
    /// </summary>
    void StationTools(string action, Vector3? cell, int slot);

    /// <summary>
    /// Drives the orb table's screen: <c>open</c> opens it on the table at <paramref name="cell"/>, <c>pick</c> sets the
    /// aspect with id <paramref name="name"/> (null clears it), <c>infuse</c> presses INFUSE (<paramref name="count"/> 0
    /// stops), <c>put</c> puts <paramref name="count"/> (0 for all) of the first carried orb on, <c>take</c> takes them off
    /// (<paramref name="name"/> empties, filled or partial), <c>ask</c> opens the "how many?" popup on the empties and
    /// <c>close</c> closes it.
    /// </summary>
    void OrbTable(string action, Vector3? cell, string? name, int count);

    /// <summary>
    /// Drives the chat input: <c>type</c> opens the chat if it is closed and types <paramref name="text"/>, <c>tab</c>
    /// and <c>backtab</c> press Tab and Shift+Tab (the command autocomplete), <c>send</c> presses Enter and
    /// <c>close</c> closes it.
    /// </summary>
    void Chat(string action, string? text);

    /// <summary>
    /// Drives the [P] quest book: <c>open</c> and <c>close</c> it, <c>page</c> opens the page whose id is
    /// <paramref name="quest"/>, <c>select</c> goes to visible quest <paramref name="quest"/> (its page, centered, with its
    /// details), <c>click</c> clicks its node on the open page (a gateway opens the other page it stands on),
    /// <c>complete</c> completes unlocked quest <paramref name="quest"/> as if its requirements were met (its toast and its children follow), <c>equip</c> equips quest <paramref name="quest"/> as the details
    /// panel's EQUIP does (its requirements then ride under the minimap), <c>zoom</c> multiplies the zoom by
    /// <paramref name="factor"/> about
    /// canvas point <paramref name="point"/> (the center when null) and <c>pan</c> drags the book by <paramref name="point"/>.
    /// </summary>
    void Quests(string action, string? quest, float factor, Vector2? point);

    /// <summary>
    /// Drives the [M] map screen: <c>open</c> and <c>close</c> it, <c>zoom</c> multiplies the zoom by
    /// <paramref name="factor"/> about canvas point <paramref name="point"/> (the center when null), <c>pan</c> drags the
    /// map by <paramref name="point"/>, <c>center</c> presses CENTER, and <c>square</c> or <c>round</c> sets the
    /// minimap's shape (saved with the settings, as the screen's toggle does), <c>teleport</c> right-clicks the canvas
    /// point <paramref name="point"/> as a creative player does, and <c>group</c> opens or closes the group
    /// card as its GROUP button does.
    /// </summary>
    void Map(string action, float factor, Vector2? point);

    /// <summary>
    /// Drives the waypoint UI over the open map screen: <c>create</c> double-clicks canvas point <paramref name="point"/>
    /// (the center when null), <c>name</c> puts <paramref name="text"/> into the popup, <c>color</c> picks palette color
    /// <paramref name="row"/>, <c>confirm</c> and <c>back</c> are Enter and Escape, <c>list</c> presses WAYPOINTS,
    /// <c>search</c> types <paramref name="text"/> into its search field, and <c>show</c>, <c>share</c>, <c>edit</c> and
    /// <c>delete</c> click row <paramref name="row"/> (0-based) or its button once. <c>take</c> clicks the newest waypoint
    /// card in the chat log, with the map open or not.
    /// </summary>
    void Waypoint(string action, string? text, int row, Vector2? point);

    /// <summary>
    /// Drives the compass's panel: <c>open</c> (a compass in the main hand), <c>toggle</c> flips the switch of the icon kind
    /// <paramref name="kind"/> for this run only, with the panel up or not, and <c>close</c>.
    /// </summary>
    void Compass(string action, string? kind);

    /// <summary>
    /// Shows a menu page (one of <see cref="VisualScenario.MenuPages"/>) in place of the world, or <c>close</c> to put
    /// the world back. With <paramref name="sample"/> the menu's lists, fields and notice are filled with long
    /// made-up entries first (in memory only), so a shot shows how the page copes with long text. A
    /// <paramref name="backdrop"/> of <c>snapshot</c> puts the snapshot the run's pause menu took behind the menu, <c>none</c>
    /// none (black); null leaves it as it was. A <paramref name="tab"/> (<c>general</c> or <c>graphics</c>) picks the
    /// settings page's tab, or the character page's (<see cref="VisualScenario.MenuTabs"/>); null leaves it as it was.
    /// <paramref name="character"/> says what else to show of the character page. The <c>reveal</c> page shows the loading screen over the world and
    /// lets its tiles vanish: held at <paramref name="progress"/> of the reveal for a still, or played when that is null.
    /// </summary>
    void Menu(string page, bool sample, string? backdrop, string? tab, float? progress, CharacterPageStep? character);
}
