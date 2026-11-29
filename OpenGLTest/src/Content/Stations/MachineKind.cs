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
}
