using System.Numerics;

namespace VoxelEngine.Magic;

/// <summary>
/// One thing a spell shows, as plain data: what the authoritative side's forms and traits emit for every line, ring,
/// landing and cast, what a server sends the players near it (<see cref="Networking.SpellFxCodec"/>) and what
/// <see cref="SpellFeedback.Play"/> draws. Purely cosmetic.
/// </summary>
/// <param name="Kind">What it shows.</param>
/// <param name="From">Where it starts: a line's first end, a ring's center, an impact's point.</param>
/// <param name="To">A line's or a beam's other end; unused otherwise.</param>
/// <param name="Size">A ring's radius or a landing's width in blocks, a beam's glow, a wrap's strength; unused otherwise.</param>
/// <param name="ColorSrgb">The sRGB color of its sparks.</param>
/// <param name="ExceptPlayerId">The player a server leaves out because their own client already predicted it
/// (the caster, for the burst of the cast itself); 0 for nobody. Never travels.</param>
/// <param name="CasterId">The player whose staff a cast leaves, 0 for none: a side that draws that player
/// starts it at the drawn staff's tip (<see cref="Tip.StaffTips.OfRemote"/>) instead of <paramref name="From"/>,
/// which is where the authoritative side, drawing no body, had the tip.</param>
public readonly record struct SpellFx(SpellFxKind Kind, Vector3 From, Vector3 To, float Size, Vector3 ColorSrgb,
    int ExceptPlayerId = 0, int CasterId = 0)
{
    /// <summary>The sprite a landing plays over its sparks (<see cref="Arcana.Casting.SpellLook"/>: a circle's impact
    /// strip, <see cref="Size"/> blocks across); 0 for none.</summary>
    public byte Sprite { get; init; }

    public static SpellFx Line(Vector3 from, Vector3 to, Vector3 colorSrgb, int exceptPlayerId = 0) =>
        new(SpellFxKind.Line, from, to, 0f, colorSrgb, exceptPlayerId);

    /// <summary>A flashed beam's laser from <paramref name="from"/> to <paramref name="to"/>, glowing by
    /// <paramref name="glow"/> (the element's, 0..1). A held channel's laser is not one of these: it is drawn from the
    /// caster's held channel every frame (<see cref="Channels.ChannelBeams"/>).</summary>
    public static SpellFx Beam(Vector3 from, Vector3 to, Vector3 colorSrgb, float glow, int exceptPlayerId = 0) =>
        new(SpellFxKind.Beam, from, to, glow, colorSrgb, exceptPlayerId);

    public static SpellFx Ring(Vector3 center, float radius, Vector3 colorSrgb, int exceptPlayerId = 0) =>
        new(SpellFxKind.Ring, center, Vector3.Zero, radius, colorSrgb, exceptPlayerId);

    public static SpellFx Impact(Vector3 at, Vector3 colorSrgb, int exceptPlayerId = 0) =>
        new(SpellFxKind.Impact, at, Vector3.Zero, 0f, colorSrgb, exceptPlayerId);

    /// <summary>A cast leaving the staff at <paramref name="origin"/>: its burst and its cast sound.</summary>
    public static SpellFx Cast(Vector3 origin, Vector3 colorSrgb, int exceptPlayerId = 0, int casterId = 0) =>
        new(SpellFxKind.Cast, origin, Vector3.Zero, 0f, colorSrgb, exceptPlayerId, casterId);

    /// <summary>A self cast's wrap around the player <paramref name="playerId"/>, from its feet.</summary>
    public static SpellFx Wrap(Vector3 feet, Vector3 colorSrgb, byte sprite, int playerId, int strength) =>
        new(SpellFxKind.Wrap, feet, Vector3.Zero, strength, colorSrgb, 0, playerId) { Sprite = sprite };

    /// <summary>An echo ping of <paramref name="reach"/> blocks from the eye of the player <paramref name="playerId"/>,
    /// its marks drawn with <paramref name="sprite"/>.</summary>
    public static SpellFx Ping(Vector3 eye, float reach, Vector3 colorSrgb, byte sprite, int playerId) =>
        new(SpellFxKind.Ping, eye, Vector3.Zero, reach, colorSrgb, 0, playerId) { Sprite = sprite };
}
