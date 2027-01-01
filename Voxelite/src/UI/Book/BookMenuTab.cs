namespace VoxelEngine.UI.Book;

/// <summary>The Codex Arcana menu's pages.</summary>
public enum BookMenuTab
{
    /// <summary>Every aspect: learned, in progress or still unknown.</summary>
    Aspects,
    /// <summary>The inventory's items, studied by a click or a drop; none is used up.</summary>
    Study,
    /// <summary>The discovered spells, each with its circle and its name.</summary>
    Spells,
    /// <summary>The Field Guide's own pages (<see cref="VoxelEngine.UI.Guide.GuideView"/>), all there is in a Field Guide.</summary>
    Guide,
}
