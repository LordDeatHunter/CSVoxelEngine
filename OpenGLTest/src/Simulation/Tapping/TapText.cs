namespace VoxelEngine.Simulation.Tapping;

/// <summary>The warnings a refused tap shows, one sentence each in the style of the mount refusal, and the readout of
/// a running one. GL-free, so the tests read the same words.</summary>
public static class TapText
{
    /// <summary>Nothing that holds liquid in the offhand.</summary>
    public const string NoContainer = "Hold a fluid container in your offhand to catch the latex";

    /// <summary>The aim is not on a tap hole.</summary>
    public const string NotAHole = "That is not a tap hole";

    /// <summary>The hole is drained and has not filled again yet.</summary>
    public const string Dry = "This tap hole is dry for now";

    /// <summary>The trunk is too thin to carry tap holes yet.</summary>
    public const string TooYoung = "This rubber tree is too young to tap";

    /// <summary>The container already holds another liquid or metal, named.</summary>
    public static string HoldsOther(string container, string held) =>
        $"Your {container.ToLowerInvariant()} already holds {held.ToLowerInvariant()}";

    /// <summary>The container holds all the latex it can.</summary>
    public static string Full(string container) => $"Your {container.ToLowerInvariant()} is full";
}
