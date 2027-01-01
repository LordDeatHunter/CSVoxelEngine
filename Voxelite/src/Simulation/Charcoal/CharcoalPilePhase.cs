namespace VoxelEngine.Simulation.Charcoal;

/// <summary>Where a lit log pile is: smoldering under its cover, or burning after the cover stood open too long.</summary>
public enum CharcoalPilePhase : byte
{
    /// <summary>Lit and charring; it only makes progress while every face is covered.</summary>
    Smoldering,

    /// <summary>The air got in: it burns out, and what had not charred becomes ash.</summary>
    Burning,
}
