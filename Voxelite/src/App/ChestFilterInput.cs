using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI.ChestFilter;

namespace VoxelEngine.App;

/// <summary>
/// The magnifying glass's search screen input: a right-click with the glass
/// (<see cref="Interaction.RightClickOutcome.ChestFilter"/>) opens it on the term in force; CONFIRM or Enter filters the
/// nearby chests by what is typed (<see cref="Simulation.Chests.ChestFilter"/>, and the server told when connected), CLEAR
/// ends the filter, Escape leaves it as it was. The cursor is free, the look frozen and the keyboard its own while it is
/// up. Owned by <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class ChestFilterInput(InputManager inputManager, RenderManager renderManager, ClientSession session)
{
    private readonly TextFieldKeys _textKeys = new(inputManager);

    // Enter was pressed: the next Update confirms, once the frame's polled keys have seen the screen up, so the same
    // press never opens the chat
    private bool _confirming;

    /// <summary>The screen's state, which the UI pass draws.</summary>
    internal ChestFilterView View { get; } = new();

    /// <summary>Whether the screen is up (it owns the mouse and the keyboard while it is).</summary>
    internal bool IsOpen => View.IsOpen;

    internal void Open(World w)
    {
        if (!w.IsPlaying) return;
        _confirming = false;
        View.Open(w.Openables.ChestFilter.Term);
        Capture(w, true);
    }

    /// <summary>Closes the screen and leaves the filter as it was; <paramref name="recapture"/> false leaves the cursor to
    /// whatever is taking over.</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Every playing frame: confirms an Enter pressed since the last one.</summary>
    internal void Update(World w)
    {
        if (!View.IsOpen) return;
        if (!w.IsPlaying) Close();
        else if (_confirming) Confirm(View.Field.Text);
    }

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would land on CLEAR or CONFIRM: what the button click
    /// sounds answer to.</summary>
    internal bool OverButton(Vector2 windowPos) => View.IsOpen && (OverClear(windowPos) || OverConfirm(windowPos));

    /// <summary>One left-click: CONFIRM or CLEAR (a press on the field is <see cref="FieldPointer"/>'s).</summary>
    internal void HandleClick(Vector2 windowPos)
    {
        if (OverConfirm(windowPos)) Confirm(View.Field.Text);
        else if (OverClear(windowPos)) Confirm("");
    }

    private bool OverClear(Vector2 windowPos) =>
        ChestFilterLayout.ClearButton(renderManager.Ui.ScreenSize).Contains(renderManager.Ui.ToCanvas(windowPos));

    private bool OverConfirm(Vector2 windowPos) =>
        ChestFilterLayout.ConfirmButton(renderManager.Ui.ScreenSize).Contains(renderManager.Ui.ToCanvas(windowPos));

    // Filters by the term, an empty one by nothing, and closes
    private void Confirm(string term)
    {
        if (Program.ActiveWorld is { IsPlaying: true } w)
        {
            w.Openables.ChestFilter.Search(term);
            session.SendChestFilterTerm(w.Openables.ChestFilter.Term);
        }
        Close();
    }

    /// <summary>A typed character goes into the field.</summary>
    internal void Type(char c) => View.Field.TryAppend(c);

    /// <summary>A pressed key: Enter confirms, the rest edit the field.</summary>
    internal void HandleKey(Key key)
    {
        if (key is Key.Enter or Key.KeypadEnter) _confirming = true;
        else _textKeys.TryHandle(View.Field, key, upDownJump: true, out _);
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
