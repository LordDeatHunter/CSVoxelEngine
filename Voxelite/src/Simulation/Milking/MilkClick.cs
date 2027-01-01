namespace VoxelEngine.Simulation.Milking;

/// <summary>What a right-click on an animal with a container in hand came to (<see cref="MilkInteraction.TryUse"/>).</summary>
internal enum MilkClick
{
    /// <summary>No milking at all: the click goes on down the chain.</summary>
    None,

    /// <summary>The milk runs for as long as the button stays down.</summary>
    Started,

    /// <summary>Refused, with a warning (and, for a wild animal, its answer).</summary>
    Refused,
}
