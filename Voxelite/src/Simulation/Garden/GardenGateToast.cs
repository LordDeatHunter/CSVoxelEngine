namespace VoxelEngine.Simulation.Garden;

/// <summary>The short line a hand on a shut garden gate reads; GL-free.</summary>
public static class GardenGateToast
{
    /// <summary>What <paramref name="answer"/> says, or null for a gate that opens, which speaks for itself.</summary>
    public static string? Of(GardenGateAnswer answer) => answer switch
    {
        GardenGateAnswer.NeedsKey => "A small key would fit here",
        GardenGateAnswer.NeedsPuzzle => "The bud stays shut: something here is unsolved",
        GardenGateAnswer.NeedsFight => "Thorns bar the way until the fight is won",
        GardenGateAnswer.NeedsFloor => "The sigil sleeps until every room of this floor is finished",
        GardenGateAnswer.NeedsBoss => "It will not open while the garden's heart still beats",
        _ => null,
    };
}
