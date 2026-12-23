using System;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Content;

/// <summary>Turns an item's <c>throwModel</c> object into a <see cref="ThrowModel"/>, refusing the item (naming its
/// file) when the object contradicts the item's other looks or names a model or a flight that does not load. Called by
/// <see cref="ItemLoader"/>.</summary>
internal static class ThrowModelParser
{
    /// <summary>
    /// The flight model of <paramref name="definition"/>, or null when it names none. It is the item's look in the air
    /// only, so it is refused beside the fields that already give a flying copy another shape (<c>heldModel</c>,
    /// <c>throwBlock</c>) and beside <c>throwSticks</c>, whose stuck copy would turn back into the sprite.
    /// </summary>
    internal static ThrowModel? Parse(ItemDefinition definition, string path)
    {
        if (definition.ThrowModel is not { } thrown) return null;
        if (!string.IsNullOrWhiteSpace(definition.HeldModel))
            throw new InvalidOperationException($"Item '{path}' sets throwModel beside a heldModel, which already flies as its model.");
        if (definition.ThrowBlock != null)
            throw new InvalidOperationException($"Item '{path}' sets throwModel beside throwBlock: a flying copy has one shape.");
        if (definition.ThrowSticks)
            throw new InvalidOperationException($"Item '{path}' sets throwModel beside throwSticks: give it a heldModel, which also stays stuck.");
        if (string.IsNullOrWhiteSpace(thrown.Model))
            throw new InvalidOperationException($"Item '{path}' has a throwModel without a 'model' path.");

        var flight = thrown.Flight switch
        {
            null or "spin" => ThrowFlight.Spin,
            "point" => ThrowFlight.Point,
            "tumble" => ThrowFlight.Tumble,
            _ => throw new InvalidOperationException(
                $"Item '{path}' has throwModel.flight '{thrown.Flight}'; expected spin, point or tumble."),
        };
        try
        {
            return new ThrowModel(HeldModel.Load(thrown.Model), flight);
        }
        catch (Exception e)
        {
            throw new InvalidOperationException($"Item '{path}' throwModel: {e.Message}", e);
        }
    }
}
