using System;
using System.Collections.Generic;

namespace VoxelEngine.Content.Aspects;

/// <summary>
/// Every aspect by name, published once by <see cref="ContentRegistry.Load"/> (through
/// <see cref="AspectLoader"/>) and read-only afterwards, plus which aspects an item carries.
/// </summary>
public static class AspectRegistry
{
    private static readonly IReadOnlyList<Aspect> None = Array.Empty<Aspect>();

    private static IReadOnlyList<Aspect> _all = None;
    private static Dictionary<string, Aspect> _byName = new(StringComparer.Ordinal);
    private static Dictionary<ushort, List<Aspect>> _byItem = new();

    /// <summary>Every aspect, ordered by name.</summary>
    public static IReadOnlyList<Aspect> All => _all;

    /// <summary>The aspect named <paramref name="name"/> (its file name), or null.</summary>
    public static Aspect? TryGet(string name) => _byName.GetValueOrDefault(name);

    /// <summary>The aspects <paramref name="item"/> carries, in name order; empty for most items.</summary>
    public static IReadOnlyList<Aspect> ForItem(ushort item) =>
        _byItem.TryGetValue(item, out var aspects) ? aspects : None;

    internal static void Publish(IReadOnlyList<Aspect> aspects)
    {
        var byName = new Dictionary<string, Aspect>(StringComparer.Ordinal);
        var byItem = new Dictionary<ushort, List<Aspect>>();
        foreach (var aspect in aspects)
        {
            byName[aspect.Name] = aspect;
            foreach (var item in aspect.Items)
            {
                if (!byItem.TryGetValue(item.Id, out var list)) byItem[item.Id] = list = [];
                list.Add(aspect);
            }
        }
        _all = aspects;
        _byName = byName;
        _byItem = byItem;
    }

    internal static void Reset() => Publish(None);
}
