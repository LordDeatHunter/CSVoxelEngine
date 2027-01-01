using System.Linq;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Recipes;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// One upgrade a crafting station can carry (a saw lying on a workbench, the King's Jaw clamped to it), compiled from a
/// row of its block's <c>upgrades</c> list (<see cref="BlockType.Upgrades"/>). A right-click with an item it takes sets
/// it on the station, which then works the recipes that name it (<c>"upgrade"</c> in a recipe file). Whether a placed
/// station carries it is one bit of the station's state byte beside the facing (<see cref="StateBit"/>), shared by both
/// halves of a two-cell station, so it is saved and sent with the cell. The tool itself, with the uses it has left, is kept
/// beside the cell (<see cref="Simulation.WorkStations.StationToolManager"/>). A station holds each of its upgrades at most once.
/// </summary>
/// <param name="Name">The name a recipe's <c>upgrade</c> gives it (<c>saw</c>, <c>jaw</c>).</param>
/// <param name="Index">Its row in the station's list, which picks its state bit.</param>
/// <param name="ItemId">The item that sets it (<c>item</c>), and the one a station from before tools were kept gives
/// back.</param>
/// <param name="Tag">A tag whose members set it too (<c>tag</c>: any saw), or null.</param>
/// <param name="Label">How the crafting list names it (<c>label</c>: "a saw", "the King's Jaw").</param>
/// <param name="Model">The look of the station's main half while it carries this (<c>model</c>), facing north, or null
/// when it does not show there.</param>
/// <param name="SideModel">The look of a two-cell station's side half while it carries this (<c>sideModel</c>), or
/// null.</param>
/// <param name="Assembler">Whether an assembler works its recipes with the tool in its chests (<c>assembler</c>).</param>
public sealed record StationUpgrade(string Name, int Index, ushort ItemId, string? Tag, string Label,
    BlockModel? Model, BlockModel? SideModel, bool Assembler)
{
    /// <summary>The state byte's lowest upgrade bit: bits 0-1 are the facing.</summary>
    public const int FirstBit = 2;

    /// <summary>The most upgrades one station lists: the state byte's bits above the facing.</summary>
    public const int MaxPerStation = 8 - FirstBit;

    /// <summary>The state bit that marks a station carrying this upgrade.</summary>
    public byte StateBit => (byte)(1 << (FirstBit + Index));

    /// <summary>Whether <paramref name="id"/> sets this upgrade: its item, or a member of its tag.</summary>
    public bool Accepts(ushort id) =>
        id != 0 && (id == ItemId || (Tag != null && ContentRegistry.Tags.TryGetValue(Tag, out var members)
                                     && members.Contains(id)));

    /// <summary>The tool as an ingredient worn by one use, for the machine that works its recipes from chests
    /// (<see cref="Assembler"/>).</summary>
    public CraftingRecipe.Ingredient WornIngredient => Tag == null
        ? new CraftingRecipe.Ingredient(ItemId, 1, Wear: 1)
        : new CraftingRecipe.Ingredient(0, 1, Tag, [.. ContentRegistry.Tags[Tag].Append(ItemId).Distinct().Order()], 1);

    /// <summary>Whether a station whose state byte is <paramref name="state"/> carries this upgrade.</summary>
    public bool IsSet(byte state) => (state & StateBit) != 0;

    /// <summary>
    /// The key a crafter's near-station set holds for a station carrying upgrade <paramref name="index"/> (or, with -1,
    /// for the plain station, which is its id): one set answers both "is a workbench near" and "is a workbench with a saw
    /// near" (<see cref="UI.InventoryPanel.Inventory.NearStations"/>).
    /// </summary>
    public static int Key(ushort stationId, int index) => stationId | ((index + 1) << 16);
}
