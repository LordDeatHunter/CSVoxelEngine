namespace VoxelEngine.Config;

/// <summary>Tuning of the electric networks (<c>src/Electricity/</c>, docs/agents/electricity.md). Power is in kilowatts,
/// charge in kilojoules, lengths in blocks.</summary>
public static class ElectricConfig
{
    /// <summary>The longest wire, from where it is tied to where it ends, whatever its metal.</summary>
    public const float MaxWireBlocks = 10f;

    /// <summary>How much wire one item is.</summary>
    public const float BlocksPerWire = 2f;

    /// <summary>How deep a wire hangs at its middle, as a share of how far its ends stand apart on the level.</summary>
    public const float SagShare = 0.075f;

    /// <summary>How far off a face the preview of a wire ends that has no second connector yet: where one standing there would
    /// hold it.</summary>
    public const float PreviewLift = 7f / 16f;

    /// <summary>How thick a bare wire is drawn, and one in its rubber.</summary>
    public const float WireThickness = 0.045f;

    /// <inheritdoc cref="WireThickness"/>
    public const float InsulatedThickness = 0.07f;

    /// <summary>How close the aim passes to a wire for a wirecutter to take it.</summary>
    public const float CutRadius = 0.3f;

    /// <summary>Seconds between two rescans of the loaded chunks for electric blocks.</summary>
    public const float SweepSeconds = 0.5f;

    /// <summary>Seconds between two balances of supply and demand.</summary>
    public const float SolveSeconds = 0.1f;

    /// <summary>The share of its draw a motor takes while its shafts carry no load.</summary>
    public const float MotorIdleShare = 0.1f;

    /// <summary>How close a body comes to a live bare wire before it is shocked.</summary>
    public const float ShockBlocks = 0.75f;

    /// <summary>Seconds between two looks for bodies near live wires, and so between two buzzes of one that stays.</summary>
    public const float ShockSeconds = 0.5f;

    /// <summary>The supply share a lamp needs for its dim, half and bright level.</summary>
    public static readonly float[] LampShares = [0.05f, 0.4f, 0.8f];

    /// <summary>How far past a level's edge the share goes before a lamp or a battery's gauge changes back, so a supply
    /// near the edge never makes it flicker.</summary>
    public const float LevelSlack = 0.06f;
}
