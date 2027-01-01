namespace VoxelEngine.Content.Stations;

/// <summary>What an electric block does in its network (docs/agents/electricity.md).</summary>
public enum ElectricKind : byte
{
    /// <summary>Wires hang from it, and it joins the electric block it is mounted on.</summary>
    Connector,

    /// <summary>A source: turned by a shaft network, whose machine it is (<see cref="MachineKind.Dynamo"/>).</summary>
    Dynamo,

    /// <summary>A consumer that turns a shaft network (<see cref="PowerKind.Motor"/>).</summary>
    Motor,

    /// <summary>Stores what is left over and gives it back when the network is short.</summary>
    Battery,

    /// <summary>A kiln whose fire is the network's power (<see cref="KilnProfile.Electric"/>).</summary>
    Furnace,

    /// <summary>A light whose level follows the network's supply; wires hang from it too.</summary>
    Lamp,
}
