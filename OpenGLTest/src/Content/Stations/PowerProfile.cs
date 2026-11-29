namespace VoxelEngine.Content.Stations;

/// <summary>What a power block does in its network (plans/TODO.md P-19).</summary>
public enum PowerKind : byte
{
    /// <summary>Carries the turn from cell to cell along its axis.</summary>
    Shaft,

    /// <summary>A source a player turns by hand: each turn spins the network up, and the spin runs down.</summary>
    Crank,

    /// <summary>A source that turns while water touches it.</summary>
    WaterWheel,

    /// <summary>A machine the network drives (it reads the network's speed at its cell).</summary>
    Machine,
}

/// <summary>
/// A block's <c>power</c> object compiled (<see cref="BlockType.Power"/>): its <see cref="Kind"/> and, for a source, the
/// speed it gives its network at full strength (<see cref="Output"/>, turns a second scaled by
/// <c>PowerConfig.RevolutionsPerSecond</c>); for a machine, what it does (<see cref="Machine"/>) and the seconds one unit
/// takes at speed 1 (<see cref="Seconds"/>, a crusher's or a sawmill's). Every power block lies along the axis its state
/// byte names (it is placed with <c>axisFromFace</c>); all but a machine spin about it as a whole, drawn by the power pass
/// rather than the chunk, and a machine stands still in the chunk.
/// </summary>
public sealed record PowerProfile(PowerKind Kind, float Output, MachineKind Machine = MachineKind.None, float Seconds = 0f)
{
    /// <summary>Whether it drives its network on its own (a crank, a water wheel).</summary>
    public bool IsSource => Kind is PowerKind.Crank or PowerKind.WaterWheel;

    /// <summary>The largest output a source may give.</summary>
    public const float MaxOutput = 4f;
}
