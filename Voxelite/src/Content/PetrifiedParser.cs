using System;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Entities;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Reads an item's <c>petrified</c> object (<see cref="ItemDefinition.PetrifiedDefinition"/>) into its
/// <see cref="PetrifiedForm"/>.</summary>
internal static class PetrifiedParser
{
    /// <summary>The form of <paramref name="definition"/>, or null for an item without one; <paramref name="resolve"/> turns a
    /// reference such as <c>item/apple</c> into its id.</summary>
    internal static PetrifiedForm? Parse(ItemDefinition.PetrifiedDefinition? definition, Func<string?, ushort> resolve, string path)
    {
        if (definition == null) return null;
        var named = (definition.Item != null ? 1 : 0) + (definition.Entity != null ? 1 : 0) + (definition.Key ? 1 : 0);
        if (named != 1)
            throw new InvalidOperationException(
                $"Item '{path}' has a petrified that names {named} things; expected exactly one of item, entity or key.");
        return new PetrifiedForm(resolve(definition.Item), definition.Entity, definition.Key);
    }

    /// <summary>Checks the form against the finished tables: its entity exists, and it is no petrified thing itself.</summary>
    internal static void Validate(Item item, string path)
    {
        if (item.Petrified is not { } form) return;
        if (form.EntityName != null && EntityRegistry.TryGet(form.EntityName) == null)
            throw new InvalidOperationException(
                $"Item '{path}' is a petrified '{form.EntityName}', which is not under assets/data/entities/.");
        if (ItemRegistry.TryGet(form.ItemId)?.Petrified != null)
            throw new InvalidOperationException($"Item '{path}' turns back into another petrified item.");
    }
}
