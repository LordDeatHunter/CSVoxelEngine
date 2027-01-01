using System.Numerics;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Railway.Carts;

/// <summary>
/// One cart on the track graph: the span it is on, how far along it from the span's node A (<see cref="Distance"/>) and
/// its signed speed along it (+ toward B), the rider (a connected player's id, <see cref="LocalRider"/> for the
/// singleplayer or hosting player, 0 for none), the rider's input and, for a chest cart, its chest. Its pose
/// (<see cref="Position"/>, <see cref="Forward"/>, <see cref="Lean"/>) is the step's; the one drawn between two steps
/// blends the previous step's into it (<see cref="PoseAt"/>), so it moves smoothly at any frame rate. Main thread only.
/// </summary>
public sealed class Cart(int id, CartKind kind)
{
    /// <summary>The rider id of the local player on a world that owns its camera (singleplayer).</summary>
    public const int LocalRider = -1;

    public int Id { get; } = id;
    public CartKind Kind { get; } = kind;

    public int SpanId { get; set; }

    /// <summary>Blocks along the span from its node A.</summary>
    public float Distance { get; set; }

    /// <summary>Signed speed along the span, in blocks per second (+ toward its node B).</summary>
    public float Speed { get; set; }

    /// <summary>Who rides it: a connected player's id, <see cref="LocalRider"/>, or 0 for nobody.</summary>
    public int Rider { get; set; }

    /// <summary>What its rider does this step.</summary>
    public CartInput Input { get; set; }

    /// <summary>The horizontal way its rider looks (to start a push from a stand).</summary>
    public Vector3 RiderLook { get; set; } = Vector3.UnitX;

    /// <summary>A chest cart's load; null for a plain one.</summary>
    public ChestState? Chest { get; set; }

    /// <summary>Where it stands on the bed at the last step.</summary>
    public Vector3 Position { get; set; }

    /// <summary>The unit direction of its span toward B at the last step.</summary>
    public Vector3 Forward { get; set; } = Vector3.UnitX;

    /// <summary>How far it leans into the curve, in radians (positive leans toward its right, facing B).</summary>
    public float Lean { get; set; }

    /// <summary>The pose of the step before, for the blend between steps.</summary>
    public (Vector3 Position, Vector3 Forward, float Lean) Previous { get; set; }

    /// <summary>The hits it took lately and the seconds since the last, toward breaking it.</summary>
    public int Hits { get; set; }
    public float SinceHit { get; set; }

    /// <summary>Set by a step that ended at the end of track too fast: its rider tips off.</summary>
    public bool Tipped { get; set; }

    /// <summary>The pose between the step before and the last, <paramref name="blend"/> 0..1 of the way.</summary>
    public (Vector3 Position, Vector3 Forward, float Lean) PoseAt(float blend)
    {
        var forward = Vector3.Lerp(Previous.Forward, Forward, blend);
        return (Vector3.Lerp(Previous.Position, Position, blend),
            forward.LengthSquared() > 1e-6f ? Vector3.Normalize(forward) : Forward,
            Previous.Lean + (Lean - Previous.Lean) * blend);
    }

    /// <summary>Starts the blend over from the current pose (a cart placed, snapped or restored).</summary>
    public void SettlePose() => Previous = (Position, Forward, Lean);
}
