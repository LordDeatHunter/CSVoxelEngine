using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Items;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// Resolves the cross-block references of <c>data/blocks</c> once every file is loaded: files load
/// alphabetically, so a block's hardening targets, freeze and melt targets, multiblock part and source, wall block, lit
/// block, upper half and <c>pickAs</c> target may not exist yet while its own file is read. <see cref="BlockLoader"/>
/// queues each block's references here as it parses it, then <see cref="Resolve"/> runs the lot.
/// </summary>
internal sealed class BlockLinkResolver
{
    private readonly List<(ushort Id, string? To, string? Touching, string Path)> _harden = [];
    private readonly List<(ushort Id, string? FreezesTo, string? MeltsTo, string Path)> _status = [];
    private readonly List<(ushort Id, string Fluid, string Path)> _submerged = [];
    private readonly List<(ushort Id, string? Target, string? Becomes, string Path)> _randomTick = [];
    private readonly List<(ushort Id, BlockDefinition.MultiblockDefinition Definition, string Path)> _multiblock = [];
    private readonly List<(ushort Id, string Wall, string Path)> _wall = [];
    private readonly List<(ushort Id, string? Lit, string Path)> _lantern = [];
    private readonly List<(ushort Id, BlockDefinition.FloodsDefinition Floods, string DryName, string Path)> _floods = [];
    private readonly List<(ushort Id, string Rim, string Path)> _wheel = [];
    private readonly List<(ushort Id, string Upper, string Path)> _upper = [];
    private readonly List<(ushort Id, string Side, bool Behind, string Path)> _side = [];
    private readonly List<(ushort Id, string Target, string Path)> _pick = [];
    private readonly List<(ushort Id, string Stump, string Path)> _stump = [];
    private readonly List<(ushort Id, string Holder, string Path)> _support = [];
    private readonly List<(ushort Id, string[] Parts, string Path)> _raises = [];
    private readonly List<(ushort Id, string[] Levels, string Path)> _lamps = [];
    private readonly List<(ushort Id, string Target, string Path)> _till = [];
    private readonly List<(ushort Id, string? Pile, float? Weight, string Path)> _pebbles = [];
    private readonly List<(ushort Id, string? Item, string? Tile, string Path)> _pileSecondary = [];
    private readonly List<(ushort Id, string? Space, string Path)> _pedestal = [];

