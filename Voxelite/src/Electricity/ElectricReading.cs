namespace VoxelEngine.Electricity;

/// <summary>What the look-at label says of a network: what it could give, what it is asked for, what flows, the share each
/// consumer gets and whether its bare wires shock. The server's in multiplayer.</summary>
public readonly record struct ElectricReading(float Supply, float Demand, float Flowing, float Satisfaction, bool Live)
{
    /// <summary>The reading of <paramref name="network"/> now.</summary>
    public static ElectricReading Of(ElectricNetwork network) =>
        new(network.Supply, network.Demand, network.Flowing, network.Satisfaction, network.Live);

    /// <summary>The label's line.</summary>
    public string Text => Supply <= 0f && Demand <= 0f
        ? "No power"
        : $"Supply {Supply:0.#} kW   Demand {Demand:0.#} kW   Flowing {Flowing:0.#} kW";
}
