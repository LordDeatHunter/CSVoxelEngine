namespace VoxelEngine.Content.Definitions;

/// <summary>
/// The <c>electric</c> object of a block (docs/agents/electricity.md): <c>{"kind": "connector" | "dynamo" | "motor" |
/// "battery" | "furnace" | "lamp", ...}</c>. Power is in kilowatts and a battery's charge in kilojoules. Compiled by
/// <see cref="Stations.ElectricParser"/> into a <see cref="Stations.ElectricProfile"/>.
/// </summary>
public sealed class ElectricDefinition
{
    /// <summary>What the block does in its electric network.</summary>
    public string? Kind { get; set; }

    /// <summary>How many wires hang from it at once; required with <see cref="Attach"/>.</summary>
    public int? Wires { get; set; }

    /// <summary>The points of its model a wire is tied to, [x, y, z] in 0..16 model units, turned with the block.</summary>
    public float[][]? Attach { get; set; }

    /// <summary>What a dynamo gives at speed 1.</summary>
    public float? Supply { get; set; }

    /// <summary>What a motor, a furnace or a lamp takes at full work.</summary>
    public float? Draw { get; set; }

    /// <summary>What a battery holds, in kilojoules.</summary>
    public float? Capacity { get; set; }

    /// <summary>The most a battery takes in or gives out.</summary>
    public float? Rate { get; set; }

    /// <summary>The share of what goes into a battery that comes out again, above 0 and below 1.</summary>
    public float? Keeps { get; set; }

    /// <summary>A lamp's other blocks from dim to bright; the block naming them is the dark one.</summary>
    public string[]? Levels { get; set; }
}
