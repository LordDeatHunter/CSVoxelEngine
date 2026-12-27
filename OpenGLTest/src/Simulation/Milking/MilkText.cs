namespace VoxelEngine.Simulation.Milking;

/// <summary>The warnings a refused milking shows, one sentence each in the style of the tapping's. GL-free, so the tests
/// read the same words.</summary>
public static class MilkText
{
    /// <summary>A wild animal does not stand for it.</summary>
    public const string Wild = "It has to be tame before it lets you milk it";

    /// <summary>Somebody else's animal.</summary>
    public const string NotYours = "That animal answers to someone else";

    /// <summary>It was milked empty a while ago.</summary>
    public static string Dry(string animal) => $"The {animal.ToLowerInvariant()} has no milk for now";
}
