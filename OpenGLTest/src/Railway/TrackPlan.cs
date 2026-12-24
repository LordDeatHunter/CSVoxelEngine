using System.Numerics;

namespace VoxelEngine.Railway;

/// <summary>Why a span cannot be laid, or <see cref="Ok"/>.</summary>
public enum TrackVerdict : byte
{
    Ok = 0,
    TooShort,
    TooLong,
    TooSharp,
    TooSteep,
    Blocked,
    NoGround,
    NotLoaded,
    NoRails,
    OutOfReach,
}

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
        _ => "",
    };
}

/// <summary>
/// One end of a planned span: an existing node (<see cref="NodeId"/> not 0) and the side the span hangs off, or a new
/// node at <see cref="Position"/> with <see cref="Yaw"/> and <see cref="Grade"/> whose side is <see cref="Sign"/>.
/// <see cref="Outward"/> is the unit direction the span leaves this end in.
/// </summary>
public readonly record struct TrackEnd(int NodeId, Vector3 Position, float Yaw, float Grade, int Sign)
{
    /// <summary>The unit direction the span leaves this end in.</summary>
    public Vector3 Outward => Vector3.Normalize(TrackHeading.Horizontal(Yaw) + new Vector3(0f, Grade, 0f)) * Sign;
}
