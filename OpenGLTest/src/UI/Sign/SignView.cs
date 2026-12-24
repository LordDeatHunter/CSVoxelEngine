using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation.Signs;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.UI.Sign;

/// <summary>The sign's edit screen, GL-free: whether it is up, the sign it writes on, one text field a line, the line
/// being typed and how the lines are to line up. What a click or key does to the world is <c>SignInput</c>, what is drawn <c>SignRenderer</c>. Main thread
/// only.</summary>
public sealed class SignView
{
    public SignView()
    {
        for (var i = 0; i < Fields.Length; i++) Fields[i] = new TextFieldState(SignConfig.MaxLineLength);
    }

    public bool IsOpen { get; private set; }

    /// <summary>The sign's cell.</summary>
    public (int X, int Y, int Z) Cell { get; private set; }

    /// <summary>One field per line, top first.</summary>
    public TextFieldState[] Fields { get; } = new TextFieldState[SignConfig.Lines];

    /// <summary>The line being typed.</summary>
    public int Line { get; private set; }

    /// <summary>The field being typed in.</summary>
    public TextFieldState Focused => Fields[Line];

    /// <summary>What is in the fields, top line first.</summary>
    public string[] Lines => Fields.Select(f => f.Text).ToArray();

    /// <summary>The picked alignment, written with the lines.</summary>
    public SignAlign Align { get; set; }

    /// <summary>The pointer, canvas units, for the hover look.</summary>
    public Vector2? Hover { get; set; }

    public PanelTransition Transition { get; } = new();

    /// <summary>Opens the screen on a sign saying <paramref name="writing"/>, the caret after its first line.</summary>
    public void Open((int X, int Y, int Z) cell, SignWriting writing)
    {
        Cell = cell;
        for (var i = 0; i < Fields.Length; i++) Fields[i].Set(writing.Lines[i]);
        Align = writing.Align;
        Line = 0;
        IsOpen = true;
    }

    /// <summary>Types in <paramref name="line"/> from now on, wrapping past the last and the first.</summary>
    public void Focus(int line) => Line = (line % Fields.Length + Fields.Length) % Fields.Length;

    public void Close() => IsOpen = false;
}
