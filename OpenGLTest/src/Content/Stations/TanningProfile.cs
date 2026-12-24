using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// How one kind of tanning vat behaves, compiled from its block's <c>tanning</c> object (<see cref="BlockType.Tanning"/>):
/// the baths it tans (its own input first, then any listed under <c>baths</c>), what keeps it working and how much it
/// holds. The rules every vat shares live in <see cref="Simulation.Leatherwork.TanningRules"/>.
/// </summary>
/// <param name="Baths">The kinds of batch it tans, the block's own <c>input</c> first; never empty, no input twice.</param>
/// <param name="TanninId">The item that tans (<c>tannin</c>: bark).</param>
/// <param name="WaterId">The item that fills it (<c>water</c>: a water bucket, which hands back its emptied self).</param>
/// <param name="Capacity">How many inputs one batch holds (<c>capacity</c>).</param>
/// <param name="LiquidY">Height of the liquid's surface in the cell, 0..1 (<c>liquid</c>).</param>
public sealed record TanningProfile(IReadOnlyList<TanningBath> Baths, ushort TanninId, ushort WaterId, int Capacity,
    float LiquidY)
{
    /// <summary>The vat's own bath, which an empty vat names.</summary>
    public TanningBath First => Baths[0];

    /// <summary>Whether <paramref name="itemId"/> fills the vat: its water item, or any other bucket that pours the same
    /// fluid (the wooden one).</summary>
    public bool Fills(ushort itemId) =>
        itemId != 0 && (itemId == WaterId
                        || (ItemRegistry.TryGet(itemId) is { UseAction: ItemUseAction.PlaceFluid } bucket
                            && bucket.UseFluidId == ItemRegistry.TryGet(WaterId)?.UseFluidId));

    /// <summary>The bath that tans <paramref name="inputId"/>, or null when the vat takes no such input.</summary>
    public TanningBath? BathFor(ushort inputId) => Baths.FirstOrDefault(b => b.InputId == inputId);

    /// <summary>The most tannin units the vat holds: enough for a full batch of its thirstiest bath.</summary>
    public int BarkCap => Capacity * Baths.Max(b => b.TanninPerInput);

    /// <summary>The most finished results that can wait in it: a full batch of its most generous bath.</summary>
    public int ResultCap => Capacity * Baths.Max(b => b.ResultPerInput);
}
