namespace VoxelEngine.UI.Circle;

/// <summary>What <see cref="CircleScreenLayout.HitAt"/> found, and which one of its kind.</summary>
public readonly record struct CircleScreenHit(CircleScreenHitKind Kind, int Index = 0)
{
    /// <summary>The circle place this is (<see cref="CirclePlaces"/>), or null off the circle.</summary>
    public int? Place => Kind switch
    {
        CircleScreenHitKind.Heart => CirclePlaces.Heart,
        CircleScreenHitKind.Place => Index,
        _ => null,
    };
}
