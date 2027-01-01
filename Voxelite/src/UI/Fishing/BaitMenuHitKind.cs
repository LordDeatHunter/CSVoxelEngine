namespace VoxelEngine.UI.Fishing;

/// <summary>What a point on the bait menu lands on (<see cref="BaitMenuLayout.HitAt"/>).</summary>
public enum BaitMenuHitKind
{
    /// <summary>Off the panel.</summary>
    None,

    /// <summary>On the panel, but on no card or button.</summary>
    Panel,

    /// <summary>A bait card: put that bait on the hook.</summary>
    Bait,

    /// <summary>The TAKE OFF button: the hook's bait goes back into the inventory.</summary>
    TakeOff,

    /// <summary>The CLOSE button.</summary>
    Close,
}
