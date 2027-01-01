using System;
using System.IO;
using VoxelEngine.Content;

namespace VoxelEngine.Railway;

/// <summary>
/// Reads <c>assets/data/railway/track.json</c> into <see cref="TrackLimits.Current"/> at content load; a run without
/// the file keeps <see cref="TrackLimits.Default"/>. Every value must be positive (the bridge and the support depth may
/// be 0), and the file names its fault.
/// </summary>
public static class TrackLimitsLoader
{
    private sealed class Definition
    {
        public float? MaxSpanBlocks { get; set; }
        public float? MinRadiusBlocks { get; set; }
        public float? MaxGrade { get; set; }
        public float? MaxBridgeBlocks { get; set; }
        public int? SupportDepth { get; set; }
        public float? BlocksPerRail { get; set; }
    }

    /// <summary>Loads the limits from <paramref name="path"/>.</summary>
    public static void Load(string path)
    {
        TrackLimits.Current = TrackLimits.Default;
        if (!File.Exists(path)) return;
        var definition = ContentFiles.ReadJson<Definition>(path);
        var defaults = TrackLimits.Default;
        var limits = new TrackLimits(
            Positive(definition.MaxSpanBlocks ?? defaults.MaxSpanBlocks, "maxSpanBlocks", path),
            Positive(definition.MinRadiusBlocks ?? defaults.MinRadiusBlocks, "minRadiusBlocks", path),
            Positive(definition.MaxGrade ?? defaults.MaxGrade, "maxGrade", path),
            NotNegative(definition.MaxBridgeBlocks ?? defaults.MaxBridgeBlocks, "maxBridgeBlocks", path),
            (int)NotNegative(definition.SupportDepth ?? defaults.SupportDepth, "supportDepth", path),
            Positive(definition.BlocksPerRail ?? defaults.BlocksPerRail, "blocksPerRail", path));
        if (limits.MaxSpanBlocks <= limits.MinSpanBlocks)
            throw new InvalidOperationException($"'{path}': maxSpanBlocks {limits.MaxSpanBlocks} leaves no span to lay.");
        TrackLimits.Current = limits;
    }

    private static float Positive(float value, string field, string path) =>
        value > 0f ? value : throw new InvalidOperationException($"'{path}' has {field} {value}; expected above 0.");

    private static float NotNegative(float value, string field, string path) =>
        value >= 0f ? value : throw new InvalidOperationException($"'{path}' has {field} {value}; expected 0 or more.");
}
