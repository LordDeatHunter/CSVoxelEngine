using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Dungeons;

/// <summary>Every dungeon kind (<see cref="DungeonSpec"/>) in file-name order, published once by
/// <c>ContentRegistry.Load</c> after the structures, then read-only.</summary>
public static class DungeonRegistry
{
    private static DungeonSpec[] _all = [];

    /// <summary>Every dungeon kind, its <see cref="DungeonSpec.Index"/> its place here.</summary>
    public static IReadOnlyList<DungeonSpec> All => _all;

    internal static void Publish(IEnumerable<DungeonSpec> specs) => _all = specs.ToArray();
}
