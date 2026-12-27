using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// Which <see cref="StationPort"/>s each station block has, by what its block says it is (plans/TODO.md P-20), GL-free:
/// a kiln its fuel and melt (and its bake chamber and carburizer when its profile has them), a bloomery its ore, fuel and
/// blooms, a coke oven its load, fuel and products, a kiln and a bloomery the metal their fire heats (a kiln that bakes heats it in its bake chamber), a campfire its grill, a quern its crushable, a tanning vat its hides, tannin and leather, a cast mold or basin
/// its cast, a work station its stack (and its second input, when its recipes take one), an alembic (either half) its
/// cauldron, an orb table its empty orbs and its filled ones. A quern, a work station and a stump also have a
/// <see cref="StationPort.Product"/>:
/// what they throw out as they finish goes to the pipes on it first. A multiblock's part has its anchor's ports. Everything
/// else has none. Every station with a port takes an item pipe's arm (<c>PipeShape.IsPort</c>).
/// </summary>
public static class StationPortCatalog
{
    private static readonly StationPort[] None = [];
    private static StationPort[]?[]? _byId;

    /// <summary>The ports of block <paramref name="id"/>, in the order the wrench lists them (empty for no station).</summary>
    public static IReadOnlyList<StationPort> PortsOf(ushort id)
    {
        // Built lazily per id (the mesher's workers read it too: a race only builds the same list twice), and afresh when
        // the content load resized the block table
        var byId = _byId;
        if (byId == null || byId.Length != BlockType.ById.Length)
            _byId = byId = new StationPort[]?[BlockType.ById.Length];
        if (id >= byId.Length) return None;
        return byId[id] ??= Build(id);
    }

    /// <summary>Whether things come out of <paramref name="port"/> (else they go in).</summary>
    public static bool IsOutput(StationPort port) =>
        port is StationPort.Baked or StationPort.Steel or StationPort.Bloom or StationPort.Cooked or StationPort.Tanned
            or StationPort.Cast or StationPort.Product or StationPort.Filled or StationPort.Heated or StationPort.Charred;

    /// <summary>The port's name as the wrench shows it.</summary>
    public static string NameOf(StationPort port) => port switch
    {
        StationPort.Carburize => "Carburizer",
        StationPort.Tanned => "Leather",
        StationPort.Product => "Output",
        StationPort.Heat => "Heat metal",
        StationPort.Heated => "Hot metal",
        StationPort.Char => "Load",
        StationPort.Charred => "Charred",
        _ => port.ToString(),
    };

    private static StationPort[] Build(ushort id)
    {
        if (BlockType.ById[id] is not { } type) return None;
        if (type.MultiblockAnchorId != 0 && BlockType.ById[type.MultiblockAnchorId] is { } anchor) type = anchor;
        if (type.Kiln is { } kiln)
        {
            var ports = new List<StationPort> { StationPort.Fuel, StationPort.Melt };
            if (kiln.BakeCap > 0) ports.AddRange([StationPort.Bake, StationPort.Baked]);
            if (kiln.Carburize != null) ports.AddRange([StationPort.Carburize, StationPort.Steel]);
            // Listed last, so the saved indices of the ports before them keep their meaning
            if (kiln is { BakeCap: 0, ReheatCap: > 0 }) ports.AddRange([StationPort.Heat, StationPort.Heated]);
            return [.. ports];
        }
        if (type.Bloomery is { } bloomery)
            return bloomery.ReheatCap > 0
                ? [StationPort.Ore, StationPort.Fuel, StationPort.Bloom, StationPort.Heat, StationPort.Heated]
                : [StationPort.Ore, StationPort.Fuel, StationPort.Bloom];
        if (type.CokeOven != null) return [StationPort.Char, StationPort.Fuel, StationPort.Charred];
        if (type.Renderer == BlockRenderer.BranchPile) return [StationPort.Food, StationPort.Cooked];
        if (type.HandStation is { } hand)
            return [hand == HandStationKind.Grind ? StationPort.Grind : StationPort.Fiber, StationPort.Product];
        if (type.Tanning != null) return [StationPort.Hides, StationPort.Tannin, StationPort.Tanned];
        // A station whose recipes take a second input has a port for it, listed last so the saved port indices of the
        // other two keep their meaning
        if (type.WorkStation is { } station)
            return ContentRegistry.WorkRecipes.Any(r => r.Station == station.Recipes && r.ExtraId != 0)
                ? [StationPort.Stack, StationPort.Product, StationPort.Extra]
                : [StationPort.Stack, StationPort.Product];
        if (type.IsStump) return [StationPort.Product];
        if (ContentRegistry.IsCastMold(type.Id)) return [StationPort.Cast];
        if (ArcanaWorkProfile.Of(id) is { } work)
            return work.Kind == ArcanaWorkKind.Alembic ? [StationPort.Smelt] : [StationPort.Orbs, StationPort.Filled];
        return None;
    }
}
