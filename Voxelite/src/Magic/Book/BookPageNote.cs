namespace VoxelEngine.Magic.Book;

/// <summary>What the open page says about the thing it shows.</summary>
public enum BookPageNote
{
    /// <summary>A hold under way: the picture is being inked and, near its end, the aspects rise.</summary>
    Scanning,
    /// <summary>The scan just completed: the whole picture and its aspects, until the page turns.</summary>
    Written,
    /// <summary>The thing is already in the study: its picture and aspects stand at once.</summary>
    Studied,
    /// <summary>The thing carries no aspect: its picture stands with none.</summary>
    Nothing,
}
