using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.App.Book;
using VoxelEngine.Audio;
using VoxelEngine.Content;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.Guide;

namespace VoxelEngine.App;

/// <summary>
/// The Codex Arcana or the Field Guide in hand. With the book in the main hand the right button is the book's alone, like a
/// rod's: held on a thing the codex scans it (<see cref="BookHold"/>, which also predicts and sends the scan when
/// connected), and a press on nothing or a short click opens the book's menu (<see cref="Menu"/>): its tabs, the aspect
/// chosen, an inventory item studied by a click or a drag onto the right page (<see cref="BookScans.StudyItem"/>, the
/// item kept), and a discovered spell renamed (predicted here, sent for the server to keep). The Field Guide scans
/// nothing: any press opens it, on the guide's pages (<see cref="GuideInput"/>). A structure either book shows in the
/// world takes the button first while it is placed (<see cref="GhostInput"/>). Owned by <see cref="GameplayInput"/>;
/// main thread only.
/// </summary>
internal sealed class BookInput(InputManager inputManager, RenderManager renderManager, ClientSession session)
{
    private readonly TextFieldKeys _textKeys = new(inputManager);
    private readonly GhostInput _ghost = new();
    private World? _hooked;
    private bool _rightWasDown;
    private int _listedVersion = -1;

    /// <summary>The menu's state, which the UI pass draws.</summary>
    internal BookMenuView Menu { get; } = new();

    internal bool MenuOpen => Menu.IsOpen;

    /// <summary>Whether a spell's name or a page's search is being typed (the keyboard is the field's).</summary>
    internal bool Typing => Renaming || SearchesGuide || SearchesStudy;

    private bool Renaming => Menu.IsOpen && Menu.Renaming;

    private bool ShowsGuide => Menu.IsOpen && Menu.Tab == BookMenuTab.Guide;

    private bool SearchesGuide => ShowsGuide && Menu.Guide.Searching;

    private bool SearchesStudy => Menu is { IsOpen: true, Tab: BookMenuTab.Study, Searching: true };

    private GuideInput Guide => field ??= new GuideInput(Menu.Guide, _textKeys);

    /// <summary>Whether the main hand holds either book (it then claims every right-click).</summary>
    internal static bool HoldsBook(World w) => HeldBook.IsAnyHeld(w.Inventory);

    /// <summary>Whether the right button is a book's now: one in the main hand, or the press that fixed the structure one
    /// in either hand shows.</summary>
    internal bool ClaimsRight(World w) => HoldsBook(w) || _ghost.HoldsButton;

    /// <summary>Whether the press now down went to a ghost, whatever is in hand: nothing else may act on it.</summary>
    internal bool GhostHoldsRight => _ghost.HoldsButton;

    /// <summary>Every playing frame, the left button as the world's hands see it: whether the press now down put a big
    /// machine's ghost away, so nothing else may act on it.</summary>
    internal bool ClaimsLeft(World w, bool leftHeld) => _ghost.ClaimsLeft(w, leftHeld);

    /// <summary>Every playing frame: the hold's button (<paramref name="rightHeld"/>, the right button while no screen
    /// owns the mouse), the menu a click asked for, and the open menu's lists and hover.</summary>
    internal void Update(World w, bool rightHeld)
    {
        Attach(w);
        _ghost.Update(w, rightHeld);
        var free = rightHeld && !_ghost.HoldsButton;
        var pressed = free && !_rightWasDown;
        _rightWasDown = free;
        w.Scans.Hold.ButtonDown = free && HeldBook.IsHeld(w.Inventory);
        var asked = w.Scans.Hold.TakeMenuRequest() || pressed && HoldsBook(w) && !HeldBook.IsHeld(w.Inventory);
        if (asked && !Menu.IsOpen) OpenMenu(w, Menu.Tab);
        if (!Menu.IsOpen) return;
        if (!w.IsPlaying || !HoldsBook(w))
        {
            CloseMenu();
            return;
        }
        Refresh(w);
        Menu.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
        if (ShowsGuide) Guide.Update(w, Menu.Hover, renderManager.Ui.ScreenSize);
    }

    /// <summary>Opens the menu on <paramref name="tab"/> for the book in hand, or on the plan of the structure it shows in the
    /// world, which is where that is stopped.</summary>
    internal void OpenMenu(World w, BookMenuTab tab)
    {
        if (!w.IsPlaying || !HoldsBook(w)) return;
        Attach(w);
        if (!Menu.IsOpen) Program.PlayUi(SfxLibrary.BookOpenGroup);
        Menu.Open(w.Ghost.Pattern != null ? BookMenuTab.Guide : tab, HeldBook.IsHeld(w.Inventory));
        if (w.Ghost.Pattern is { } shown) Menu.Guide.TurnTo(shown);
        Menu.Guide.Refresh(w.Inventory);
        _listedVersion = -1;
        Refresh(w);
        Capture(w, true);
    }

