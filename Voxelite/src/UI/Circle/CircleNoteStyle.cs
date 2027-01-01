namespace VoxelEngine.UI.Circle;

/// <summary>How a line of the circle screen's note is written.</summary>
public enum CircleNoteStyle : byte
{
    /// <summary>The spell's name, or what stands in for it.</summary>
    Title,

    Body,

    /// <summary>A lesser remark, in faded ink.</summary>
    Faint,

    /// <summary>What the ring does to itself: a cancel, a fusion, a double.</summary>
    Warning,

    /// <summary>A number line of a known spell.</summary>
    Stat,

    /// <summary>Something the bind still lacks.</summary>
    Missing,
}
