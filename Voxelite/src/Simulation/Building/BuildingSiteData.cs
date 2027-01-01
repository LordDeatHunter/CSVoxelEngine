using System.Collections.Generic;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Building;

/// <summary>One building site in <c>stations.json</c>, keyed by its cell (see <see cref="BuildingSiteManager"/>).</summary>
public sealed class BuildingSiteData
{
    public int[]? Cell { get; set; }

    /// <summary>The content name of the machine it becomes.</summary>
    public string? Builds { get; set; }

    /// <summary>The counted parts in it.</summary>
    public List<PartData>? Parts { get; set; }

    /// <summary>The parts in it that carry something of their own (a battery's charge).</summary>
    public List<PlayerSaveData.ToolData>? Instances { get; set; }

    /// <summary>So many of one part.</summary>
    public sealed class PartData
    {
        public string? Item { get; set; }
        public int Count { get; set; }
    }
}
