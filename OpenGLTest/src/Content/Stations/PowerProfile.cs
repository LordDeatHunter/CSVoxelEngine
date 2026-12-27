namespace VoxelEngine.Content.Stations;

/// <summary>What a power block does in its network (plans/TODO.md P-19).</summary>
public enum PowerKind : byte
{
    /// <summary>Carries the turn from cell to cell along its axis.</summary>
    Shaft,

    /// <summary>A source a player turns by hand: each turn spins the network up, and the spin runs down.</summary>
    Crank,

    /// <summary>A source that turns while water stands in or runs through its rim.</summary>
    WaterWheel,

    /// <summary>A source that turns while the disc its sails sweep is open air, faster the higher it stands.</summary>
    Windmill,

    /// <summary>A source that turns while it touches a lit boiler with water at it (<c>SteamSupply</c>).</summary>
    SteamEngine,

    /// <summary>A machine the network drives (it reads the network's speed at its cell).</summary>
    Machine,

    /// <summary>Carries the turn along its axis, its fast end (its model's north face: the side it faces, the bottom when
    /// upright) turning <see cref="PowerProfile.GearboxRatio"/> times as fast as its slow end. Stands still in the
    /// chunk.</summary>
    Gearbox,

    /// <summary>A shaft a right-click engages or disengages (its state byte's <see cref="PowerProfile.ClutchOpenBit"/>):
    /// disengaged it joins nothing.</summary>
    Clutch,

    /// <summary>A junction that takes the turn on any side and gives it out of every side: it joins any block that lies
    /// along the axis toward it, another hub or a machine on all six sides, whatever its own axis
    /// (<c>PowerNetworks.Joins</c>), at the same speed. Stands still in the chunk.</summary>
    Hub,

    /// <summary>A source its electric network turns (an electric motor, <see cref="ElectricKind.Motor"/>), slower when that
    /// network is short.</summary>
    Motor,
}

/// <summary>
/// A block's <c>power</c> object compiled (<see cref="BlockType.Power"/>): its <see cref="Kind"/> and, for a source, the
/// speed it gives its network at full strength (<see cref="Output"/>, turns a second scaled by
/// <c>PowerConfig.RevolutionsPerSecond</c>) and the load it carries while it runs (<see cref="Capacity"/>); for a machine,
/// what it does (<see cref="Machine"/>), the seconds one unit takes at speed 1 (<see cref="Seconds"/>, a stamp mill's or a
/// sawmill's) and the load it puts on its network (<see cref="Draw"/>). Every power block lies along the axis its state
/// byte names (it is placed with <c>axisFromFace</c>); all but a machine, a gearbox and a hub are one rotor spinning about
/// it (<see cref="Spins"/>). What moves on any of them is its model's to say (its <c>parts</c>,
/// <see cref="VoxelEngine.Content.Models.ModelPart"/>): the part pass draws those elements and the chunk the rest.
/// </summary>
public sealed record PowerProfile(PowerKind Kind, float Output, MachineKind Machine = MachineKind.None, float Seconds = 0f,
    float Capacity = 0f, float Draw = 0f)
{
    /// <summary>Whether it drives its network on its own (a crank, a water wheel, a windmill, a steam engine, a motor).</summary>
    public bool IsSource => Kind is PowerKind.Crank or PowerKind.WaterWheel or PowerKind.Windmill or PowerKind.SteamEngine
        or PowerKind.Motor;

    /// <summary>Whether the whole block is a rotor (everything but a machine, a gearbox, a hub and a motor): its end drives a
    /// quern, and its icon is fitted to a slot about its axle.</summary>
    public bool Spins => Kind is not (PowerKind.Machine or PowerKind.Gearbox or PowerKind.Hub or PowerKind.Motor);

    /// <summary>The largest output a source may give.</summary>
    public const float MaxOutput = 4f;

    /// <summary>The largest capacity a source carries or draw a machine puts on its network.</summary>
    public const float MaxLoad = 1000f;

    /// <summary>How many times as fast a gearbox's fast end turns as its slow end.</summary>
    public const int GearboxRatio = 2;

    /// <summary>The state bit of a disengaged clutch (bits 0..2 are its axis, as for every power block).</summary>
    public const byte ClutchOpenBit = 8;
}
