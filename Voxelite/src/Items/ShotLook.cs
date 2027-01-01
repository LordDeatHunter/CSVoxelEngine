namespace VoxelEngine.Items;

/// <summary>
/// What a bow's shot looks like at a full draw (a bow item's <c>bow.fullDraw</c>; a weaker draw leaves less of the same,
/// <see cref="Particles.Sprites.ShotIntensity"/>), as sprite particle names: the streak laid
/// along the arrow's path, the curls left in a helix about it, the ring its release opens, the burst where it ends and
/// the chips that burst throws; null for one it goes without. Drawn by <see cref="Particles.Sprites.ChargedShotTrails"/>.
/// </summary>
/// <param name="Tinted">Whether the burst and the chips take the color of what was shot (a slingshot's stone).</param>
public sealed record ShotLook(string? Streak, string? Curl, string? Flash, string? Burst, string? Chips, bool Tinted)
{
    /// <summary>Parted air and chips of flint: a bow that names no look of its own, and a shot whose bow is not known.</summary>
    public static readonly ShotLook Air = new("air_streak", "air_curl", "air_ring", "air_burst", "flint_chip", false);
}
