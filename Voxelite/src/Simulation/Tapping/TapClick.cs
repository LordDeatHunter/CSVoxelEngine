namespace VoxelEngine.Simulation.Tapping;

/// <summary>What a sap extractor's right-click did (<see cref="TapInteraction.TryUse"/>).</summary>
internal enum TapClick
{
    /// <summary>Not the extractor's click: nothing in hand taps, or it aims at nothing.</summary>
    None,

    /// <summary>A tap started on the hole aimed at.</summary>
    Started,

    /// <summary>Refused with a warning.</summary>
    Refused,
}
