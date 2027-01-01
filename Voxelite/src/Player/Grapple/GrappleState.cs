namespace VoxelEngine.Player.Grapple;

/// <summary>Where a grappling hook is (<see cref="GrappleHook"/>), as the wire carries it too.</summary>
public enum GrappleState : byte
{
    /// <summary>On the belt: nothing thrown.</summary>
    Idle,

    /// <summary>Thrown and flying out along its line.</summary>
    Flying,

    /// <summary>Bitten into a block: the rope holds the body.</summary>
    Attached,

    /// <summary>Missed or let go, winding back to the hand.</summary>
    Returning,
}
