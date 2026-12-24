namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// How a <see cref="SpellBodyView"/> is drawn beyond its plain sprite, one byte on the wire (written last in
/// <see cref="Networking.SpellBodiesCodec"/>). Each value is drawn by a class of its own (<see cref="ISpellBodyShape"/>,
/// found by reflection through <see cref="SpellBodyShapes"/>). The ranges are split between the form sessions so their
/// values never collide: 1 to 19 for the ground and missile forms, 20 to 39 for the field forms listed here.
/// </summary>
public enum SpellBodyShape : byte
{
    /// <summary>One camera-facing sprite of the body's strip, its radius across.</summary>
    Sprite = 0,

    /// <summary>A void singularity: a dark core with motes spiraling into it.</summary>
    Singularity = 20,

    /// <summary>A time bubble: a clear dome of glints on the ground, the radius its size.</summary>
    Bubble = 21,

    /// <summary>A gravity slam: a ring of down-pointing glyphs lying flat on the ground.</summary>
    Slam = 22,

    /// <summary>A mirror pane: a flat grid facing its velocity (its facing, not a motion), losing pieces as it cracks.</summary>
    Pane = 23,

    /// <summary>A hunger maw: a mouth with a tapering tail behind it.</summary>
    Maw = 24,

    /// <summary>An echo pulse: a hoop facing the way it flies, growing as it goes.</summary>
    Pulse = 25,

    /// <summary>A soul spirit: a bobbing wisp with a trail.</summary>
    Spirit = 26,

    /// <summary>A glow mote: a small flickering light that also lights the cells around it.</summary>
    Mote = 27,
}
