using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Swarms;

namespace VoxelEngine.Items;

/// <summary>
/// A bow's shot and string (an item's <c>bow</c>): the item it shoots and spends (<see cref="AmmoId"/>), the arrow's
/// speed and damage at a full draw (a partial draw scales both, <see cref="Interaction.BowShot"/>), how strongly gravity
/// pulls the arrow, and the string drawn between the limb tips (<see cref="StringTop"/>, <see cref="StringBottom"/>, in
/// the sprite's local unit square, the space <see cref="Player.HeldItemPose.SpriteMatrix"/> places). A webshot bow's arrows
/// also string temporary webs where they strike (<see cref="Webs"/>). A slingshot (<see cref="Fork"/>) shoots any of
/// several items (<see cref="AlsoShoots"/> beside <see cref="AmmoId"/>), each adding its own thrown damage.
/// </summary>
public sealed record BowProfile(
    ushort AmmoId,
    float Speed,
    float Damage,
    float GravityScale,
    Vector2 StringTop,
    Vector2 StringBottom,
    float StringThickness,
    Rgba StringColor,
    WebShot? Webs = null)
{
    /// <summary>More items it shoots and spends when the player carries none of <see cref="AmmoId"/>, in order of
    /// preference (<see cref="Interaction.BowShot.AmmoIn"/>); empty for a bow that shoots one thing.</summary>
    public ushort[] AlsoShoots { get; init; } = [];

    /// <summary>A slingshot: held upright with its fork facing the shooter and the band between its prong tips
    /// (<see cref="StringTop"/>, <see cref="StringBottom"/>) stretching back to the pouch, rather than a bow standing
    /// edge-on that bends (<see cref="Player.Posing.BowString.Held"/>).</summary>
    public bool Fork { get; init; }

    /// <summary>How many arrows one draw shoots, side by side and parallel, for one unit of ammo; each deals the bow's
    /// whole <see cref="Damage"/>.</summary>
    public int Arrows { get; init; } = 1;

    /// <summary>Blocks between two neighboring arrows of one draw, which are laid out evenly about the aim line.</summary>
    public float Spread { get; init; }

    /// <summary>What two arrows of one full draw in the same mob do to it, or null for nothing.</summary>
    public VolleyPin? Pin { get; init; }

    /// <summary>The swarm that streams after its arrow, more of it the further it is drawn, or null for none.</summary>
    public SwarmCall? Swarm { get; init; }

    /// <summary>What its shot leaves in the air at a full draw, and less of at a weaker one.</summary>
    public ShotLook FullDraw { get; init; } = ShotLook.Air;

    /// <summary>How far off the aim line, to the right in blocks, arrow <paramref name="index"/> of
    /// <paramref name="arrows"/> flies when neighbors are <paramref name="spacing"/> apart.</summary>
    public static float OffsetOf(int index, int arrows, float spacing) => (index - (arrows - 1) * 0.5f) * spacing;

    /// <summary>Whether it shoots <paramref name="id"/>.</summary>
    public bool Shoots(ushort id) => id != 0 && (id == AmmoId || Array.IndexOf(AlsoShoots, id) >= 0);

    // The grip's default depth off the string, as a share of the chord
    private const float DefaultBraceShare = 0.33f;

    /// <summary>The bow's grip in the sprite's local unit square: the middle of its limbs, which the bow hand holds
    /// and the bow bends about. Unless the item names one it is taken off the middle of the string, to the side the
    /// limbs bow toward (the left of the chord from the bottom tip to the top one).</summary>
    public Vector2 Grip
    {
        get
        {
            if (_grip is { } grip) return grip;
            var chord = StringTop - StringBottom;
            return (StringTop + StringBottom) * 0.5f + new Vector2(-chord.Y, chord.X) * DefaultBraceShare;
        }
        init => _grip = value;
    }

    private readonly Vector2? _grip;
}

/// <summary>The status effect a full draw's double hit puts on a mob, for <see cref="Seconds"/> (a big mob takes a share
/// and a boss none, and a mob just held is not held again at once:
/// <see cref="Magic.Arcana.Casting.HoldResistance"/>).</summary>
public sealed record VolleyPin(string Effect, float Seconds);

/// <summary>The temporary webs a webshot bow's arrow strings where it strikes (<see cref="Simulation.Dens.TempWebs"/>):
/// <see cref="Min"/>..<see cref="Max"/> webs in the open cells within <see cref="Radius"/> blocks of the hit, each lasting
/// <see cref="Seconds"/>.</summary>
public sealed record WebShot(int Min, int Max, float Seconds, float Radius);
