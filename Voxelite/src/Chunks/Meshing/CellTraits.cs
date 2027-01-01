using System;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>What the greedy pass asks of a cell and of the ones around it (<see cref="GreedyCells"/>).</summary>
[Flags]
internal enum CellTraits : byte
{
    /// <summary>Darkens the corners of the faces beside it (<see cref="BlockType.OccludesAO"/>).</summary>
    Ao = 1,

    /// <summary>Holds light of its own (<see cref="BlockType.PassesLightById"/>).</summary>
    PassesLight = 2,

    /// <summary>Hides the faces against it (<see cref="BlockType.Occludes"/>).</summary>
    Occludes = 4,

    /// <summary>Goes through the greedy pass (<see cref="BlockType.IsGreedy"/>).</summary>
    Greedy = 8,
}
