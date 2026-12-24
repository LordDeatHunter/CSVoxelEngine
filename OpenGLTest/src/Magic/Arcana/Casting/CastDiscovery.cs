using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// Finds the classes that plug into the cast frame: every concrete class of the game assembly that implements
/// <typeparamref name="T"/> and has a parameterless constructor, one instance each. This is what lets a form or a
/// trait be added as one new file, with no list to edit.
/// </summary>
internal static class CastDiscovery<T> where T : class
{
    /// <summary>One instance of every implementation, by type name (a stable order).</summary>
    public static IReadOnlyList<T> Instances { get; } = typeof(T).Assembly.GetTypes()
        .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(T).IsAssignableFrom(type)
                       && type.GetConstructor(Type.EmptyTypes) != null)
        .OrderBy(type => type.FullName, StringComparer.Ordinal)
        .Select(type => (T)Activator.CreateInstance(type)!)
        .ToList();
}
