using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.Taming;

/// <summary>How a mount moves under its rider.</summary>
public enum MountKind : byte
{
    /// <summary>A walker: steered over the ground, steps up and jumps (the camel).</summary>
    Ground,

    /// <summary>A flyer: flies where its rider looks, under a ceiling over the ground (the dragonfly).</summary>
    Flying,
}

/// <summary>
/// How a kind carries its riders (the entity file's <c>mount</c>): its <see cref="Kind"/>, its seats (the top of each on
/// the saddle in the unanimated model, in blocks, the model's front toward -Z; the first is the front seat, whose rider
/// steers), and the numbers its ridden motion (<see cref="Player.Riding.MountMotion"/>) and the server's check of it
/// (<see cref="Player.Riding.MountMoveRules"/>) both read, so a later mount is a JSON block. GL-free.
/// </summary>
/// <param name="Kind">Walker or flyer.</param>
/// <param name="Seats">Where each rider's hips sit, in blocks from the model origin at its feet, front seat first; one
/// saddle opens them all.</param>
/// <param name="Speed">Its top speed, in blocks a second: a walker's sprint, a flyer's flight.</param>
/// <param name="WalkSpeed">A walker's pace without a sprint (and the most it does while exhausted), in blocks a second.</param>
/// <param name="JumpSpeed">A walker's jump, in blocks a second upward (0: it never jumps).</param>
/// <param name="ClimbSpeed">A flyer's climb and dive, in blocks a second.</param>
/// <param name="StepUp">The highest step a walker climbs without a jump, in blocks.</param>
/// <param name="SwimFactor">A walker's share of its speed afloat.</param>
/// <param name="CeilingBlocks">How high over the ground below it a flyer can climb, in blocks.</param>
/// <param name="Stamina">What its sprints, jumps and climbs cost and how fast it recovers.</param>
/// <param name="Pose">How its riders sit.</param>
/// <param name="TurnRate">A gliding flyer's fastest turn, in radians a second; 0 for a mount that goes any way at once.</param>
/// <param name="OpenSky">Whether its ceiling ends over the clouds (<see cref="TamingConfig.OpenSkyY"/>).</param>
/// <param name="ViewPull">How much further back (X) and higher (Y) the shoulder camera stands behind a rider of so big a
/// body, in blocks.</param>
/// <param name="Chests">The chests it can be given to carry, or null for a kind that carries none.</param>
public sealed record MountSpec(MountKind Kind, IReadOnlyList<Vector3> Seats, float Speed, float WalkSpeed, float JumpSpeed,
    float ClimbSpeed, float StepUp, float SwimFactor, float CeilingBlocks, MountStaminaSpec Stamina, RiderPose Pose,
    float TurnRate = 0f, bool OpenSky = false, Vector2 ViewPull = default, MountChestSpec? Chests = null)
{
    /// <summary>The most seats a mount may have (<see cref="TameBond"/> keeps a rider per seat).</summary>
    public const int MaxSeats = 4;

    /// <summary>Whether the mount flies.</summary>
    public bool Flies => Kind == MountKind.Flying;

    /// <summary>Whether it is a flyer that only goes where its nose points, comes round in wide turns and never lands: it
    /// hovers, so its riders get off onto the ground beside or under it.</summary>
    public bool Glides => TurnRate > 0f;

    /// <summary>The front seat, whose rider steers.</summary>
    public Vector3 Seat => Seats[0];

    /// <summary>How many riders it carries.</summary>
    public int SeatCount => Seats.Count;
}
