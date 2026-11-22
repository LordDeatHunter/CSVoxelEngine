using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Spells;

namespace VoxelEngine.Content.Aspects;

/// <summary>
/// Loads <c>data/aspects/&lt;name&gt;.json</c> into <see cref="AspectRegistry"/>, after the items and the spell
/// parts an aspect names. A missing folder is no aspects; every error names its file.
/// <see cref="ReadAspects"/> and <see cref="Compile"/> touch no static state when given their lookups, so
/// tests call them directly instead of replacing the published registry.
/// </summary>
internal static class AspectLoader
{
    /// <summary>The color of an aspect whose file gives none.</summary>
    private static readonly Vector3 DefaultColor = new(0.8f, 0.7f, 1.0f);

    internal static void LoadAspects(string folder) => AspectRegistry.Publish(ReadAspects(folder));

    /// <summary>
    /// Every aspect under <paramref name="folder"/>, ordered by name; empty when the folder is missing.
    /// <paramref name="itemId"/> resolves an item name (default <see cref="ContentFiles.ResolveStackable"/>)
    /// and <paramref name="part"/> a spell part key (default <see cref="SpellPartRegistry.TryGetByKey"/>).
    /// </summary>
    internal static List<Aspect> ReadAspects(string folder, Func<string, ushort?>? itemId = null,
        Func<string, SpellPart?>? part = null)
    {
        var aspects = new List<Aspect>();
        if (!Directory.Exists(folder)) return aspects;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
            aspects.Add(Compile(name, ContentFiles.ReadJson<AspectDefinition>(path), path, itemId, part));
        aspects.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return aspects;
    }

    /// <summary>
    /// Compiles one aspect, throwing an error that names <paramref name="path"/> on: no items, an item that is
    /// not a known stackable item or listed twice, a count below 1, no stages, a stage whose <c>studies</c> is
    /// below 1, not above the stage before it or above the item count (it could never be reached), a stage
    /// that teaches nothing, an unknown part key or a reagent, or a color that is not three components in 0..1.
    /// </summary>
    internal static Aspect Compile(string name, AspectDefinition definition, string path,
        Func<string, ushort?>? itemId = null, Func<string, SpellPart?>? part = null)
    {
        itemId ??= ContentFiles.ResolveStackable;
        part ??= SpellPartRegistry.TryGetByKey;

        if (definition.Items is not { Count: > 0 } itemList)
            throw new InvalidOperationException($"Aspect '{path}' lists no items; it could never be studied.");
        var items = new List<AspectItem>(itemList.Count);
        var seen = new HashSet<ushort>();
        foreach (var (itemName, count) in itemList)
        {
            if (itemId(itemName) is not { } id)
                throw new InvalidOperationException(
                    $"Aspect '{path}' lists item '{itemName}', which is not a known stackable item or block.");
            if (!seen.Add(id))
                throw new InvalidOperationException($"Aspect '{path}' lists item '{itemName}' twice.");
            if (count < 1)
                throw new InvalidOperationException($"Aspect '{path}' has count {count} for '{itemName}'; expected 1 or more.");
            items.Add(new AspectItem(id, count));
        }

        if (definition.Stages is not { Count: > 0 } stageList)
            throw new InvalidOperationException($"Aspect '{path}' has no stages; studying it would teach nothing.");
        var stages = new List<AspectStage>(stageList.Count);
        var previous = 0;
        foreach (var stage in stageList)
        {
            if (stage?.Studies is not { } studies || studies <= previous || studies > items.Count)
                throw new InvalidOperationException(
                    $"Aspect '{path}' has a stage at {stage?.Studies} studies; expected more than {previous} and at most its {items.Count} items.");
            if (stage.Teaches is not { Length: > 0 } keys)
                throw new InvalidOperationException($"Aspect '{path}' has a stage at {studies} studies that teaches nothing.");
            var parts = new List<SpellPart>(keys.Length);
            foreach (var key in keys)
            {
                if (key == null || part(key) is not { } taught || taught.Kind == SpellPartKind.Reagent)
                    throw new InvalidOperationException(
                        $"Aspect '{path}' teaches '{key}', which is not a spell part key (<kind>/<name>) a player can learn.");
                parts.Add(taught);
            }
            stages.Add(new AspectStage(studies, parts));
            previous = studies;
        }

        return new Aspect(name, definition.Name ?? name, definition.Description ?? "", ColorOf(definition.Color, path),
            items, stages);
    }

    private static Vector3 ColorOf(float[]? color, string path)
    {
        if (color == null) return DefaultColor;
        if (color.Length != 3 || !InUnit(color[0]) || !InUnit(color[1]) || !InUnit(color[2]))
            throw new InvalidOperationException($"Aspect '{path}' has a color that is not three components in 0..1.");
        return new Vector3(color[0], color[1], color[2]);
    }

    private static bool InUnit(float value) => float.IsFinite(value) && value >= 0f && value <= 1f;
}
