namespace VoxelEngine.Player.Guard;

/// <summary>Where a player's guard is (<see cref="PlayerGuard"/>).</summary>
public enum GuardState : byte
{
    /// <summary>Not guarding: the button is up, or nothing in hand guards.</summary>
    Lowered,

    /// <summary>Coming up: the raise has been paid, and the guard turns nothing until it is up.</summary>
    Raising,

    /// <summary>Up: the next blow it can turn is blocked.</summary>
    Up,

    /// <summary>Spent: it blocked a blow (or the raise could not be paid). It stays down until the button is released
    /// and pressed again.</summary>
    Spent,
}
