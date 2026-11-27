namespace VoxelEngine.Interaction;

/// <summary>What a scythe's swing asks for on one update (<see cref="ReapSwing.Update"/>).</summary>
public enum ReapStep
{
    /// <summary>Nothing: no swing, or one in flight between its moments.</summary>
    None,

    /// <summary>A new swing starts now.</summary>
    Start,

    /// <summary>The blade is at its impact: the mobs it reaches are struck.</summary>
    Strike,

    /// <summary>The swing has played out, pull-back and all: its harvest is cut.</summary>
    Harvest,
}
