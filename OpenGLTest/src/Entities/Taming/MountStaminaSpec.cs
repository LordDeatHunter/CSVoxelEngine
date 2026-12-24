namespace VoxelEngine.Entities.Taming;

/// <summary>
/// A mount's stamina (the entity file's <c>mount.stamina</c>): the pool, what a sprint, a jump and a flyer's climb cost,
/// and how fast it comes back, faster while it walks or stands on the ground than while it swims, flies or is in the
/// air. GL-free.
/// </summary>
/// <param name="Max">The size of the pool.</param>
/// <param name="SprintPerSecond">A walker's drain while it sprints, per second.</param>
/// <param name="JumpCost">What one jump costs; a jump the pool cannot pay does not happen.</param>
/// <param name="ClimbPerSecond">A flyer's drain while it climbs, per second.</param>
/// <param name="RegenPerSecond">The refill per second while it walks or stands on the ground (or rests unridden).</param>
/// <param name="AirRegenPerSecond">The refill per second while it swims, flies level or is in the air.</param>
public sealed record MountStaminaSpec(float Max, float SprintPerSecond, float JumpCost, float ClimbPerSecond,
    float RegenPerSecond, float AirRegenPerSecond);
