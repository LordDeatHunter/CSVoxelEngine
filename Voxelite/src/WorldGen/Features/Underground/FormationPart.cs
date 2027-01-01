namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// The parts a cave formation is built of, from its point to its root: a one-cell formation is a lone tip, a two-cell
/// one a middle over (or under) its tip, a longer one a thick base at the rock, middles, and the tip. Each rock's parts
/// are blocks of their own (<see cref="CaveFormationGenerator.HangingPart"/>), the tips keeping the one-cell
/// formations' names.
/// </summary>
public enum FormationPart
{
    /// <summary>The thin point, also the whole of a one-cell formation.</summary>
    Tip,

    /// <summary>The tapering middle, also where the two halves of a column meet.</summary>
    Middle,

    /// <summary>The thick root against the rock.</summary>
    Base,
}
