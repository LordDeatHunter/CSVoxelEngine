namespace VoxelEngine.Content.Blocks;

/// <summary>What a pipe block carries (its <c>pipe</c> object, plans/TODO.md P-20); pipes of different kinds never join.</summary>
public enum PipeKind : byte
{
    /// <summary>Not a pipe.</summary>
    None,

    /// <summary>Carries items between chests and machines.</summary>
    Item,

    /// <summary>Carries fluids.</summary>
    Fluid,

    /// <summary>Carries aspect gas from alembics to orb tables.</summary>
    Gas,
}