    /// <summary>Queues the references one block's definition declares (contact hardening, freezesTo / meltsTo, multiblock, wall block, upper half, pickAs).</summary>
    internal void Queue(ushort id, BlockDefinition definition, string path)
    {
        var flow = definition.Flow;
        if ((flow?.HardensTo == null) != (flow?.HardensTouching == null))
            throw new InvalidOperationException(
                $"Block '{path}' sets only one of flow.hardensTo / flow.hardensTouching; hardening needs both.");
        _harden.Add((id, flow?.HardensTo, flow?.HardensTouching, path));
        if (definition.FreezesTo != null || definition.MeltsTo != null)
            _status.Add((id, definition.FreezesTo, definition.MeltsTo, path));
        if (definition.SubmergedIn != null)
            _submerged.Add((id, definition.SubmergedIn, path));
        if (definition.RandomTick is { } tick)
            _randomTick.Add((id, tick.Target, tick.Becomes, path));
        if (definition.Multiblock != null)
            _multiblock.Add((id, definition.Multiblock, path));
        if (definition.Pedestal != null)
            _pedestal.Add((id, definition.Pedestal.Space, path));
        if (definition is { Floods: { } floods, FloodedTwinOf: { } dryName })
            _floods.Add((id, floods, dryName, path));
        if (definition.WheelRim != null)
            _wheel.Add((id, definition.WheelRim, path));
        if (definition.WallBlock != null)
            _wall.Add((id, definition.WallBlock, path));
        if (definition.LitBlock != null && !definition.Lantern)
            throw new InvalidOperationException($"Block '{path}' sets litBlock without lantern: true; only a lantern has a lit block.");
        if (definition.Lantern)
            _lantern.Add((id, definition.LitBlock, path));
        if (definition.UpperHalf != null)
            _upper.Add((id, definition.UpperHalf, path));
        if (definition.SideHalfBehind != null && definition.SideHalf == null)
            throw new InvalidOperationException(
                $"Block '{path}' sets sideHalfBehind without a sideHalf; it says where that half goes.");
        if (definition.SideHalf != null)
            _side.Add((id, definition.SideHalf, definition.SideHalfBehind ?? false, path));
        if (definition.Wood?.Stump != null)
            _stump.Add((id, definition.Wood.Stump, path));
        if (definition.PickAs != null)
            _pick.Add((id, definition.PickAs, path));
        if (definition.Raises != null)
            _raises.Add((id, definition.Raises, path));
        if (definition.Electric?.Levels is { } levels)
            _lamps.Add((id, levels, path));
        if (definition.TillsTo != null)
            _till.Add((id, definition.TillsTo, path));
        if (definition.Pebbles != null)
            _pebbles.Add((id, definition.Pebbles.Pile, definition.Pebbles.Weight, path));
        if (definition.PileSecondary != null)
            _pileSecondary.Add((id, definition.PileSecondary.Item, definition.PileSecondary.Tile, path));
        if ((definition.BreaksHolder ?? false) && definition.SupportBlock == null)
            throw new InvalidOperationException(
                $"Block '{path}' sets breaksHolder without a supportBlock; only a named holder is broken with its dependent.");
        if (definition.SupportBlock != null)
        {
            if (definition.WallBlock != null || definition.UpperHalf != null)
                throw new InvalidOperationException(
                    $"Block '{path}' sets supportBlock with a wallBlock or upperHalf link; the named holder is only for a single floor block.");
            _support.Add((id, definition.SupportBlock, path));
        }
    }

