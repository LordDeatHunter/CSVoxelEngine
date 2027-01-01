using System.Collections.Generic;

namespace VoxelEngine.Electricity.Saves;

/// <summary>
/// The JSON shape of a world's electricity inside <c>stations.json</c> (<see cref="VoxelEngine.Saves.StationSaveData.Electricity"/>):
/// the wires and what the batteries hold. Every field is optional, so a damaged entry is dropped alone
/// (<see cref="ElectricSaves"/>).
/// </summary>
public sealed class ElectricSaveData
{
    public List<WireData>? Wires { get; set; }
    public List<BatteryData>? Batteries { get; set; }

    public sealed class WireData
    {
        public int? Id { get; set; }

        /// <summary>The cell of each connector, <c>[x, y, z]</c>.</summary>
        public int[]? A { get; set; }

        public int[]? B { get; set; }

        /// <summary>The wire item's name.</summary>
        public string? Item { get; set; }

        /// <summary>The point it is tied to at each end, <c>[x, y, z]</c>.</summary>
        public float[]? From { get; set; }

        public float[]? To { get; set; }
    }

    public sealed class BatteryData
    {
        public int[]? Cell { get; set; }

        /// <summary>Kilojoules.</summary>
        public float? Charge { get; set; }
    }
}
