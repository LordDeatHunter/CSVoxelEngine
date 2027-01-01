using System;
using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// The published <see cref="ArcanaCatalog"/>, set once by <see cref="ContentRegistry.Load"/> (through
/// <see cref="ArcanaLoader"/>) and read-only afterwards. Every rule in <c>Magic/Arcana</c> reads aspects through it.
/// </summary>
public static class ArcanaRegistry
{
    private static readonly ArcanaCatalog Empty = new([], new Dictionary<string, ArcanaTrait>(),
        new Dictionary<string, ArcanaMoment>());

    /// <summary>The loaded aspects, traits and moments.</summary>
    public static ArcanaCatalog Catalog { get; private set; } = Empty;

    /// <summary>The aspect with that id, base or fused, or null.</summary>
    public static ArcanaAspect? TryGet(string id) => Catalog.TryGet(id);

    /// <summary>The aspect with that id; throws naming it, for code that needs one specific aspect.</summary>
    public static ArcanaAspect Require(string id) =>
        Catalog.TryGet(id) ?? throw new InvalidOperationException($"No arcana aspect named '{id}' is loaded.");

    internal static void Publish(ArcanaCatalog catalog) => Catalog = catalog;

    internal static void Reset() => Catalog = Empty;
}
