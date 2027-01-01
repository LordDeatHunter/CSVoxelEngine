using System;
using System.Numerics;

namespace VoxelEngine.UI.AmountMenu;

/// <summary>What the chosen amount of an <see cref="AmountMenuView"/> is for.</summary>
public enum AmountPurpose : byte
{
    /// <summary>Units out of a slot of the open chest (or lantern) into the inventory.</summary>
    Take,

    /// <summary>Units of a stackable from the inventory into the open chest (or lantern).</summary>
    Deposit,

    /// <summary>Units of a stackable thrown onto the ground.</summary>
    Throw,

    /// <summary>Crafts of a way to make an item.</summary>
    Make,
}

/// <summary>
/// The "how many?" popup's state: which item, what it is for, how many are there and the count chosen, from 1 to that
/// total. The slider, the wheel, the arrow keys and the quick choices set the count; typed digits build it up (the first
/// digit after a set replaces the shown number), clamped to the total. GL-free: the input (<c>AmountMenuInput</c>) drives
/// it, the renderer (<c>AmountMenuRenderer</c>) draws it, both laid out by <see cref="AmountMenuLayout"/>.
/// </summary>
public sealed class AmountMenuView
{
    // Seven digits cover every pool (a category holds a few thousand at most) and keep the field's text short
    private const int MaxDigits = 7;

    // The shown number came from a set, not from typing: the next typed digit starts it over
    private bool _fresh = true;

    /// <summary>Whether the popup is up (it owns the keyboard and the mouse while it is).</summary>
    public bool IsOpen { get; private set; }

    public AmountPurpose Purpose { get; private set; }

    /// <summary>The item's content id.</summary>
    public ushort Id { get; private set; }

    /// <summary>How many of the item each counted unit is: a craft may make several.</summary>
    public int Each { get; private set; } = 1;

    /// <summary>The chest slot a <see cref="AmountPurpose.Take"/> reads; -1 otherwise.</summary>
    public int ChestSlot { get; private set; } = -1;

    /// <summary>How many there are to choose from (at least 1 while open).</summary>
    public int Available { get; private set; }

    /// <summary>The chosen count, always within 1..<see cref="Available"/>.</summary>
    public int Count { get; private set; }

    /// <summary>The count field's text: what was typed, or the count after a set; empty after erasing every digit.</summary>
    public string Text { get; private set; } = "";

    /// <summary>The canvas point the popup opened at (the pointer or the clicked row).</summary>
    public Vector2 Anchor { get; private set; }

    /// <summary>Whether the slider's knob is being dragged.</summary>
    public bool SliderHeld { get; set; }

    /// <summary>Opens on <paramref name="available"/> units of <paramref name="id"/> with everything chosen, so Enter
    /// moves the whole stack; crafts, <paramref name="each"/> items apiece, start at one. Does nothing for fewer than
    /// one.</summary>
    public void Open(AmountPurpose purpose, ushort id, int chestSlot, int available, Vector2 anchor, int each = 1)
    {
        if (available < 1) return;
        IsOpen = true;
        Purpose = purpose;
        Id = id;
        ChestSlot = purpose == AmountPurpose.Take ? chestSlot : -1;
        Available = available;
        Anchor = anchor;
        SliderHeld = false;
        Each = each;
        Set(purpose == AmountPurpose.Make ? 1 : available);
    }

    public void Close()
    {
        IsOpen = false;
        SliderHeld = false;
    }

    /// <summary>
    /// What is really there now (an inventory sync, a pickup, a server's answer): the count is clamped to it. False, and
    /// closed, when nothing is left.
    /// </summary>
    public bool SetAvailable(int available)
    {
        if (!IsOpen) return false;
        if (available < 1)
        {
            Close();
            return false;
        }
        if (available == Available) return true;
        Available = available;
        if (Count > available) Set(available);
        return true;
    }

    /// <summary>Sets the count, clamped to 1..<see cref="Available"/>, and shows it in the field.</summary>
    public void Set(int count)
    {
        Count = Math.Clamp(count, 1, Math.Max(1, Available));
        Text = Count.ToString();
        _fresh = true;
    }

    /// <summary>Steps the count by <paramref name="delta"/> (the wheel, the arrow keys).</summary>
    public void Step(int delta) => Set(Count + delta);

    /// <summary>The quick choice of half the stack, rounded up so it is never 0.</summary>
    public int Half => (Available + 1) / 2;

    /// <summary>Where the count sits on the slider, 0 at one unit and 1 at all of them.</summary>
    public float Fraction => Available <= 1 ? 1f : (Count - 1) / (float)(Available - 1);

    /// <summary>The slider's knob dragged to <paramref name="fraction"/> of the track.</summary>
    public void SetFraction(float fraction) =>
        Set(1 + (int)MathF.Round(Math.Clamp(fraction, 0f, 1f) * (Available - 1)));

    /// <summary>A typed character: a digit builds the number up (the first after a set starts it over), clamped to the
    /// total; anything else is ignored.</summary>
    public void Type(char c)
    {
        if (c is < '0' or > '9') return;
        var text = _fresh ? "" : Text;
        _fresh = false;
        if (text.Length >= MaxDigits) return;
        text = text == "0" ? c.ToString() : text + c;
        var value = int.Parse(text);
        if (value > Available)
        {
            // More than there is reads as all of it
            Set(Available);
            _fresh = false;
            return;
        }
        Text = text;
        Count = Math.Max(1, value);
    }

    /// <summary>Backspace: drops the last typed digit; an empty field counts as one.</summary>
    public void Erase()
    {
        _fresh = false;
        if (Text.Length == 0) return;
        Text = Text[..^1];
        Count = Text.Length == 0 ? 1 : Math.Clamp(int.Parse(Text), 1, Available);
    }
}
