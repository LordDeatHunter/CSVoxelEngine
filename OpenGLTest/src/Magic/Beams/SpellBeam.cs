using System.Numerics;

namespace VoxelEngine.Magic.Beams;

/// <summary>One beam's laser on screen: from where it leaves (a staff's tip, a payload's landing) to where it lands, in
/// its element's color and glow.</summary>
public sealed class SpellBeam
{
    /// <summary>Where the laser starts.</summary>
    public Vector3 From { get; internal set; }

    /// <summary>Where it ends.</summary>
    public Vector3 To { get; internal set; }

    /// <summary>Its sRGB color.</summary>
    public Vector3 ColorSrgb { get; internal set; }

    /// <summary>The element's glow, 0..1: the share of its light the bloom blurs.</summary>
    public float Glow { get; internal set; }

    /// <summary>Seconds since a flashed beam was cast.</summary>
    public float Age { get; internal set; }

    /// <summary>How much of it shows, 0..1: its opacity and the share of its width. A flashed beam's is
    /// <see cref="SpellBeams.Alpha"/> of its age; a held channel's swells in and thins out through its tail.</summary>
    public float Strength { get; internal set; } = 1f;

    /// <summary>Whether it is a held channel's laser (<see cref="Channels.ChannelBeams"/>): wider, with a flare at
    /// each end.</summary>
    public bool Held { get; internal set; }

    /// <summary>How wide it is, in shares of its kind's own width (a boss's beams are broader than any staff's).</summary>
    public float Width { get; internal set; } = 1f;

    /// <summary>Whether its far end is on something (a cell or a mob) rather than spent in the air.</summary>
    public bool Landed { get; internal set; }
}