    /// <summary>Closes the menu; <paramref name="recapture"/> false leaves the cursor to whatever takes over.</summary>
    internal void CloseMenu(bool recapture = true)
    {
        if (!Menu.IsOpen) return;
        Menu.Close();
        // No release reaches a closed book
        Guide.EndDrag();
        Program.PlayUi(SfxLibrary.BookCloseGroup);
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would land on something that answers it.</summary>
    internal bool OverButton(Vector2 windowPos) =>
        Menu.IsOpen && Program.ActiveWorld is { } w
                    && (HitAt(w, windowPos).Kind is not (BookMenuHitKind.None or BookMenuHitKind.Book or BookMenuHitKind.StudyPlate or BookMenuHitKind.Search)
                        || ShowsGuide && Guide.HitAt(w, renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize).Kind
                            is not (GuideHitKind.None or GuideHitKind.Search or GuideHitKind.Plan));

    /// <summary>A left press: an item on the study page is picked up, the plan or its slider taken.</summary>
    internal void HandlePress(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !Menu.IsOpen) return;
        var hit = HitAt(w, windowPos);
        Menu.Searching = hit.Kind == BookMenuHitKind.Search;
        Menu.Dragged = hit.Kind == BookMenuHitKind.Item ? Menu.Items[hit.Index] : (ushort)0;
        if (ShowsGuide) Guide.Press(w, renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize);
    }

