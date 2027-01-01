using System.Numerics;

namespace VoxelEngine.Magic.Channels;

/// <summary>
/// What a held channel shows, as plain data: everything a side that only draws it needs (a remote client gets it in
/// the player list), with no word on what it does; the deliveries stay the authoritative side's.
/// </summary>
/// <param name="Form">What it is drawn as; <see cref="ChannelForm.None"/> for no channel.</param>
/// <param name="ColorSrgb">Its sRGB color.</param>
/// <param name="Glow">The element's glow, 0..1.</param>
/// <param name="Range">How far it reaches, in blocks.</param>
public readonly record struct ChannelLook(ChannelForm Form, Vector3 ColorSrgb, float Glow, float Range)
{
    /// <summary>A stream's cone half angle in radians, a jet's half width in blocks; 0 for a beam.</summary>
    public float Spread { get; init; }

    /// <summary>The sprite a stream's puffs are drawn with (<see cref="Arcana.Casting.SpellLook"/>); 0 for a beam.</summary>
    public byte Sprite { get; init; }

    /// <summary>Whether a channel is held at all.</summary>
    public bool IsHeld => Form != ChannelForm.None;
}
