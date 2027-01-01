using VoxelEngine.Content.Stations;

namespace VoxelEngine.Electricity;

/// <summary>One electric block of a network as the solver sees it: what it could give and what it asks for now, and what
/// became of that (<see cref="ElectricNetwork.Balance"/>). Power in kilowatts, charge in kilojoules.</summary>
public sealed class ElectricNode((int X, int Y, int Z) cell, ushort blockId, byte state, ElectricProfile profile)
{
    public (int X, int Y, int Z) Cell { get; } = cell;
    public ushort BlockId { get; } = blockId;
    public byte State { get; } = state;
    public ElectricProfile Profile { get; } = profile;

    /// <summary>What a dynamo could give now.</summary>
    public float Supply { get; set; }

    /// <summary>What a consumer asks for now.</summary>
    public float Demand { get; set; }

    /// <summary>What a battery holds.</summary>
    public float Charge { get; set; }

    /// <summary>What it puts into the network (above 0) or takes out of it (below 0) after the last balance.</summary>
    public float Flow { get; set; }
}
