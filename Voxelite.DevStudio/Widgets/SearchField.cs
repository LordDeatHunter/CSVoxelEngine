using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.App;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.DevStudio.Widgets;

/// <summary>
/// The search field over every section's list: one text field that has the keyboard while it is focused and reports each
/// edit to <paramref name="changed"/>, so the list filters as it is typed in. Main thread only.
/// </summary>
internal sealed class SearchField(TextFieldKeys keys, Action<string> changed)
{
    internal const float Height = 28f;
    private const int MaxLength = 60;

    private readonly TextFieldState _text = new(MaxLength);
    // The renderer of the last draw, for placing a clicked caret by the drawn text's widths
    private UIRenderer? _ui;

    /// <summary>Where the field is drawn and clicked, in canvas units.</summary>
    internal UiRect Box { get; set; }

    /// <summary>Whether the field has the keyboard (so Space is typing, not the timeline's pause).</summary>
    internal bool Focused { get; private set; }

    /// <summary>Shows another list's query, unfocused.</summary>
    internal void Show(string query)
    {
        Focused = false;
        _text.Set(query);
    }

    internal void Blur() => Focused = false;

    /// <summary>A left press: takes the keyboard and sets the caret when it is on the field, gives it up elsewhere. True
    /// when it was on the field.</summary>
    internal bool Press(Vector2 point)
    {
        Focused = Box.Contains(point);
        if (Focused)
            _text.SetCaret(_ui?.CaretIndexAt(Box.Center, Box.Size, _text, point.X) ?? _text.Text.Length, false);
        return Focused;
    }

    /// <summary>A pressed key: an edit, or Enter and Escape to leave the field. A focused field takes every key.</summary>
    internal bool KeyDown(Key key)
    {
        if (!Focused) return false;
        if (key is Key.Enter or Key.KeypadEnter or Key.Escape) Blur();
        else if (keys.TryHandle(_text, key, true, out var edited) && edited) changed(_text.Text);
        return true;
    }

    /// <summary>A typed character. False when the field is not focused.</summary>
    internal bool KeyChar(char c)
    {
        if (!Focused) return false;
        if (_text.TryAppend(c)) changed(_text.Text);
        return true;
    }

    /// <summary>Draws the field, saying how many entries the list shows while it is empty.</summary>
    internal void Draw(UIRenderer ui, int count, float time)
    {
        _ui = ui;
        ui.DrawInputField(Box.Center, Box.Size, _text, Focused, $"search ({count})", time);
    }
}
