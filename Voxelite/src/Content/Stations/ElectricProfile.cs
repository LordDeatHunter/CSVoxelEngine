using System.Numerics;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// A block's <c>electric</c> object compiled (<see cref="BlockType.Electric"/>). Power is in kilowatts, charge in
/// kilojoules.
/// </summary>
/// <param name="Kind">What the block does in its network.</param>
/// <param name="Wires">How many wires hang from it at once; 0 for a block that only joins through a connector on it.</param>
/// <param name="Attach">The cell-local points a wire is tied to, for each of the block's shapes
/// (<see cref="BlockType.ShapeIndex"/>); one entry for a block that does not turn.</param>
/// <param name="Supply">What a dynamo gives at speed 1.</param>
/// <param name="Draw">What a consumer takes at full work.</param>
/// <param name="Capacity">What a battery holds.</param>
/// <param name="Rate">The most a battery takes in or gives out.</param>
/// <param name="Keeps">The share of what goes into a battery that comes out again.</param>
public sealed record ElectricProfile(ElectricKind Kind, int Wires, Vector3[][] Attach, float Supply, float Draw,
    float Capacity, float Rate, float Keeps)
{
    /// <summary>The most wires one block may take.</summary>
    public const int MaxWires = 16;

    /// <summary>The largest power or draw a block may name, in kilowatts.</summary>
    public const float MaxPower = 10000f;

    /// <summary>The largest charge a battery may hold, in kilojoules.</summary>
    public const float MaxCharge = 10_000_000f;

    /// <summary>Whether wires hang from the block.</summary>
    public bool TakesWires => Wires > 0;

    /// <summary>The attach points of the block standing with <paramref name="state"/>.</summary>
    public Vector3[] AttachOf(byte state) => Attach[BlockType.ShapeIndex(state, Attach.Length)];
}
