namespace VoxelEngine.Player;

/// <summary>What the player is doing this frame, which sets how fast stamina refills (<see cref="PlayerStamina"/>):
/// the less, the faster.</summary>
public enum StaminaActivity : byte
{
    /// <summary>Standing still on the ground or idle in water: the fastest refill.</summary>
    Idle,

    /// <summary>Walking, sneaking or swimming.</summary>
    Walking,

    /// <summary>In the air (a jump, a fall): a slow refill.</summary>
    Airborne,

    /// <summary>Sprinting: no refill, a steady drain.</summary>
    Sprinting,

    /// <summary>Swimming with sprint held (boost strokes): no refill, and no drain beyond what each boost pays.</summary>
    SwimBoosting,

    /// <summary>Hanging from or climbing a ledge: no refill; the grip pays its own drain (<c>Ledge.LedgeClimb</c>).</summary>
    Clinging,
}
