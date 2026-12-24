namespace VoxelEngine.Magic;

/// <summary>What one <see cref="SpellFx"/> shows.</summary>
public enum SpellFxKind : byte
{
    /// <summary>A bolt launched: it flies from a point along a direction, at a speed, for a range.</summary>
    Bolt,

    /// <summary>A beam or a chain jump: a line of sparks between two points.</summary>
    Line,

    /// <summary>An aura or a burst: a ring of sparks of a radius around a point.</summary>
    Ring,

    /// <summary>A landing: a burst of sparks at a point.</summary>
    Impact,

    /// <summary>A cast leaving a staff: the burst at the staff and the cast sound, or the fizzle's when the size is 1.</summary>
    Cast,

    /// <summary>A beam: a laser from the staff to where it lands, its size the element's glow (0..1).</summary>
    Beam,

    /// <summary>A self cast landing on a player (<see cref="SpellFx.CasterId"/>): the aspect's strip winds up around
    /// the body from the feet, its sprite the heart's, its size the heart's strength.</summary>
    Wrap,

    /// <summary>An echo ping from a player's eye (<see cref="SpellFx.CasterId"/>), its size the reach: that player sees
    /// the ores and mobs within it outlined through stone for a moment; everybody sees the ring go out.</summary>
    Ping,
}
