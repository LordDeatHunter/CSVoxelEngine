namespace VoxelEngine.Items;

/// <summary>
/// An item that is strung between connectors (its <c>wire</c> object, docs/agents/electricity.md): the most power it
/// carries, whether rubber covers it and the picture its strand wears. A wire of a metal that conducts poorly has none.
/// </summary>
/// <param name="Flow">The most it carries, in kilowatts.</param>
/// <param name="Insulated">Whether it is covered, so it never shocks what comes near it.</param>
/// <param name="Strand">The texture of the strand, a path under the assets folder.</param>
public sealed record WireProfile(float Flow, bool Insulated, string Strand);