    /// <summary>A left release: a click on what is under it, or the dragged item let go.</summary>
    internal void HandleRelease(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !Menu.IsOpen) return;
        if (ShowsGuide && Guide.EndDrag()) return;
        var hit = HitAt(w, windowPos);
        var dragged = Menu.Dragged;
        Menu.Dragged = 0;
        if (hit.Kind != BookMenuHitKind.RenameField && Menu.Renaming) SubmitRename(w);
        switch (hit.Kind)
        {
            case BookMenuHitKind.Tab:
                if (Menu.Tab != (BookMenuTab)hit.Index) Program.PlayUi(SfxLibrary.PageTurnGroup);
                Menu.Tab = (BookMenuTab)hit.Index;
                Menu.Renaming = false;
                break;
            case BookMenuHitKind.Close:
                CloseMenu();
                break;
            case BookMenuHitKind.Aspect:
                Menu.Aspect = BookMenuLists.Aspects(ArcanaRegistry.Catalog)[hit.Index].Id;
                break;
            // Let go on the cell it was picked up from (a click) or anywhere on the right page (a drop)
            case BookMenuHitKind.Item when dragged == Menu.Items[hit.Index]:
            case BookMenuHitKind.StudyPlate when dragged != 0:
                StudyItem(w, dragged);
                break;
            case BookMenuHitKind.Spell:
                Menu.Spell = Menu.Spells[hit.Index];
                break;
            case BookMenuHitKind.Rename:
                if (Menu.Renaming) SubmitRename(w);
                else BeginRename(w);
                break;
            case BookMenuHitKind.None or BookMenuHitKind.Book when ShowsGuide:
                if (Guide.Release(w, renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize)) CloseMenu();
                break;
        }
    }

    /// <summary>The wheel over the menu: the study grid, the spell list and the guide's pages scroll.</summary>
    internal void HandleScroll(int steps)
    {
        if (!Menu.IsOpen) return;
        if (Menu.Tab == BookMenuTab.Study) Menu.ItemRow = BookMenuLayout.ClampItemRow(Menu.ItemRow - steps, Menu.Items.Count);
        if (ShowsGuide && Menu.Hover is { } pointer) Menu.Guide.Scroll(pointer, renderManager.Ui.ScreenSize, steps);
        if (Menu.Tab == BookMenuTab.Spells) Menu.SpellRow = BookMenuLayout.ClampSpellRow(Menu.SpellRow - steps, Menu.Spells.Count);
    }

    /// <summary>A typed character, into the rename field or the open page's search.</summary>
    internal void Type(char c)
    {
        if (Renaming) Menu.RenameField.TryAppend(c);
        else if (SearchesGuide) Menu.Guide.Search.TryAppend(c);
        else if (SearchesStudy) Menu.Search.TryAppend(c);
    }

    /// <summary>A pressed key while a name or a search is typed: Enter ends it (and saves the name), Escape is the menu's own,
    /// the rest edit.</summary>
    internal void HandleKey(Key key)
    {
        if (SearchesGuide) Guide.HandleKey(key);
        if (SearchesStudy)
        {
            if (key is Key.Enter or Key.KeypadEnter) Menu.Searching = false;
            else _textKeys.TryHandle(Menu.Search, key, upDownJump: true, out _);
        }
        if (!Renaming || Program.ActiveWorld is not { IsPlaying: true } w) return;
        if (key is Key.Enter or Key.KeypadEnter) SubmitRename(w);
        else _textKeys.TryHandle(Menu.RenameField, key, upDownJump: false, out _);
    }

    // ---- Scenario seams: the same steps a player's clicks take ----

    /// <summary>Turns the guide to <paramref name="section"/>; with a <paramref name="name"/>, to that thing's page (its file
    /// name, or a creature's). False for a thing the section does not list yet.</summary>
    internal bool TurnGuide(World w, GuideSection section, string? name)
    {
        Menu.Guide.Turn(section);
        Menu.Guide.Refresh(w.Inventory);
        if (name == null) return true;
        foreach (var entry in Menu.Guide.Listed)
        {
            if (section == GuideSection.Creatures ? entry.Creature!.Name != name : entry.Id != ContentRegistry.Require(name)) continue;
            Menu.Guide.Choose(entry);
            return true;
        }
        return false;
    }

    /// <summary>Presses the SHOW IN WORLD button of the structure's page now open, or the button that stops showing it.</summary>
    internal void PressShow(World w)
    {
        if (Guide.ToggleGhost(w)) CloseMenu();
    }

    /// <summary>Studies inventory item <paramref name="itemId"/> as a click on its cell does; false when refused.</summary>
    internal bool StudyItem(World w, ushort itemId)
    {
        if (ScanTarget.Item(itemId) is not { } target || w.Scans.StudyItem(itemId) is not { } outcome) return false;
        Menu.Studied = (target, outcome);
        return true;
    }

    /// <summary>Chooses the spell at <paramref name="row"/> of the list and starts typing its name.</summary>
    internal bool BeginRename(World w, int row)
    {
        Refresh(w);
        if (row < 0 || row >= Menu.Spells.Count) return false;
        Menu.Spell = Menu.Spells[row];
        BeginRename(w);
        return true;
    }

    /// <summary>Types a whole string into the rename field.</summary>
    internal void TypeText(string text)
    {
        foreach (var c in text) Type(c);
    }

    /// <summary>Saves the typed name: on the study here (the prediction, connected) and sent for the server to keep.</summary>
    internal void SubmitRename(World w)
    {
        if (!Menu.Renaming || Menu.Spell is not { } key) return;
        Menu.Renaming = false;
        var name = Menu.RenameField.Text;
        if (w.Inventory.Arcana.Rename(key, name) is RenameVerdict.NotDiscovered or RenameVerdict.Invalid) return;
        if (session.Client != null) session.SendSpellRename(key, name);
    }

    private void BeginRename(World w)
    {
        if (Menu.Spell is not { } key || !w.Inventory.Arcana.KnowsSpell(key)) return;
        Menu.RenameField.Set(w.Inventory.Arcana.NameOf(key) ?? "");
        Menu.RenameField.SelectAll();
        Menu.Renaming = true;
    }

    // The world's scans are heard for their sounds: one hook per world
    private void Attach(World w)
    {
        if (ReferenceEquals(_hooked, w)) return;
        _hooked = w;
        w.Scans.LocalScanned += OnScanned;
    }

    private static void OnScanned(ScanTarget target, ScanOutcome outcome)
    {
        if (outcome.Verdict != ScanVerdict.New) return;
        Program.PlayUi(outcome.Learned.Count > 0 ? SfxLibrary.AspectLearnedGroup : SfxLibrary.StudyNoteGroup);
    }

    // The spells are listed again when the study moved; the inventory's items every frame their page is up
    private void Refresh(World w)
    {
        var study = w.Inventory.Arcana;
        if (_listedVersion != study.Version)
        {
            _listedVersion = study.Version;
            Menu.Spells = BookMenuLists.Spells(study);
            Menu.SpellRow = BookMenuLayout.ClampSpellRow(Menu.SpellRow, Menu.Spells.Count);
            if (Menu.Spell is { } chosen && !study.KnowsSpell(chosen)) Menu.Spell = null;
            Menu.Spell ??= Menu.Spells.Count > 0 ? Menu.Spells[0] : null;
        }
        if (Menu.Tab != BookMenuTab.Study) return;
        Menu.Items = BookMenuLists.Items(w.Inventory, Menu.Search.Text);
        Menu.ItemRow = BookMenuLayout.ClampItemRow(Menu.ItemRow, Menu.Items.Count);
    }

    private BookMenuHit HitAt(World w, Vector2 windowPos)
    {
        var catalog = ArcanaRegistry.Catalog;
        var hit = BookMenuLayout.HitAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize, Menu.Tab,
            catalog.Base.Count + catalog.Fused.Count, catalog.Base.Count, Menu.Items.Count, Menu.ItemRow, Menu.Spells.Count,
            Menu.SpellRow, Menu.Spell != null && w.Inventory.Arcana.KnowsSpell(Menu.Spell));
        // The Field Guide has no page tabs
        return hit.Kind == BookMenuHitKind.Tab && !Menu.IsCodex ? default : hit;
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
