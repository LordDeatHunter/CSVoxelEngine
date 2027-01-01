using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// The one lookup that answers "what does this thing carry", over the published <see cref="ArcanaSourceTable"/>. Cheap
/// (an array read, no allocation) and safe from any thread once content has loaded.
/// <code>
/// foreach (var a in ArcanaSources.For(blockId)) Draw(a.Aspect.ColorSrgb, a.Amount, a.Tier);
/// var deer = ArcanaSources.ForMob("deer");
/// var aurora = ArcanaSources.ForThing(ArcanaThings.Moment("aurora"));
/// </code>
/// </summary>
public static class ArcanaSources
{
    /// <summary>The published table.</summary>
    public static ArcanaSourceTable Table { get; private set; } = ArcanaSourceTable.Empty;

    /// <inheritdoc cref="ArcanaSourceTable.For"/>
    public static IReadOnlyList<AspectAmount> For(ushort id) => Table.For(HotMetals.ColdOf(id));

    /// <inheritdoc cref="ArcanaSourceTable.ForMob"/>
    public static IReadOnlyList<AspectAmount> ForMob(string entity) => Table.ForMob(entity);

    /// <inheritdoc cref="ArcanaSourceTable.ForThing"/>
    public static IReadOnlyList<AspectAmount> ForThing(string thing) => Table.ForThing(thing);

    internal static void Publish(ArcanaSourceTable table) => Table = table;

    internal static void Reset() => Table = ArcanaSourceTable.Empty;
}
