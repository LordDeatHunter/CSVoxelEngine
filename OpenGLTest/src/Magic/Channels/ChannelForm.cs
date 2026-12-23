namespace VoxelEngine.Magic.Channels;

/// <summary>What a held channel is drawn as; a byte on the wire. A spray or a jet (a cone held the same way) joins
/// here.</summary>
public enum ChannelForm : byte
{
    /// <summary>No channel is held.</summary>
    None = 0,

    /// <summary>One continuous laser from the staff's tip to where the caster aims.</summary>
    Beam = 1,
}
