namespace VoxelEngine.Content.Stations;

/// <summary>What a powered machine does with the turn its network gives it (plans/TODO.md P-21).</summary>
public enum MachineKind : byte
{
    /// <summary>Not a machine.</summary>
    None,

    /// <summary>Crushes its input by the quern's recipes (<c>recipes/crush</c>), every unit, result and byproducts.</summary>
    Crush,

    /// <summary>Saws its input by the sawmill's recipes (<c>recipes/saw</c>): logs into planks and sawdust.</summary>
    Saw,

    /// <summary>Pumps a lit bloomery or carburizing smeltery whose tuyere it stands against, a stroke at a time.</summary>
    Bellows,

    /// <summary>Washes its input by the ore washer's recipes (<c>recipes/wash</c>) while water touches it: crushed ore into
    /// washed ore and a trace metal's flecks.</summary>
    Wash,

    /// <summary>Lands a tool hit on the work station under it (an anvil, a fleshing beam, a leather table) every
    /// <see cref="PowerProfile.Seconds"/> at speed 1, as a hand's hammer would.</summary>
    Hammer,

    /// <summary>Crafts its picked workbench recipe out of the chests on its pulling sides, one craft every
    /// <see cref="PowerProfile.Seconds"/> at speed 1, and pushes the result out like a stamp mill.</summary>
    Assemble,

    /// <summary>Drives the carts on the track beside it (<c>Railway.RailWorld</c>): while its network turns it pushes them
    /// along, standing still it brakes them.</summary>
    Drive,

    /// <summary>Winds wire into springs by the spring coiler's recipes (<c>recipes/coil</c>): the only way to a spring.</summary>
    Coil,

    /// <summary>Cuts its input by the cutter's recipes (<c>recipes/cutter</c>: plates into wire, glass into panes) and by
    /// every saw bench recipe of one block that is not wood (stone into slabs and stairs).</summary>
    Cut,

    /// <summary>Turns its network's turn into electricity (<c>Electricity.ElectricManager</c>): it works no stack and no
    /// stroke.</summary>
    Dynamo,
}

/// <summary>The rules every machine kind shares.</summary>
public static class MachineKinds
{
    /// <summary>Whether a <paramref name="kind"/> machine holds a stack of input it works into results (a stamp mill, a
    /// sawmill, an ore washer, a spring coiler, a cutter; not a bellows): it takes items by hand and by pipe, and has recipes and side roles.</summary>
    public static bool HoldsInput(MachineKind kind) => kind is MachineKind.Crush or MachineKind.Saw or MachineKind.Wash
        or MachineKind.Coil or MachineKind.Cut;

    /// <summary>Whether a <paramref name="kind"/> machine works recipes its player picks with the wrench and has side roles
    /// (the machines that hold a stack, and the assembler, which crafts from the chests against it).</summary>
    public static bool HasRecipes(MachineKind kind) => HoldsInput(kind) || kind == MachineKind.Assemble;

    /// <summary>Whether a <paramref name="kind"/> machine works in strokes on a clock of its own (a bellows, a trip
    /// hammer, an assembler) rather than through the units of a stack it holds.</summary>
    public static bool Strokes(MachineKind kind) => kind is MachineKind.Bellows or MachineKind.Hammer or MachineKind.Assemble;
}
