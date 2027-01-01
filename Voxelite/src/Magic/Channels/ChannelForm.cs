namespace VoxelEngine.Magic.Channels;

/// <summary>What a held channel is drawn as; a byte on the wire. A new held form picks one of these and its numbers
/// (<see cref="ChannelLook"/>); only a new way of drawing needs a new value and its drawer.</summary>
public enum ChannelForm : byte
{
    /// <summary>No channel is held.</summary>
    None = 0,

    /// <summary>One continuous laser from the staff's tip to where the caster aims.</summary>
    Beam = 1,

    /// <summary>A stream of puffs of the spell's sprite from the staff's tip, spreading into a cone
    /// (<see cref="ChannelLook.Spread"/>): a spray; a narrow one is a jet.</summary>
    Stream = 2,

    /// <summary>One unbroken, slightly bent ribbon of the spell's element from the staff's tip to where it lands
    /// (<see cref="ChannelJets"/>); <see cref="ChannelLook.Spread"/> is its half width in blocks.</summary>
    Jet = 3,
}
