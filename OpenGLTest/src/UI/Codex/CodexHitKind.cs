namespace VoxelEngine.UI.Codex;

/// <summary>What a point on the codex screen lands on.</summary>
public enum CodexHitKind
{
    /// <summary>Outside the book.</summary>
    None,

    /// <summary>The book itself: where a dragged item is dropped to be studied.</summary>
    Book,

    /// <summary>An aspect in the left page's list; the index is the aspect's.</summary>
    Aspect,

    /// <summary>A held item in the study strip; the index is its row's.</summary>
    Item
}
