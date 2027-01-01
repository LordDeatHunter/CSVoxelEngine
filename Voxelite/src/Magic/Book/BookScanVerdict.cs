namespace VoxelEngine.Magic.Book;

/// <summary>What the authoritative side makes of a scan (<see cref="BookScans"/>).</summary>
public enum BookScanVerdict
{
    /// <summary>The scan stands: the study answered it (new, already studied or carrying nothing).</summary>
    Scanned,
    /// <summary>The book is not in the scanner's main hand.</summary>
    NoBook,
    /// <summary>The scanner's own ray rests on nothing, or on another thing than the scan names (out of reach, or
    /// something in the way).</summary>
    NotAimedAt,
    /// <summary>The scan was not begun on this thing, or was held for too short a time.</summary>
    TooFast,
    /// <summary>The moment is not there (the weather, the sky or the place say otherwise).</summary>
    NoMoment,
    /// <summary>The item is not in the scanner's inventory.</summary>
    NotCarried,
}
