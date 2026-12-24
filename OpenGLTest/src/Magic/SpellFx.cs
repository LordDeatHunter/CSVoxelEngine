using System.Numerics;

namespace VoxelEngine.Magic;

/// <summary>
/// One thing a spell shows, as plain data: what the authoritative side's <see cref="SpellStages"/> emits for
/// every beam, ring, landing and (on a server) launched bolt, what a server sends the players near it
/// (<see cref="Networking.SpellFxCodec"/>) and what <see cref="SpellFeedback.Play"/> draws. Purely cosmetic.
/// </summary>
/// <param name="Kind">What it shows.</param>
/// <param name="From">Where it starts: a bolt's launch point, a line's first end, a ring's center, an impact's point.</param>
/// <param name="To">A bolt's unit direction or a line's other end; unused otherwise.</param>
/// <param name="Size">A bolt's range or a ring's radius, in blocks; unused otherwise.</param>
/// <param name="Speed">A bolt's speed in blocks per second; unused otherwise.</param>
/// <param name="ColorSrgb">The sRGB color of its sparks.</param>
/// <param name="ExceptPlayerId">The player a server leaves out because their own client already predicted it
/// (the caster, for what the first stage delivers); 0 for nobody. Never travels.</param>
/// <param name="CasterId">The player whose staff a bolt or a cast leaves, 0 for none: a side that draws that player
/// starts it at the drawn staff's tip (<see cref="Tip.StaffTips.OfRemote"/>) instead of <paramref name="From"/>,
/// which is where the authoritative side, drawing no body, had the tip.</param>
public readonly record struct SpellFx(SpellFxKind Kind, Vector3 From, Vector3 To, float Size, float Speed,
    Vector3 ColorSrgb, int ExceptPlayerId = 0, int CasterId = 0)
{
    /// <summary>The sprite a landing plays over its sparks (<see cref="Arcana.Casting.SpellLook"/>: a circle's impact
    /// strip, <see cref="Size"/> blocks across); 0 for none, which is every effect of the old spells.</summary>
    public byte Sprite { get; init; }

    public static SpellFx Bolt(Vector3 origin, Vector3 direction, float speed, float range, Vector3 colorSrgb,
        int exceptPlayerId = 0, int casterId = 0) =>
        new(SpellFxKind.Bolt, origin, direction, range, speed, colorSrgb, exceptPlayerId, casterId);

    public static SpellFx Line(Vector3 from, Vector3 to, Vector3 colorSrgb, int exceptPlayerId = 0) =>
        new(SpellFxKind.Line, from, to, 0f, 0f, colorSrgb, exceptPlayerId);

    /// <summary>A flashed beam's laser from <paramref name="from"/> to <paramref name="to"/>, glowing by
    /// <paramref name="glow"/> (the element's, 0..1). A held channel's laser is not one of these: it is drawn from the
    /// caster's held channel every frame (<see cref="Channels.ChannelBeams"/>).</summary>
    public static SpellFx Beam(Vector3 from, Vector3 to, Vector3 colorSrgb, float glow, int exceptPlayerId = 0) =>
        new(SpellFxKind.Beam, from, to, glow, 0f, colorSrgb, exceptPlayerId);

    public static SpellFx Ring(Vector3 center, float radius, Vector3 colorSrgb, int exceptPlayerId = 0) =>
        new(SpellFxKind.Ring, center, Vector3.Zero, radius, 0f, colorSrgb, exceptPlayerId);

    public static SpellFx Impact(Vector3 at, Vector3 colorSrgb, int exceptPlayerId = 0) =>
        new(SpellFxKind.Impact, at, Vector3.Zero, 0f, 0f, colorSrgb, exceptPlayerId);

    /// <summary>A cast leaving the staff at <paramref name="origin"/>: its burst and its cast (or fizzle) sound.</summary>
    public static SpellFx Cast(Vector3 origin, bool fizzled, Vector3 colorSrgb, int exceptPlayerId = 0,
        int casterId = 0) =>
        new(SpellFxKind.Cast, origin, Vector3.Zero, fizzled ? 1f : 0f, 0f, colorSrgb, exceptPlayerId, casterId);

    /// <summary>A self cast's wrap around the player <paramref name="playerId"/>, from its feet.</summary>
    public static SpellFx Wrap(Vector3 feet, Vector3 colorSrgb, byte sprite, int playerId, int strength) =>
        new(SpellFxKind.Wrap, feet, Vector3.Zero, strength, 0f, colorSrgb, 0, playerId) { Sprite = sprite };

    /// <summary>An echo ping of <paramref name="reach"/> blocks from the eye of the player <paramref name="playerId"/>,
    /// its marks drawn with <paramref name="sprite"/>.</summary>
    public static SpellFx Ping(Vector3 eye, float reach, Vector3 colorSrgb, byte sprite, int playerId) =>
        new(SpellFxKind.Ping, eye, Vector3.Zero, reach, 0f, colorSrgb, 0, playerId) { Sprite = sprite };

    /// <summary>Whether a <see cref="SpellFxKind.Cast"/> is a fizzle.</summary>
    public bool Fizzled => Kind == SpellFxKind.Cast && Size >= 0.5f;
}
