using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Audio;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Book;

namespace VoxelEngine.App;

/// <summary>
/// The Arcanum in hand. With the book in the main hand the right button is the book's alone, like a rod's: held on a
/// thing it scans it (<see cref="BookHold"/>, which also predicts and sends the scan when connected), and a press on
/// nothing or a short click opens the book's menu (<see cref="Menu"/>): its tabs, the aspect chosen, an inventory
/// item studied by a click or a drag onto the right page (<see cref="BookScans.StudyItem"/>, the item kept), and a
/// discovered spell renamed (predicted here, sent for the server to keep). Owned by <see cref="GameplayInput"/>; main
/// thread only.
/// </summary>
internal sealed class BookInput(InputManager inputManager, RenderManager renderManager, ClientSession session)
{
    private readonly TextFieldKeys _textKeys = new(inputManager);
    private World? _hooked;
    private int _listedVersion = -1;

    /// <summary>The menu's state, which the UI pass draws.</summary>
    internal BookMenuView Menu { get; } = new();

    internal bool MenuOpen => Menu.IsOpen;

    /// <summary>Whether a spell's name is being typed (the keyboard is the field's).</summary>
    internal bool Renaming => Menu.IsOpen && Menu.Renaming;

    /// <summary>Whether the main hand holds the book (it then claims every right-click).</summary>
    internal static bool HoldsBook(World w) => HeldBook.IsHeld(w.Inventory);

    /// <summary>Every playing frame: the hold's button (<paramref name="rightHeld"/>, the right button while no screen
    /// owns the mouse), the menu a click asked for, and the open menu's lists and hover.</summary>
    internal void Update(World w, bool rightHeld)
    {
        Attach(w);
        w.Scans.Hold.ButtonDown = rightHeld && HoldsBook(w);
        if (w.Scans.Hold.TakeMenuRequest() && !Menu.IsOpen) OpenMenu(w, Menu.Tab);
        if (!Menu.IsOpen) return;
        if (!w.IsPlaying || !HoldsBook(w))
        {
            CloseMenu();
            return;
        }
        Refresh(w);
        Menu.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
    }

    /// <summary>Opens the menu on <paramref name="tab"/> for the book in hand.</summary>
    internal void OpenMenu(World w, BookMenuTab tab)
    {
        if (!w.IsPlaying || !HoldsBook(w)) return;
        Attach(w);
        if (!Menu.IsOpen) Program.PlayUi(SfxLibrary.UiOpenGroup);
        Menu.Open(tab);
        _listedVersion = -1;
        Refresh(w);
        Capture(w, true);
    }

    /// <summary>Closes the menu; <paramref name="recapture"/> false leaves the cursor to whatever takes over.</summary>
    internal void CloseMenu(bool recapture = true)
    {
        if (!Menu.IsOpen) return;
        Menu.Close();
        Program.PlayUi(SfxLibrary.UiCloseGroup);
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would land on something that answers it.</summary>
    internal bool OverButton(Vector2 windowPos) =>
        Menu.IsOpen && Program.ActiveWorld is { } w
                    && HitAt(w, windowPos).Kind is not (BookMenuHitKind.None or BookMenuHitKind.Book or BookMenuHitKind.StudyPlate);

    /// <summary>A left press: an item on the study page is picked up.</summary>
    internal void HandlePress(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !Menu.IsOpen) return;
        var hit = HitAt(w, windowPos);
        Menu.Dragged = hit.Kind == BookMenuHitKind.Item ? Menu.Items[hit.Index] : (ushort)0;
    }

    /// <summary>A left release: a click on what is under it, or the dragged item let go.</summary>
    internal void HandleRelease(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !Menu.IsOpen) return;
        var hit = HitAt(w, windowPos);
        var dragged = Menu.Dragged;
        Menu.Dragged = 0;
        if (hit.Kind != BookMenuHitKind.RenameField && Menu.Renaming) SubmitRename(w);
        switch (hit.Kind)
        {
            case BookMenuHitKind.Tab:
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
        }
    }

    /// <summary>The wheel over the menu: the study grid and the spell list scroll.</summary>
    internal void HandleScroll(float wheelY)
    {
        if (!Menu.IsOpen) return;
        var step = wheelY > 0f ? -1 : 1;
        if (Menu.Tab == BookMenuTab.Study) Menu.ItemRow = BookMenuLayout.ClampItemRow(Menu.ItemRow + step, Menu.Items.Count);
        if (Menu.Tab == BookMenuTab.Spells) Menu.SpellRow = BookMenuLayout.ClampSpellRow(Menu.SpellRow + step, Menu.Spells.Count);
    }

    /// <summary>A typed character, into the rename field.</summary>
    internal void Type(char c)
    {
        if (Renaming) Menu.RenameField.TryAppend(c);
    }

    /// <summary>A pressed key while a name is typed: Enter saves it, Escape is the menu's own, the rest edit.</summary>
    internal void HandleKey(Key key)
    {
        if (!Renaming || Program.ActiveWorld is not { IsPlaying: true } w) return;
        if (key is Key.Enter or Key.KeypadEnter) SubmitRename(w);
        else _textKeys.TryHandle(Menu.RenameField, key, upDownJump: false, out _);
    }

    // ---- Scenario seams: the same steps a player's clicks take ----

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
        Program.PlayUi(outcome.Learned.Count > 0 ? SfxLibrary.QuestCompleteGroup : SfxLibrary.PickupGroup);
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
        Menu.Items = BookMenuLists.Items(w.Inventory);
        Menu.ItemRow = BookMenuLayout.ClampItemRow(Menu.ItemRow, Menu.Items.Count);
    }

    private BookMenuHit HitAt(World w, Vector2 windowPos)
    {
        var catalog = ArcanaRegistry.Catalog;
        return BookMenuLayout.HitAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize, Menu.Tab,
            catalog.Base.Count + catalog.Fused.Count, catalog.Base.Count, Menu.Items.Count, Menu.ItemRow, Menu.Spells.Count,
            Menu.SpellRow, Menu.Spell != null && w.Inventory.Arcana.KnowsSpell(Menu.Spell));
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
