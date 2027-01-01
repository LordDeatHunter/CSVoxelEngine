using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Entities;

namespace VoxelEngine.Tests.Support;

/// <summary>Reads a list of drops as the items lying there: one <see cref="ItemDrop"/> is a pile of
/// <see cref="ItemDrop.Count"/>, so a test about a yield counts items, never drops.</summary>
internal static class DropListExtensions
{
    /// <summary>How many of <paramref name="id"/> lie in every pile together.</summary>
    internal static int CountOf(this IEnumerable<ItemDrop> drops, ushort id) =>
        drops.Where(d => d.BlockId == id).Sum(d => d.Count);

    /// <summary>The id of every item lying there, a pile's as many times as it holds.</summary>
    internal static IEnumerable<ushort> ItemIds(this IEnumerable<ItemDrop> drops) =>
        drops.SelectMany(d => Enumerable.Repeat(d.BlockId, d.Count));
}
