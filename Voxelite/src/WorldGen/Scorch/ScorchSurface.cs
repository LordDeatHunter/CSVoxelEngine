namespace VoxelEngine.WorldGen.Scorch;

/// <summary>
/// The cover a scorched column wears in place of the province's plain charred stone, ash and cinder
/// (<see cref="ColumnData.Scorch"/>, laid by <c>ColumnCache.GenerateColumn</c>).
/// </summary>
public enum ScorchSurface : byte
{
    /// <summary>The province's own cover.</summary>
    None,

    /// <summary>Ash on top and under it, a dune's (<see cref="ScorchConfig.DuneAshDepth"/> deep).</summary>
    Ash,

    /// <summary>An obsidian top cell: a glass scar or a glassy crater floor.</summary>
    Glass,
}
