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
/// How a kind carries a rider (the entity file's <c>mount</c>): its <see cref="Kind"/>, the seat (the top of the
/// saddle in the unanimated model, in blocks, the model's front toward -Z), and the numbers its ridden motion
/// (<see cref="Player.Riding.MountMotion"/>) and the server's check of it (<see cref="Player.Riding.MountMoveRules"/>)
/// both read, so a later mount is a JSON block. GL-free.
/// </summary>
/// <param name="Kind">Walker or flyer.</param>
/// <param name="Seat">Where the rider's hips sit, in blocks from the model origin at its feet.</param>
/// <param name="Speed">Its top speed, in blocks a second.</param>
/// <param name="JumpSpeed">A walker's jump, in blocks a second upward (0: it never jumps).</param>
/// <param name="ClimbSpeed">A flyer's climb and dive, in blocks a second.</param>
/// <param name="StepUp">The highest step a walker climbs without a jump, in blocks.</param>
/// <param name="SwimFactor">A walker's share of its speed afloat.</param>
/// <param name="CeilingBlocks">How high over the ground below it a flyer can climb, in blocks.</param>
public sealed record MountSpec(MountKind Kind, Vector3 Seat, float Speed, float JumpSpeed, float ClimbSpeed,
    float StepUp, float SwimFactor, float CeilingBlocks)
{
    /// <summary>Whether the mount flies.</summary>
    public bool Flies => Kind == MountKind.Flying;
}
