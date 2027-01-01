namespace VoxelEngine.UI.Book;

/// <summary>What a point on the Codex Arcana menu lands on.</summary>
public enum BookMenuHitKind
{
    None,
    /// <summary>A page tab; the index is its <see cref="BookMenuTab"/>.</summary>
    Tab,
    Close,
    /// <summary>An aspect's cell; the index is its place in the page's order (base aspects, then fused).</summary>
    Aspect,
    /// <summary>The study page's search field.</summary>
    Search,
    /// <summary>An item's cell on the study page; the index is its place in the shown list.</summary>
    Item,
    /// <summary>The right page of the study page, where a dragged item is dropped.</summary>
    StudyPlate,
    /// <summary>A spell's row; the index is its place in the shown list.</summary>
    Spell,
    Rename,
    RenameField,
    /// <summary>Anywhere else on the book.</summary>
    Book,
}
