using System;
using VoxelEngine.Config;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Player;

/// <summary>
/// What armor a body wears, as the renderer and the wire see it: the item id of each visible armor piece (head, chest, legs,
/// feet, gloves; 0 for none or for a piece whose <c>equip.visible</c> is off). Accessories are never drawn. Immutable and
/// GL-free.
/// </summary>
public sealed class ArmorLook : IEquatable<ArmorLook>
{
    /// <summary>The body parts each armor slot covers, in the player rig's part names.</summary>
    private static readonly string[][] Covered =
    [
        ["Head"],
        ["Torso", "UpperArmL", "UpperArmR"],
        ["ThighL", "ThighR"],
        ["ShinL", "ShinR"],
        ["ForearmL", "ForearmR"],
    ];

    private readonly ushort[] _pieces;

    private ArmorLook(ushort[] pieces)
    {
        _pieces = pieces;
        HidesHair = Array.Exists(pieces, id => id != 0 && ItemRegistry.TryGet(id) is GearItem { Info.HidesHair: true });
        HidesFace = Array.Exists(pieces, id => id != 0 && ItemRegistry.TryGet(id) is GearItem { Info.HidesFace: true });
    }

    /// <summary>Wearing nothing visible.</summary>
    public static readonly ArmorLook None = new(new ushort[GearConfig.ArmorSlotCount]);

    /// <summary>Whether no piece shows.</summary>
    public bool IsNone => Array.TrueForAll(_pieces, p => p == 0);

    /// <summary>Whether a piece wraps the head so far that no hair shows (a hood), not even what hangs out below a cap.</summary>
    public bool HidesHair { get; }

    /// <summary>Whether a piece closes over the face, so that no nose and no eyewear shows.</summary>
    public bool HidesFace { get; }

    /// <summary>The item id drawn in armor slot <paramref name="slot"/> or 0 for none.</summary>
    public ushort PieceAt(int slot) => (uint)slot < _pieces.Length ? _pieces[slot] : (ushort)0;

    /// <summary>Whether a visible piece covers the body part <paramref name="part"/> (a player rig part name).</summary>
    public bool Covers(string part)
    {
        for (var slot = 0; slot < _pieces.Length; slot++)
            if (_pieces[slot] != 0 && Array.IndexOf(Covered[slot], part) >= 0) return true;
        return false;
    }

    /// <summary>The look of what <paramref name="equipment"/> wears: its visible armor pieces.</summary>
    public static ArmorLook From(Equipment equipment)
    {
        var pieces = new ushort[GearConfig.ArmorSlotCount];
        for (var slot = 0; slot < pieces.Length; slot++)
            if (equipment.StackAt(slot) is { } stack && ItemRegistry.TryGet(stack.DefinitionId) is GearItem { Info.Visible: true })
                pieces[slot] = stack.DefinitionId;
        return Of(pieces);
    }

    /// <summary>The look of the given piece ids (one per armor slot); an id that is not visible armor of its slot is dropped,
    /// so a peer can never make a body wear something it cannot.</summary>
    public static ArmorLook FromWire(ReadOnlySpan<ushort> ids)
    {
        var pieces = new ushort[GearConfig.ArmorSlotCount];
        for (var slot = 0; slot < pieces.Length && slot < ids.Length; slot++)
            if (ItemRegistry.TryGet(ids[slot]) is GearItem { Info.Visible: true } gear && (int)gear.Info.Slot == slot)
                pieces[slot] = ids[slot];
        return Of(pieces);
    }

    private static ArmorLook Of(ushort[] pieces) => Array.TrueForAll(pieces, p => p == 0) ? None : new ArmorLook(pieces);

    /// <summary>Copies the piece ids, one per armor slot, for the wire.</summary>
    public void CopyTo(Span<ushort> destination) => _pieces.AsSpan().CopyTo(destination);

    /// <summary>The body parts armor slot <paramref name="slot"/> covers.</summary>
    public static string[] PartsOf(int slot) => Covered[slot];

    /// <inheritdoc />
    public bool Equals(ArmorLook? other) => other != null && _pieces.AsSpan().SequenceEqual(other._pieces);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as ArmorLook);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(_pieces[0], _pieces[1], _pieces[2], _pieces[3], _pieces[4]);
}