    /// <summary>Resolves every queued reference against the loaded <paramref name="types"/>, writing the target ids onto them and the per-id tables.</summary>
    internal void Resolve(Dictionary<ushort, BlockType> types)
    {
        // Contact targets resolve here, not inline: lava's flow.hardensTouching (water) may not
        // have its fluid flag yet when lava is read.
        foreach (var (pendingId, to, touching, pendingPath) in _harden)
        {
            if (to == null) continue;
            var type = types[pendingId];
            type.HardensToId = ResolveFluidLink(to, "flow.hardensTo", pendingPath, requireFluid: false, ownerId: pendingId);
            type.HardensTouchingId = ResolveFluidLink(touching, "flow.hardensTouching", pendingPath, requireFluid: true, ownerId: pendingId);
            BlockType.HardensToById[pendingId] = type.HardensToId;
            BlockType.HardensTouchingById[pendingId] = type.HardensTouchingId;
        }

        // Water freezes to ice and ice melts to water: each names a block that loads on the other side of it.
        foreach (var (pendingId, freezesTo, meltsTo, pendingPath) in _status)
        {
            var type = types[pendingId];
            type.FreezesToId = ResolveFluidLink(freezesTo, "freezesTo", pendingPath, requireFluid: false, ownerId: pendingId);
            type.MeltsToId = ResolveFluidLink(meltsTo, "meltsTo", pendingPath, requireFluid: true, ownerId: pendingId);
            BlockType.FreezesToById[pendingId] = type.FreezesToId;
            BlockType.MeltsToById[pendingId] = type.MeltsToId;
        }

        // A submerged plant names the fluid it stands in, which may load after it.
        foreach (var (pendingId, fluid, pendingPath) in _submerged)
        {
            var type = types[pendingId];
            if (type.Fluid || type.Solid)
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' sets submergedIn but is a fluid or solid; only a non-solid plant stands inside a fluid.");
            type.SubmergedInId = ResolveFluidLink(fluid, "submergedIn", pendingPath, requireFluid: true, ownerId: pendingId);
            BlockType.SubmergedInById[pendingId] = type.SubmergedInId;
        }

        foreach (var (floodedId, floods, dryName, pendingPath) in _floods)
            ResolveFloods(types, floodedId, floods, dryName, pendingPath);

        // A wheel's hub names its rim; both blocks' flooded twins belong to the same wheel
        foreach (var (pendingId, rim, pendingPath) in _wheel)
        {
            var rimId = ResolveWheelRim(rim, pendingPath, types[pendingId]);
            types[pendingId].WheelRimId = rimId;
            if (FloodedBlocks.IsFlooded(pendingId)) continue;
            types[rimId].WheelHubId = pendingId;
            types[BlockType.FloodedIdById[rimId]].WheelHubId = pendingId;
        }

        // A random tick's target and result may load after the block: grass loads after dirt, dirt
        // before mud and water. Soaking reacts to a fluid; everything else acts on and becomes a
        // non-fluid block (ParseRandomTick already checked which behaviors name both).
        foreach (var (pendingId, target, becomes, pendingPath) in _randomTick)
        {
            var type = types[pendingId];
            type.RandomTickTargetId = ResolveFluidLink(target, "randomTick.target", pendingPath,
                requireFluid: type.RandomTick is RandomTickKind.Soak or RandomTickKind.Farmland, ownerId: pendingId);
            type.RandomTickBecomesId = ResolveFluidLink(becomes, "randomTick.becomes", pendingPath, requireFluid: false, ownerId: pendingId);
            if (type.RandomTickBecomesId == pendingId)
                throw new InvalidOperationException($"Block '{pendingPath}' names itself in randomTick.becomes.");
        }

        // An anchor's part and the blocks it is built of may not exist yet while the anchor's own file is read.
        foreach (var (pendingId, multiblock, pendingPath) in _multiblock)
        {
            var type = types[pendingId];
            var part = multiblock.Part;
            type.MultiblockPartId = ResolveMultiblockPart(part, pendingPath);
            type.Multiblock = new MultiblockPattern(type, BlockSchemaParser.ParseMultiblockPlan(multiblock, pendingPath)!,
                name => ResolveMultiblockSource(name, pendingPath, pendingId));

            var partType = types[type.MultiblockPartId];
            if (partType.MultiblockAnchorId != 0)
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' names '{part}' in multiblock.part, which already fills another structure; a part belongs to one anchor.");
            partType.MultiblockAnchorId = pendingId;

            // A shaped structure collides by its boxes in every cell (BlockShape.BoxesAt)
            if (type.MultiblockCellBoxes == null) continue;
            foreach (var cell in new[] { type, partType })
            {
                cell.CollidesByHitbox = cell.Solid;
                BlockType.CollidesByHitboxById[cell.Id] = cell.Solid;
            }
        }

        RefuseNestedMultiblocks(types);

        foreach (var (pendingId, space, pendingPath) in _pedestal)
        {
            if (!ContentRegistry.BlockIds.TryGetValue(space?.Replace("block/", "") ?? "", out var spaceId)
                || types[spaceId] is not { Unbreakable: true, Solid: false })
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' has pedestal.space '{space}', which is not an unbreakable block that is not solid.");
            types[pendingId].Pedestal!.SpaceId = spaceId;
        }

        // A torch's wall block (wall_torch) loads after the torch itself.
        foreach (var (pendingId, wall, pendingPath) in _wall)
        {
            var wallId = ResolveWallBlock(wall, pendingPath, pendingId);
            types[pendingId].WallBlockId = wallId;
            types[wallId].ItemBlockId = pendingId;
        }

        // A lantern and the block it is while it has fuel
        foreach (var (pendingId, lit, pendingPath) in _lantern)
        {
            if (lit == null) continue;
            var litId = ResolveLitBlock(lit, pendingPath, pendingId);
            types[pendingId].LitBlockId = litId;
            types[litId].ItemBlockId = pendingId;
        }
        foreach (var (pendingId, _, pendingPath) in _lantern)
            if (types[pendingId].HasItem != (types[pendingId].LitBlockId != 0) || types[pendingId].HasItem == (types[pendingId].ItemBlockId != 0))
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' is a lantern outside a pair: one with an item names its litBlock, and one without is another's litBlock.");

        // And a door's upper half may load before or after its lower half
        foreach (var (pendingId, upper, pendingPath) in _upper)
        {
            var upperId = ResolveUpperHalf(upper, pendingPath, pendingId);
            types[pendingId].UpperHalfId = upperId;
            types[upperId].LowerHalfId = pendingId;
            types[upperId].ItemBlockId = pendingId;
        }

        // And a wide block's side half the same way
        foreach (var (pendingId, side, behind, pendingPath) in _side)
        {
            var sideId = ResolveSideHalf(side, pendingPath, pendingId);
            types[pendingId].SideHalfId = sideId;
            types[sideId].SideMainId = pendingId;
            types[sideId].ItemBlockId = pendingId;
            types[pendingId].SideHalfBehind = behind;
            types[sideId].SideHalfBehind = behind;
        }

        // A log names the stump its trunk leaves; the stump files load after (or before) it
        foreach (var (pendingId, stump, pendingPath) in _stump)
            types[pendingId].StumpId = ResolveStump(stump, pendingPath);

        // A pickAs target may load after its owner too; run last, so an owner the loops above
        // already made a wall block or an upper half is refused.
        foreach (var (pendingId, target, pendingPath) in _pick)
            types[pendingId].ItemBlockId = ResolvePickAs(target, pendingPath, pendingId);

        foreach (var (pendingId, holder, pendingPath) in _support)
        {
            var owner = types[pendingId];
            if (!owner.NeedsSupport || owner.SupportAttached || owner.SupportAbove || owner.SupportFullFace
                || owner.Lantern || owner.Fluid || owner.StackMax != 0)
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' sets supportBlock but is not a plain floor-supported fragile block.");
            if (!ContentFiles.TryResolve(holder, out var holderId) || holderId == BlockType.Air
                || ItemRegistry.IsItem(holderId) || !types.ContainsKey(holderId))
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' names '{holder}' in supportBlock, which is not a registered block.");
            if (holderId == pendingId)
                throw new InvalidOperationException($"Block '{pendingPath}' names itself in supportBlock.");
            owner.SupportBlockId = holderId;
        }

        // Each part a block raises stands on the one below it, so the pile comes down whole from any cell
        foreach (var (pendingId, parts, pendingPath) in _raises)
        {
            var ids = Array.ConvertAll(parts, part => RequireBlock(part, "raises", pendingPath));
            var below = pendingId;
            foreach (var part in ids)
            {
                if (types[part].SupportBlockId != below || !types[part].BreaksHolder)
                    throw new InvalidOperationException(
                        $"Block '{pendingPath}' raises '{types[part].Name}', which does not name the part below it in supportBlock with breaksHolder.");
                below = part;
            }
            types[pendingId].RaisesIds = ids;
        }

        // A lamp's levels all know each other, so a lit one finds the way back to the dark one
        foreach (var (pendingId, names, pendingPath) in _lamps)
        {
            ushort[] levels = [pendingId, .. names.Select(name => RequireBlock(name, "electric.levels", pendingPath))];
            foreach (var level in levels)
            {
                if (types[level].Electric is not { Kind: Stations.ElectricKind.Lamp } || types[level].LampLevels.Length > 0)
                    throw new InvalidOperationException(
                        $"Block '{pendingPath}' names '{types[level].Name}' in electric.levels, which is no lamp or a level of another one.");
                types[level].LampLevels = levels;
            }
        }

        // A hoe's result may load before or after the block it tills (dirt before farmland, grass after)
        foreach (var (pendingId, target, pendingPath) in _till)
        {
            var tilled = ResolveFluidLink(target, "tillsTo", pendingPath, requireFluid: false, ownerId: pendingId);
            if (tilled == pendingId)
                throw new InvalidOperationException($"Block '{pendingPath}' names itself in tillsTo.");
            types[pendingId].TillsToId = tilled;
        }

        // A pile's second rock: the item is resolved by name alone (items load after blocks), the tile must be a block
        foreach (var (pendingId, item, tile, pendingPath) in _pileSecondary)
        {
            var owner = types[pendingId];
            if (owner.Renderer != BlockRenderer.Pebbles)
                throw new InvalidOperationException($"Block '{pendingPath}' sets pileSecondary but is not a \"pebbles\" pile.");
            // A pile bigger than the packed state's three stones spends its whole state byte on its count
            if (owner.StackMax > WorldGen.Features.PebbleGenerator.PackedMax)
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' sets pileSecondary with a stackMax over {WorldGen.Features.PebbleGenerator.PackedMax}: a pile that big packs no second rock.");
            if (!ContentFiles.TryResolve(item ?? "", out var itemId) || itemId == BlockType.Air || types.ContainsKey(itemId))
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' names '{item}' in pileSecondary.item, which is not an item.");
            if (!ContentFiles.TryResolve(tile ?? "", out var tileId) || !types.ContainsKey(tileId))
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' names '{tile}' in pileSecondary.tile, which is not a registered block.");
            owner.PileSecondaryItemId = itemId;
            owner.PileSecondaryTileId = tileId;
        }

        // A surface names the stone pebble pile that scatters over it, which may load after it
        foreach (var (pendingId, pile, weight, pendingPath) in _pebbles)
        {
            if (!ContentFiles.TryResolve(pile ?? "", out var pileId) || !types.TryGetValue(pileId, out var pileType)
                || pileType.Renderer != BlockRenderer.Pebbles)
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' names '{pile}' in pebbles.pile, which is not a block with renderer \"pebbles\".");
            if (pileType.HasPileSecondary)
                throw new InvalidOperationException(
                    $"Block '{pendingPath}' names '{pile}' in pebbles.pile, which mixes in a second rock; the stone scatter lays a pile of one rock.");
            var share = weight ?? 1f;
            if (!float.IsFinite(share) || share <= 0f || share > 1f)
                throw new InvalidOperationException($"Block '{pendingPath}' has pebbles.weight {weight}; expected above 0, up to 1.");
            types[pendingId].SurfacePebblePileId = pileId;
            types[pendingId].SurfacePebbleWeight = share;
            BlockType.SurfacePebblePileById[pendingId] = pileId;
            BlockType.SurfacePebbleWeightById[pendingId] = share;
        }
    }

