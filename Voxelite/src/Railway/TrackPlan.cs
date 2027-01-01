using VoxelEngine.Simulation.Garden;

namespace VoxelEngine.Railway;

/// <summary>
/// One span as a player would lay it (<see cref="TrackPlanner.Plan"/>): its ends (an existing node and its side, or a
/// new node's position, yaw and grade), the curve between them, the rails it costs and whether the rules allow it.
/// The ghost draws it green or red with <see cref="Reason"/>; laying it is <see cref="TrackPlanner.Lay"/>. GL-free.
/// </summary>
public sealed record TrackPlan(
    TrackEnd Start,
    TrackEnd End,
    TrackCurve Curve,
    int Rails,
    TrackVerdict Verdict)
{
    /// <summary>Whether the rules allow it.</summary>
    public bool Ok => Verdict == TrackVerdict.Ok;

    /// <summary>The one short reason the ghost shows, empty when it is fine.</summary>
    public string Reason => ReasonOf(Verdict, Rails);

    /// <summary>The same plan judged again (a rail count the layer cannot pay).</summary>
    public TrackPlan With(TrackVerdict verdict) => this with { Verdict = verdict };

    /// <summary>The short text of a verdict.</summary>
    public static string ReasonOf(TrackVerdict verdict, int rails) => verdict switch
    {
        TrackVerdict.Ok => "",
        TrackVerdict.TooShort => "Too short",
        TrackVerdict.TooLong => "Too long",
        TrackVerdict.TooSharp => "Too sharp",
        TrackVerdict.TooSteep => "Too steep",
        TrackVerdict.Blocked => "Blocked",
        TrackVerdict.NoGround => "No ground under it",
        TrackVerdict.NotLoaded => "Not loaded",
        TrackVerdict.NoRails => $"Needs {rails} rails",
        TrackVerdict.OutOfReach => "Out of reach",
        TrackVerdict.Refused => GardenManager.RefusalText,
        _ => "",
    };
}
