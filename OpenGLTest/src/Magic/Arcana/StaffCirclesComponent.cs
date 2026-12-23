using System;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// Stack component: the spell circles bound to one staff instance, one per slot, beside (never inside) today's
/// <see cref="UI.InventoryPanel.StaffComponent"/>, whose selected slot it shares. The default holds none. Immutable:
/// <see cref="With"/> builds a new one. Saved as each slot's circle text (<see cref="SpellCircle.ToText"/>) in
/// <c>StaffData.Circles</c>; bound only through <see cref="CircleBinding.TryBind"/>.
/// </summary>
public readonly struct StaffCirclesComponent : IEquatable<StaffCirclesComponent>
{
    // Index = slot, null = nothing bound; trailing empty slots are trimmed and an empty staff stores null
    private readonly SpellCircle?[]? _slots;

    private StaffCirclesComponent(SpellCircle?[]? slots) => _slots = slots;

    /// <summary>The circle bound in <paramref name="slot"/>, or null.</summary>
    public SpellCircle? CircleAt(int slot) => _slots != null && slot >= 0 && slot < _slots.Length ? _slots[slot] : null;

    /// <summary>How many slots hold a circle.</summary>
    public int BoundCount
    {
        get
        {
            var count = 0;
            if (_slots != null)
                foreach (var circle in _slots)
                    if (circle != null) count++;
            return count;
        }
    }

    /// <summary>The highest slot index plus one that holds a circle (0 for none): how many entries the save writes.</summary>
    public int Length => _slots?.Length ?? 0;

    /// <summary>This component with <paramref name="slot"/> holding <paramref name="circle"/> (null unbinds it).</summary>
    public StaffCirclesComponent With(int slot, SpellCircle? circle)
    {
        if (slot < 0) throw new ArgumentOutOfRangeException(nameof(slot), slot, "A staff slot is 0 or more.");
        var slots = new SpellCircle?[Math.Max(slot + 1, Length)];
        _slots?.CopyTo(slots, 0);
        slots[slot] = circle;
        var last = Array.FindLastIndex(slots, c => c != null);
        return last < 0 ? default : new StaffCirclesComponent(slots[..(last + 1)]);
    }

    /// <inheritdoc/>
    public bool Equals(StaffCirclesComponent other)
    {
        if (Length != other.Length) return false;
        for (var i = 0; i < Length; i++)
            if (!Equals(CircleAt(i), other.CircleAt(i))) return false;
        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is StaffCirclesComponent other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        for (var i = 0; i < Length; i++) hash.Add(CircleAt(i));
        return hash.ToHashCode();
    }

    public static bool operator ==(StaffCirclesComponent left, StaffCirclesComponent right) => left.Equals(right);

    public static bool operator !=(StaffCirclesComponent left, StaffCirclesComponent right) => !left.Equals(right);
}
