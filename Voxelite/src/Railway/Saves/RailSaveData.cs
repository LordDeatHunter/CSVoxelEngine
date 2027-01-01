using System.Collections.Generic;
using VoxelEngine.Saves;

namespace VoxelEngine.Railway.Saves;

/// <summary>
/// The JSON shape of a world's railway inside <c>stations.json</c> (<see cref="StationSaveData.Railway"/>): the track's
/// nodes and spans with their ids, each switch's way, the carts with what a chest cart holds, and the chunk columns
/// worldgen's track was laid into. Every field is optional, so a damaged entry is dropped alone (<see cref="RailSaves"/>).
/// </summary>
public sealed class RailSaveData
{
    public List<NodeData>? Nodes { get; set; }
    public List<SpanData>? Spans { get; set; }
    public List<CartData>? Carts { get; set; }

    /// <summary>The chunk columns whose generated track was laid, as <c>[cx, cz]</c>.</summary>
    public List<int[]>? Generated { get; set; }

    public sealed class NodeData
    {
        public int? Id { get; set; }

        /// <summary>The bed point, <c>[x, y, z]</c>.</summary>
        public float[]? At { get; set; }

        public float? Yaw { get; set; }
        public float? Grade { get; set; }

        /// <summary>The span each side's switch is set to (0 for the first).</summary>
        public int? Plus { get; set; }

        public int? Minus { get; set; }
    }

    public sealed class SpanData
    {
        public int? Id { get; set; }
        public int? A { get; set; }
        public int? SignA { get; set; }
        public int? B { get; set; }
        public int? SignB { get; set; }

        /// <summary><c>new</c> or <c>old</c>.</summary>
        public string? Look { get; set; }

        public int? Rails { get; set; }
    }

    public sealed class CartData
    {
        public int? Id { get; set; }

        /// <summary><c>plain</c> or <c>chest</c>.</summary>
        public string? Kind { get; set; }

        public int? Span { get; set; }
        public float? Distance { get; set; }
        public float? Speed { get; set; }

        /// <summary>A chest cart's load (its cell is unused).</summary>
        public StationSaveData.ChestData? Chest { get; set; }
    }
}