    /// <summary>
    /// Resolves a block-to-block link of a fluid transformation: with <paramref name="requireFluid"/>
    /// it must name a fluid other than its owner (<c>flow.hardensTouching</c>, <c>meltsTo</c>),
    /// otherwise a solid block (<c>flow.hardensTo</c>, <c>freezesTo</c>). Null names no link (0).
    /// </summary>
    private static ushort ResolveFluidLink(string? name, string field, string path, bool requireFluid, ushort ownerId)
    {
        if (name == null) return 0;

        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id))
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in {field}, which is not a registered block.");
        return requireFluid switch
        {
            true when !BlockType.FluidById[id] || id == ownerId => throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in {field}, which is not a different fluid block."),
            false when BlockType.FluidById[id] => throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in {field}, which is a fluid; {field} must produce a solid block."),
            _ => id
        };
    }

    /// <summary>
    /// Refuses two structures one of which is built whole inside the other
    /// (<see cref="MultiblockPattern.FitsInside"/>): a click on the bigger one's blocks could form the smaller. They may
    /// share blocks otherwise, so a structure can be made of ordinary building blocks.
    /// </summary>
    private static void RefuseNestedMultiblocks(Dictionary<ushort, BlockType> types)
    {
        var patterns = types.Values.Select(t => t.Multiblock).OfType<MultiblockPattern>().ToList();
        foreach (var small in patterns)
        foreach (var big in patterns)
            if (small != big && small.FitsInside(big))
                throw new InvalidOperationException(
                    $"The multiblock '{small.Anchor.Name}' fits whole inside '{big.Anchor.Name}'; a click on the finished blocks could mean either.");
    }

    /// <summary>
    /// Resolves a multiblock anchor's <c>multiblock.part</c>: the block that fills the
    /// non-anchor cells, which must itself use the part renderer (nothing else draws nothing).
    /// </summary>
    private static ushort ResolveMultiblockPart(string? name, string path)
    {
        if (name == null)
            throw new InvalidOperationException($"Block '{path}' names no multiblock.part.");
        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id))
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in multiblock.part, which is not a registered block.");
        if (BlockType.ById[id]!.Renderer != BlockRenderer.MultiblockPart)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in multiblock.part, which does not use renderer \"multiblock_part\".");
        return id;
    }

    /// <summary>
    /// Resolves a block a multiblock is built of (<c>multiblock.source</c> or one of <c>multiblock.key</c>): the plain block
    /// its cell reverts to, which must not itself be part of a multiblock nor unbreakable.
    /// </summary>
    private static ushort ResolveMultiblockSource(string? name, string path, ushort ownerId)
    {
        if (name == null)
            throw new InvalidOperationException($"Block '{path}' names no block to build its multiblock of (multiblock.source, or one of multiblock.key).");
        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id))
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' as a block of its multiblock, which is not a registered block.");
        if (id == ownerId || BlockType.ById[id]!.Renderer is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' as a block of its multiblock, which is itself a multiblock cell; a structure is built from a plain block.");
        if (BlockType.ById[id]!.Unbreakable)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' as a block of its multiblock, which is unbreakable; converting would overwrite it.");
        return id;
    }

    /// <summary>
    /// Resolves a block's <c>wallBlock</c>: the variant a placement against a block's side becomes.
    /// It must be another block that faces horizontally and hangs off the wall behind it, and the
    /// owner itself must stand on the floor (support below, and no facing but one its placer's look gives it), since a
    /// placement on top keeps it. A wall block belongs to one owner, which is what it is picked and named as.
    /// </summary>
    private static ushort ResolveWallBlock(string name, string path, ushort ownerId)
    {
        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id))
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in wallBlock, which is not a registered block.");
        var owner = BlockType.ById[ownerId]!;
        var wall = BlockType.ById[id]!;
        if (id == ownerId)
            throw new InvalidOperationException($"Block '{path}' names itself in wallBlock.");
        if (!owner.NeedsSupport || owner.SupportAttached || owner.SupportAbove
            || (owner.HasHorizontalFacing && !owner.FacingFromLook))
            throw new InvalidOperationException(
                $"Block '{path}' sets wallBlock but is not a floor block (needsSupport, support below, no facing but facingFromLook); a placement on top keeps it.");
        if (!wall.HasHorizontalFacing || !wall.SupportAttached)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in wallBlock, which needs facing: \"horizontal\" and support: \"attached\".");
        if (wall.ItemBlockId != 0)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in wallBlock, which another block already names; a wall block belongs to one floor block.");
        return id;
    }

    /// <summary>
    /// Resolves a lantern's <c>litBlock</c>: another lantern, without an item, that emits light and belongs to no other
    /// lantern yet.
    /// </summary>
    private static ushort ResolveLitBlock(string name, string path, ushort ownerId)
    {
        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id))
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in litBlock, which is not a registered block.");
        var lit = BlockType.ById[id]!;
        if (id == ownerId || !lit.Lantern || lit.HasItem || lit.LightEmission == 0)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in litBlock, which must be another lantern that emits light and has hasItem: false.");
        if (lit.ItemBlockId != 0)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in litBlock, which another lantern already names.");
        return id;
    }

    /// <summary>
    /// Resolves a block's <c>pickAs</c>: the block a middle-click picks instead of it. It must be
    /// another block that has an item, while the owner itself has none (a worldgen-only block picked
    /// as its plain counterpart) and is not already picked as another block through a
    /// <c>wallBlock</c> or <c>upperHalf</c>.
    /// </summary>
    private static ushort ResolvePickAs(string name, string path, ushort ownerId)
    {
        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id))
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in pickAs, which is not a registered block.");
        if (id == ownerId)
            throw new InvalidOperationException($"Block '{path}' names itself in pickAs.");
        var owner = BlockType.ById[ownerId]!;
        var target = BlockType.ById[id]!;
        if (!target.HasItem)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in pickAs, which has no item to pick.");
        if (owner.HasItem)
            throw new InvalidOperationException(
                $"Block '{path}' sets pickAs but has an item of its own; only a block with hasItem: false is picked as another.");
        if (owner.ItemBlockId != 0)
            throw new InvalidOperationException(
                $"Block '{path}' sets pickAs but is already picked as another block through a wallBlock or upperHalf.");
        return id;
    }

    // The block a field names
    private static ushort RequireBlock(string name, string field, string path) =>
        ContentFiles.TryResolve(name, out var id) && id != BlockType.Air && !ItemRegistry.IsItem(id)
            ? id
            : throw new InvalidOperationException($"Block '{path}' names '{name}' in {field}, which is not a registered block.");

    // Ties a block and its flooded twin together (FloodedBlocks): the fluid both take, whose level shares the twin's
    // state byte with the block's own state
    private static void ResolveFloods(Dictionary<ushort, BlockType> types, ushort floodedId,
        BlockDefinition.FloodsDefinition floods, string dryName, string path)
    {
        var dryId = ContentRegistry.BlockIds[dryName];
        var states = floods.States ?? 1;
        if (states < 1 || states * FloodedBlocks.FluidLevels > byte.MaxValue + 1)
            throw new InvalidOperationException(
                $"Block '{path}' has floods.states {states}; expected 1..{(byte.MaxValue + 1) / FloodedBlocks.FluidLevels}, since the state byte holds the fluid's level too.");
        var flooded = types[floodedId];
        if (flooded.Fluid || !flooded.Solid || flooded.Falls || flooded.NeedsSupport)
            throw new InvalidOperationException(
                $"Block '{path}' sets floods but is a fluid, falls, needs support or is not solid; a plant that stands in a fluid sets submergedIn.");
        var fluid = ResolveFluidLink(floods.Fluid, "floods.fluid", path, requireFluid: true, ownerId: floodedId);
        flooded.SubmergedInId = fluid;
        BlockType.SubmergedInById[floodedId] = fluid;
        BlockType.FloodedIdById[dryId] = floodedId;
        BlockType.DryIdById[floodedId] = dryId;
        foreach (var id in new[] { dryId, floodedId })
        {
            BlockType.FloodFluidById[id] = fluid;
            BlockType.FloodStatesById[id] = (byte)states;
        }
    }

    /// <summary>Resolves a hub's <c>wheelRim</c>: a registered <c>"wheel_rim"</c> block that takes the same fluid as the hub
    /// and has a state for every one of its cells (<see cref="WheelShape.RimStates"/>).</summary>
    private static ushort ResolveWheelRim(string name, string path, BlockType hub)
    {
        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id)
            || BlockType.ById[id]!.Renderer != BlockRenderer.WheelRim)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in wheelRim, which is not a block with renderer \"wheel_rim\".");
        if (BlockType.ById[id]!.HasItem)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in wheelRim, which has an item; only the hub may be held.");
        if (hub.Power == null || BlockType.FloodFluidById[hub.Id] == 0
            || BlockType.FloodFluidById[id] != BlockType.FloodFluidById[hub.Id]
            || BlockType.FloodStatesById[id] != WheelShape.RimStates)
            throw new InvalidOperationException(
                $"Block '{path}' has a wheelRim, so it needs power and floods, and its rim '{name}' the same floods.fluid with {WheelShape.RimStates} states.");
        return id;
    }

    /// <summary>Resolves a log's <c>wood.stump</c>: it must name a registered block that sets <c>stump: true</c>.</summary>
    private static ushort ResolveStump(string name, string path)
    {
        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id))
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in wood.stump, which is not a registered block.");
        if (!BlockType.ById[id]!.IsStump)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in wood.stump, which does not set stump: true.");
        return id;
    }

    /// <summary>
    /// Resolves a block's <c>upperHalf</c>: the block filling the cell above it (a door's top). The
    /// two halves share one state byte, so they must agree on <c>facing</c> and <c>open</c>; the
    /// lower half is the item (when the pair has one, a door; a waystone has none) and the drop, so
    /// the upper half may never be held; each half belongs to one pair; and neither may topple, pop
    /// or flow away from the other.
    /// </summary>
    private static ushort ResolveSideHalf(string name, string path, ushort ownerId)
    {
        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id))
            throw new InvalidOperationException($"Block '{path}' names '{name}' in sideHalf, which is not a registered block.");
        if (id == ownerId)
            throw new InvalidOperationException($"Block '{path}' names itself in sideHalf.");
        var main = BlockType.ById[ownerId]!;
        var side = BlockType.ById[id]!;
        if (side.HasItem)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in sideHalf; the side half must set hasItem: false (only the main half may be held).");
        if (side.SideHalfId != 0 || side.SideMainId != 0 || side.ItemBlockId != 0 || main.SideMainId != 0
            || main.UpperHalfId != 0 || side.UpperHalfId != 0)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in sideHalf, but one of the two already belongs to another pair; a half belongs to one pair.");
        if (!main.HasHorizontalFacing || !side.HasHorizontalFacing || main.Openable || side.Openable)
            throw new InvalidOperationException(
                $"Block '{path}' and its sideHalf '{name}' must both face horizontally and never open; the halves share one facing.");
        RequireSharedLock(main, side, "sideHalf", path);
        foreach (var half in new[] { main, side })
            if (half.Fluid || half.Falls || half.NeedsSupport || half.StackMax >= 2)
                throw new InvalidOperationException(
                    $"Block '{path}' pairs with sideHalf '{name}', but '{half.Name}' is a fluid, falls, needs support or stacks; a half must stand with its partner.");
        return id;
    }

    // A two-cell block is locked as one (ChunkManager.IsUnbreakableAt asks both cells), so its halves agree on siteLocked
    private static void RequireSharedLock(BlockType main, BlockType other, string field, string path)
    {
        if (main.SiteLocked != other.SiteLocked)
            throw new InvalidOperationException(
                $"Block '{path}' and its {field} '{other.Name}' disagree on siteLocked; a two-cell block is locked as one.");
    }

    private static ushort ResolveUpperHalf(string name, string path, ushort ownerId)
    {
        if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air || ItemRegistry.IsItem(id))
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in upperHalf, which is not a registered block.");
        if (id == ownerId)
            throw new InvalidOperationException($"Block '{path}' names itself in upperHalf.");
        var lower = BlockType.ById[ownerId]!;
        var upper = BlockType.ById[id]!;
        if (upper.HasItem)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in upperHalf; the upper half must set hasItem: false (only the lower half may be held).");
        if (upper.UpperHalfId != 0 || upper.LowerHalfId != 0 || upper.ItemBlockId != 0 || lower.LowerHalfId != 0)
            throw new InvalidOperationException(
                $"Block '{path}' names '{name}' in upperHalf, but one of the two already belongs to another block; a half belongs to one pair.");
        if (lower.HasHorizontalFacing != upper.HasHorizontalFacing || lower.Openable != upper.Openable
            || lower.SideHinged != upper.SideHinged)
            throw new InvalidOperationException(
                $"Block '{path}' and its upperHalf '{name}' disagree on facing, open or hinge; the halves share one state byte.");
        RequireSharedLock(lower, upper, "upperHalf", path);
        foreach (var half in new[] { lower, upper })
            if (half.Fluid || half.Falls || half.NeedsSupport || half.StackMax >= 2)
                throw new InvalidOperationException(
                    $"Block '{path}' pairs with upperHalf '{name}', but '{half.Name}' is a fluid, falls, needs support or stacks; a half must stand with its partner.");
        return id;
    }
}
