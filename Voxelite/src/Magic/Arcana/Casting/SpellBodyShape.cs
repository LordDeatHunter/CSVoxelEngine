namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// What a <see cref="SpellBody"/> is drawn as; a byte on the wire, the last field of a <see cref="SpellBodyView"/>.
/// <see cref="Sprite"/> is the camera-facing strip of the spell's aspect; every other value is drawn by its own
/// <see cref="Shapes.ISpellShape"/> class, found by its value as a form is by its id. For a shape that stands still
/// the view's velocity is only its heading (a unit vector scaled far below any speed) and its radius is half its
/// length along it; an anchored one (<see cref="Shapes.ISpellShape.Anchored"/>) gives its velocity a meaning of its own.
/// </summary>
public enum SpellBodyShape : byte
{
    /// <summary>The spell's body strip on a camera-facing quad.</summary>
    Sprite = 0,

    /// <summary>An ice spike standing on the ground: the position is its foot, the radius half its height.</summary>
    Spike = 1,

    /// <summary>A stretch of vine lying on the ground along its heading.</summary>
    Vine = 2,

    /// <summary>A jagged arc of lightning between two points.</summary>
    Arc = 3,

    /// <summary>A long thin lance flying point first.</summary>
    Lance = 4,

    /// <summary>A small shard flying point first, or stuck where it landed.</summary>
    Shard = 5,

    /// <summary>A thread of life drawn from a mob back to the caster.</summary>
    Thread = 6,

    /// <summary>A patch of the element lying flat on the ground, the radius its own.</summary>
    Patch = 7,

    /// <summary>A hanging cloud of the element, the radius its own.</summary>
    Cloud = 8,

    /// <summary>A block of ice around a mob, the radius half its side.</summary>
    Ice = 9,

    /// <summary>A crescent of wind flying broadside on.</summary>
    Gust = 10,

    /// <summary>The front of something creeping over the ground: a low puff of the spell's strip.</summary>
    Creep = 11,

    /// <summary>A few shards stuck in a mob, the radius the mob's own.</summary>
    Stuck = 12,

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
