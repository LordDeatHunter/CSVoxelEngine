using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Signs;
using VoxelEngine.UI.Sign;

namespace VoxelEngine.App;

/// <summary>
/// The sign's edit screen input: a right-click with an empty hand on a sign (<see cref="RightClickOutcome.Sign"/>) opens it
/// with what the sign says; typing edits the focused line, Enter and the arrows step between lines, and DONE or Escape
/// writes the sign (<see cref="SignManager.TryWrite"/>; connected to a server, a <see cref="Networking.NetMessage.SignWrite"/>
/// the server judges and answers with the texts). The cursor is free, the look frozen and the keyboard its own while it is
/// up. Leaving the sign's reach, the sign breaking, death and the pause menu close it unwritten. Owned by
/// <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class SignInput(InputManager inputManager, RenderManager renderManager, ClientSession session)
{
    private readonly TextFieldKeys _textKeys = new(inputManager);

    /// <summary>The screen's state, which the UI pass draws.</summary>
    internal SignView View { get; } = new();

    /// <summary>Whether the screen is up (it owns the mouse and the keyboard while it is).</summary>
    internal bool IsOpen => View.IsOpen;

    /// <summary>Opens the screen on the sign at <paramref name="cell"/>.</summary>
    internal void Open(World w, (int X, int Y, int Z) cell)
    {
        if (!w.IsPlaying) return;
        View.Open(cell, w.Stations.Signs.WritingAt(cell));
        Capture(w, true);
    }

    /// <summary>Closes the screen without writing; <paramref name="recapture"/> false leaves the cursor to whatever is
    /// taking over.</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Writes the sign and closes.</summary>
    internal void Finish()
    {
        if (!View.IsOpen) return;
        if (Program.ActiveWorld is { IsPlaying: true } w && !session.SendSignWrite(View.Cell, new SignWriting(View.Lines, View.Align)))
            w.Stations.Signs.TryWrite(w.LocalPlayer.LocalContext(), w.GetChunkManager(), View.Cell, View.Lines, View.Align);
        Close();
    }

    /// <summary>Every playing frame: closes the screen once the sign is gone or out of reach, else follows the pointer.</summary>
    internal void Update(World w)
    {
        if (!View.IsOpen) return;
        var (x, y, z) = View.Cell;
        if (!w.IsPlaying || !SignManager.IsSignAt(w.GetChunkManager(), View.Cell)
                         || !ChestAccess.InReach(w.Camera.Position, x, y, z, World.InteractionReach))
        {
            Close();
            return;
        }
        View.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
    }

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would land on DONE or an alignment button: what the
    /// button click sounds answer to.</summary>
    internal bool OverButton(Vector2 windowPos) => View.IsOpen && (OverDone(windowPos) || AlignAt(windowPos) != null);

    /// <summary>One left-click: DONE writes the sign, an alignment button lines its writing up (a press on a field is
    /// <see cref="FieldPointer"/>'s).</summary>
    internal void HandleClick(Vector2 windowPos)
    {
        if (OverDone(windowPos)) Finish();
        else if (AlignAt(windowPos) is { } align) View.Align = align;
    }

    private bool OverDone(Vector2 windowPos) =>
        SignLayout.DoneButton(renderManager.Ui.ScreenSize).Contains(renderManager.Ui.ToCanvas(windowPos));

    private SignAlign? AlignAt(Vector2 windowPos) =>
        SignLayout.AlignAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize);

    /// <summary>A typed character goes into the focused line.</summary>
    internal void Type(char c) => View.Focused.TryAppend(c);

    /// <summary>A pressed key: Enter, Tab and Down step to the next line, Shift+Tab and Up to the one before, the rest edit
    /// the line.</summary>
    internal void HandleKey(Key key)
    {
        switch (key)
        {
            case Key.Tab when _textKeys.ShiftHeld:
            case Key.Up:
                View.Focus(View.Line - 1);
                return;
            case Key.Enter or Key.KeypadEnter or Key.Tab or Key.Down:
                View.Focus(View.Line + 1);
                return;
            default:
                _textKeys.TryHandle(View.Focused, key, upDownJump: false, out _);
                return;
        }
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
