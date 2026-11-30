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
}

/// <summary>The rules every machine kind shares.</summary>
public static class MachineKinds
{
    /// <summary>Whether a <paramref name="kind"/> machine holds a stack of input it works into results (a crusher, a
    /// sawmill, an ore washer; not a bellows): it takes items by hand and by pipe, and has recipes and side roles.</summary>
    public static bool HoldsInput(MachineKind kind) => kind is MachineKind.Crush or MachineKind.Saw or MachineKind.Wash;
}
