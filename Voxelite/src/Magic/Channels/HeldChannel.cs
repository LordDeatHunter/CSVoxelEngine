using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Channels;

/// <summary>
/// The channel one caster holds, GL-free: it starts with the first accepted delivery of a channeled spell, is renewed
/// by each further one and ends when the caster lets go (<see cref="Stop"/>), a delivery is refused (the mana ran
/// out), the staff or its selected slot changes, the caster dies, or no delivery has renewed it for
/// <see cref="SpellConfig.ChannelLapseSeconds"/> (<see cref="Tick"/>). It says only that a channel is held and what it
/// looks like (<see cref="ChannelLook"/>); what the channel does is still delivered on the tick by the authoritative
/// side, and how it is drawn (a laser, <see cref="ChannelBeams"/>) is the drawing side's.
/// </summary>
public sealed class HeldChannel
{
    private double _renewedAt = double.NegativeInfinity;
    private int _staffInstance;
    private int _slot;

    /// <summary>What the held channel shows; <see cref="ChannelLook.IsHeld"/> is false while none is held.</summary>
    public ChannelLook Look { get; private set; }

    /// <summary>Whether a channel is held.</summary>
    public bool IsHeld => Look.IsHeld;

    /// <summary>Starts or renews the channel at <paramref name="now"/>, cast from <paramref name="slot"/> of the staff
    /// with the tool instance <paramref name="staffInstance"/>.</summary>
    internal void Hold(ChannelLook look, int staffInstance, int slot, double now)
    {
        Look = look;
        _staffInstance = staffInstance;
        _slot = slot;
        _renewedAt = now;
    }

    /// <summary>Ends the channel.</summary>
    internal void Stop() => Look = default;

    /// <summary>Ends a channel that can no longer be the one held: the caster is <paramref name="dead"/>, its hand
    /// holds another staff (or none) or another slot of it, or the last delivery is too long ago.</summary>
    internal void Tick(Inventory inventory, bool dead, double now)
    {
        if (!IsHeld) return;
        if (dead || now - _renewedAt > SpellConfig.ChannelLapseSeconds
            || inventory.SelectedToolInstance != _staffInstance || HeldStaff.SelectedSlot(inventory) != _slot)
            Stop();
    }
}
