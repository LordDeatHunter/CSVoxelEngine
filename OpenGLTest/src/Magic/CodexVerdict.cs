namespace VoxelEngine.Magic;

/// <summary>Whether an item may be studied in the codex, and if not, why (<see cref="CodexStudy.Judge"/>).</summary>
public enum CodexVerdict
{
    /// <summary>The item is studied.</summary>
    Study,

    /// <summary>The player holds no codex.</summary>
    NoCodex,

    /// <summary>The item carries no aspect: there is nothing to learn from it.</summary>
    NoAspect,

    /// <summary>The player has studied this item before.</summary>
    AlreadyStudied,

    /// <summary>The player holds fewer of the item than one study spends.</summary>
    NotEnough
}
