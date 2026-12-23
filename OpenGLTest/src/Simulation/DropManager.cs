using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Simulation;

/// <summary>
/// Owns the live item drops: spawns them where blocks break, pulls nearby ones toward the
/// player, and reports what was collected each tick for the caller to credit to an inventory.
/// </summary>
public class DropManager
{
    /// <summary>How close the player must get before a drop starts flying toward them (3 blocks).</summary>
    public const float PickupRange = 3f;

    // Drops aim below the eye so they fly to the player's chest rather than into the camera
    internal const float CollectHeightOffset = 0.35f;

    private readonly List<ItemDrop> _drops = [];
    private readonly List<ushort> _collected = [];
    // Parallel to _collected after a multi-collector Update: the index of the collector each went to
    private readonly List<int> _collectedBy = [];
    // Parallel to _collected: where each collected drop was when it was taken
    private readonly List<Vector3> _collectedAt = [];
    // Reused by SpawnLoot so a break does not allocate; main thread only, like the rest
    private readonly List<ushort> _loot = [];

    public IReadOnlyList<ItemDrop> Drops => _drops;

    /// <summary>An instance-owning block entity claims its loot before ordinary id-only rolls (blasts/support pops).</summary>
    internal Func<ushort, Vector3, bool>? InstanceLoot { get; set; }

    /// <summary>Takes <paramref name="drop"/> out of the world uncollected (a thief's grab); false if it is gone.</summary>
    public bool Remove(ItemDrop drop) => _drops.Remove(drop);

    /// <summary>Drops every tracked drop (a client rebuilds its list from a server snapshot).</summary>
    public void Clear() => _drops.Clear();

    /// <summary>
    /// A TNT blast of <paramref name="radius"/> at <paramref name="center"/> shoves every idle drop in
    /// range away from it (<see cref="BlastImpulse"/>), so loot flies out of a crater.
    /// </summary>
    public void ApplyBlastImpulse(Vector3 center, float radius)
    {
        for (var i = 0; i < _drops.Count; i++)
            _drops[i].Push(BlastImpulse.At(center, _drops[i].Position, radius));
    }

    /// <summary>
    /// Block ids collected during the most recent <c>Update</c>. Valid until the next one.
    /// </summary>
    private readonly List<UI.InventoryPanel.ItemStack?> _collectedInstances = [];
    public IReadOnlyList<UI.InventoryPanel.ItemStack?> CollectedInstances => _collectedInstances;

    public ReadOnlySpan<ushort> Collected => CollectionsMarshal.AsSpan(_collected);

    /// <summary>
    /// After the multi-collector <see cref="Update(float, IReadOnlyList{DropCollector}, ChunkManager)"/>:
    /// for each entry of <see cref="Collected"/>, the index of the collector it went to. Empty after
    /// the single-player overload. Valid until the next update.
    /// </summary>
    public ReadOnlySpan<int> CollectedBy => CollectionsMarshal.AsSpan(_collectedBy);

    /// <summary>World position of each entry of <see cref="Collected"/> when it was collected. Valid until the next update.</summary>
    public ReadOnlySpan<Vector3> CollectedAt => CollectionsMarshal.AsSpan(_collectedAt);

    /// <summary>Spawns an owned instance without losing metadata.</summary>
    public void SpawnInstance(UI.InventoryPanel.ItemStack stack, Vector3 position, Vector3? toss = null, float? delay = null)
    {
        _drops.Add(new ItemDrop(stack.DefinitionId, position, toss, delay) { Instance = stack.CloneAs(0) });
    }

    /// <summary>Rolls <paramref name="table"/> for the cell at <paramref name="blockPosition"/> (with its
    /// <paramref name="state"/> in the context) and drops every rolled id at the cell's center: a harvest's yield, which
    /// leaves the block standing.</summary>
    public void SpawnTable(LootTable table, Vector3 blockPosition, byte state = 0)
    {
        _loot.Clear();
        table.Roll(new LootContext((int)blockPosition.X, (int)blockPosition.Y, (int)blockPosition.Z, State: state), _loot);
        foreach (var id in _loot)
            Spawn(id, blockPosition);
    }

    public void Spawn(ushort blockId, Vector3 blockPosition)
    {
        if (BlockType.ById[blockId] == null && !ItemRegistry.IsItem(blockId)) return;

        _drops.Add(new ItemDrop(blockId, blockPosition + new Vector3(0.5f)));
    }

    /// <summary>
    /// Drops a block or item at an exact world position (no cell-center snap), for throws.
    /// <paramref name="pickupDelaySeconds"/> is how long it waits before it can be collected (null
    /// keeps the short default). Air and unknown ids drop nothing.
    /// </summary>
    public void SpawnAt(ushort blockId, Vector3 position, Vector3? toss = null, float? pickupDelaySeconds = null)
    {
        if (BlockType.ById[blockId] == null && !ItemRegistry.IsItem(blockId)) return;

        _drops.Add(new ItemDrop(blockId, position, toss, pickupDelaySeconds));
    }

    /// <summary>
    /// A thrown <paramref name="itemId"/> that stays where it landed (<see cref="Item.ThrowSticks"/>): its flight stopped
    /// at <paramref name="impact"/> heading along the unit <paramref name="heading"/>, in the terrain, or in
    /// <paramref name="host"/>'s body when one is given. See <see cref="ItemDrop.StickInTerrain"/> and
    /// <see cref="ItemDrop.StickInBody"/>. Null (nothing spawned) for an unknown id.
    /// </summary>
    public ItemDrop? SpawnStuck(ushort itemId, Vector3 impact, Vector3 heading, Mob? host = null,
        float? pickupDelaySeconds = null)
    {
        if (BlockType.ById[itemId] == null && !ItemRegistry.IsItem(itemId)) return null;

        var drop = new ItemDrop(itemId, ThrownProjectile.StuckCenter(itemId, impact, heading), toss: null, pickupDelaySeconds);
        if (host != null) drop.StickInBody(heading, host);
        else drop.StickInTerrain(heading);
        _drops.Add(drop);
        return drop;
    }

    /// <summary>
    /// Puts back a stuck drop exactly where a save or a server snapshot recorded it (<paramref name="center"/> is
    /// <see cref="ItemDrop.Position"/>, not the impact): in the terrain, or (<paramref name="inBody"/>) a client's
    /// hostless mirror of one riding a mob. False for an unknown id.
    /// <paramref name="pickupDelaySeconds"/> is the saved grace threshold; null keeps the legacy default.
    /// </summary>
    public bool SpawnRestoredStuck(ushort itemId, Vector3 center, Vector3 heading, bool inBody, float age,
        float? pickupDelaySeconds = null)
    {
        if (!SpawnRestored(itemId, center, Vector3.Zero, age, pickupDelaySeconds: pickupDelaySeconds)) return false;
        var drop = _drops[^1];
        if (heading.LengthSquared() < 1e-8f) return true;
        heading = Vector3.Normalize(heading);
        if (inBody) drop.StickInBody(heading, null);
        else drop.StickInTerrain(heading);
        return true;
    }

    /// <summary>Lets go of every drop stuck in a mob that died or is no longer among <paramref name="mobs"/>, so it
    /// falls where the mob was and can be taken.</summary>
    public void ReleaseOrphans(IReadOnlyList<Mob> mobs)
    {
        for (var i = 0; i < _drops.Count; i++)
        {
            if (_drops[i].Host is not { } host) continue;
            if (!host.IsDead && Contains(mobs, host)) continue;
            _drops[i].Unstick();
        }
    }

    private static bool Contains(IReadOnlyList<Mob> mobs, Mob mob)
    {
        for (var i = 0; i < mobs.Count; i++)
            if (ReferenceEquals(mobs[i], mob)) return true;
        return false;
    }

    /// <summary>
    /// Puts back a drop a save recorded, with its exact position, velocity and age and no pop.
    /// A null <paramref name="pickupDelaySeconds"/> keeps the legacy default; <paramref name="count"/> is a merged
    /// stack's <see cref="ItemDrop.Count"/> (ignored for a drop with an instance, which is always one).
    /// False (and nothing added) for an id that is neither a block nor an item, the same guard
    /// as <see cref="SpawnAt"/>.
    /// </summary>
    public bool SpawnRestored(ushort blockId, Vector3 position, Vector3 velocity, float age,
        UI.InventoryPanel.ItemStack? instance = null, float? pickupDelaySeconds = null, int count = 1)
    {
        if (BlockType.ById[blockId] == null && !ItemRegistry.IsItem(blockId)) return false;

        _drops.Add(new ItemDrop(blockId, position, velocity, age, pickupDelaySeconds)
            { Instance = instance, Count = instance == null ? Math.Max(1, count) : 1 });
        return true;
    }

    /// <summary>
    /// Rolls what a destroyed block leaves behind into <paramref name="into"/>: its loot table,
    /// or the block itself when it declares none (<see cref="LootTable.None"/> yields nothing).
    /// Every destruction path — mining, TNT, felling — rolls through here, so the yield never
    /// depends on how the block came down. Unknown ids (air, items) roll nothing. Tree wood
    /// rolls the band its thickness (read from <see cref="LootContext.State"/>) falls in, a wide trunk's girth shell its
    /// wood's <see cref="BlockType.ShellLoot"/> when it has one. A block broken in its
    /// harvest's ripe stage (a ripe crop) rolls its harvest table too, so breaking it never yields less than picking it.
    /// </summary>
    public static void RollLoot(ushort blockId, LootContext context, List<ushort> into)
    {
        var type = BlockType.ById[blockId];
        if (type == null) return;

        if (type.Renderer == BlockRenderer.TreeWood)
        {
            if (type.ShellLoot is { } shell && WoodState.IsShell(context.State))
            {
                shell.Roll(context, into);
                return;
            }
            var band = WoodLootBand.Select(type.WoodLootBands, WoodState.Thickness(context.State));
            if (band.Self) into.Add(blockId);
            else band.Table?.Roll(context, into);
            return;
        }

        if (type.LootTable == null) into.Add(blockId);
        else type.LootTable.Roll(context, into);

        if (type.Harvest is { } harvest && harvest.IsRipe(context.State))
            harvest.Loot.Roll(context, into);
    }

    /// <summary>Drops the found part fitted into the structure whose anchor is <paramref name="anchorId"/> (an alloy
    /// furnace's crucible, a bloomery's tuyere, <see cref="BlockType.MultiblockFitting"/>), as it comes down; nothing for
    /// a structure that takes none.</summary>
    public void SpawnFitting(ushort anchorId, Vector3 at)
    {
        if (BlockType.ById[anchorId]?.MultiblockFitting is { } fitting)
            Spawn(fitting.ItemId, at);
    }

    /// <summary>
    /// Rolls a destroyed block's loot and drops every rolled id at the center of the cell the
    /// block occupied. The cell doubles as the loot context, so position-dependent rolls (the
    /// pebble's yield) see where the block stood. <paramref name="count"/> carries an
    /// explicit pile size for a player-built stack (see <see cref="PileCount"/>); 0 derives it.
    /// <paramref name="secondary"/> carries the obsidian share of a player-built pebble pile,
    /// <paramref name="state"/> the destroyed cell's state byte (tree wood's thickness band).
    /// With <paramref name="crush"/> (a hammer broke it) the block drops as the quern would grind it: the block's own crush
    /// recipe's result when the quern takes the block (stone into its pebbles, cobblestone into gravel), else its rolled
    /// loot with every id a quern recipe takes ground into that recipe's result (an ore chunk, <see cref="Crush"/>).
    /// A crafting station also drops the item of every upgrade its state byte says it carries (a saw on a workbench), so
    /// every break path (a hand, a blast, a support or fluid pop) hands them back with it.
    /// </summary>
    /// <remarks>A structure's fitted part comes back through <see cref="SpawnFitting"/>, which its break paths call.</remarks>
    public void SpawnLoot(ushort blockId, Vector3 blockPosition, int count = 0, int secondary = 0, byte state = 0,
        bool crush = false)
    {
        if (InstanceLoot?.Invoke(blockId, blockPosition) == true) return;
        foreach (var upgrade in BlockType.ById[blockId]?.Upgrades ?? [])
            if (upgrade.IsSet(state)) Spawn(upgrade.ItemId, blockPosition);
        _loot.Clear();
        if (crush && ContentRegistry.CrushRecipeForInput(blockId) is { } whole)
        {
            SpawnCrushed(whole, blockPosition);
            return;
        }
        RollLoot(blockId,
            new LootContext((int)blockPosition.X, (int)blockPosition.Y, (int)blockPosition.Z, count, secondary, state),
            _loot);
        if (crush) Crush(_loot);

        foreach (var id in _loot)
            Spawn(id, blockPosition);
    }

    /// <summary>What one crush of <paramref name="recipe"/> throws out at <paramref name="position"/>: its
    /// <see cref="CrushRecipe.Outputs"/>, each as many times as it names, the rule a hammer's break and the quern share
    /// (a quern hands them to its pipes first).</summary>
    public void SpawnCrushed(CrushRecipe recipe, Vector3 position)
    {
        foreach (var (id, count) in recipe.Outputs)
            for (var i = 0; i < count; i++)
                Spawn(id, position);
    }

    /// <summary>
    /// Crushes rolled loot in place the way the quern would: each id with a crush recipe becomes that recipe's result, as
    /// many as one crush makes, and everything else is left as it is. What a hammer's break drops.
    /// </summary>
    public static void Crush(List<ushort> loot)
    {
        var count = loot.Count;
        for (var i = 0; i < count; i++)
        {
            if (ContentRegistry.CrushRecipeForInput(loot[i]) is not { } recipe) continue;
            loot[i] = recipe.ResultId;
            for (var extra = 1; extra < recipe.ResultCount; extra++)
                loot.Add(recipe.ResultId);
        }
    }

    /// <summary>
    /// Explicit loot count for a destroyed stackable block: its state byte when it holds a
    /// player-built pile, else 0 meaning "derive from the world". Callers must read the state
    /// before the block is cleared, and pass 0 straight through for ordinary blocks.
    /// </summary>
    public static int PileCount(ushort blockId, byte state)
    {
        var max = BlockType.ById[blockId]?.StackMax ?? 0;
        if (BlockType.ById[blockId]?.Renderer == BlockRenderer.Pebbles)
            return PebbleGenerator.TryDecode(state, max, out var total, out _) ? total : 0;
        return max >= 2 && state >= 1 && state <= max ? state : 0;
    }

    /// <summary>
    /// Obsidian share for a destroyed pebble pile: the packed count for a player pile, else 0
    /// meaning "derive it from the world hash". Other blocks always read 0.
    /// </summary>
    public static int PileSecondary(ushort blockId, byte state)
    {
        if (BlockType.ById[blockId]?.Renderer != BlockRenderer.Pebbles)
            return 0;
        var max = BlockType.ById[blockId]?.StackMax ?? 0;
        return PebbleGenerator.TryDecode(state, max, out _, out var obsidian) ? obsidian : 0;
    }

    /// <summary>
    /// Whether the last <see cref="Update(float, Vector3, ChunkManager, Func{ushort, bool}, float)"/> saw a
    /// drop within pickup range that the pool refused (a full inventory). The HUD's "Inventory
    /// full" warning fires on this turning true and stays silent while it stays true; a drop the
    /// pool has room for again clears it.
    /// </summary>
    public bool PickupBlocked => _blockedCollectors.Contains(0);

    // Collector indices with a drop in range they refused this update (see BlockedCollectors)
    private readonly List<int> _blockedCollectors = [];

    /// <summary>
    /// The collector indices that had a drop within their own pickup range refused this update (a
    /// full pool): the local player's index drives the HUD's "Inventory full" warning, so a goblin
    /// refusing a stone at its feet never warns anyone. Empty when nothing was refused.
    /// </summary>
    public IReadOnlyList<int> BlockedCollectors => _blockedCollectors;

    /// <summary>
    /// Advances the drops, collecting what reaches the player. A drop whose id
    /// <paramref name="canCollect"/> refuses is never attracted and stays on the ground,
    /// so a full inventory pool ignores pickups instead of sucking them up. A drop is attracted once within
    /// <paramref name="range"/> (<see cref="PickupRange"/> by default).
    /// </summary>
    public void Update(float deltaTime, Vector3 playerPosition, ChunkManager chunks,
        Func<ushort, bool>? canCollect = null, float range = PickupRange)
    {
        _collected.Clear();
        _collectedInstances.Clear();
        _collectedBy.Clear();
        _collectedAt.Clear();
        _blockedCollectors.Clear();
        if (_drops.Count == 0) return;

        var target = playerPosition - Vector3.UnitY * CollectHeightOffset;
        var rangeSquared = range * range;

        // Back to front so removing a collected drop doesn't skip the next one
        for (var i = _drops.Count - 1; i >= 0; i--)
        {
            var drop = _drops[i];
            var wanted = canCollect?.Invoke(drop.BlockId) ?? true;
            var inRange = Vector3.DistanceSquared(drop.Position, target) <= rangeSquared;
            // A drop within reach that the pool refuses is what the HUD's "Inventory full"
            // warning reads; it is still not attracted, so the drop stays on the ground
            if (!wanted && inRange && !_blockedCollectors.Contains(0)) _blockedCollectors.Add(0);

            if (!drop.Update(deltaTime, target, wanted && inRange, chunks)) continue;

            // Belt and braces: a drop that latched before its pool filled still needs room
            if (!wanted && !(canCollect?.Invoke(drop.BlockId) ?? true)) continue;

            Collect(drop, collector: -1);
            _drops.RemoveAt(i);
        }
    }

    // Reports a taken drop: one Collected entry per item it carries (a merged stack credits its whole count through
    // the same per-item path as single drops); collector -1 is the single-player overload, which fills no CollectedBy
    private void Collect(ItemDrop drop, int collector)
    {
        for (var n = 0; n < drop.Count; n++)
        {
            _collected.Add(drop.BlockId);
            _collectedInstances.Add(drop.Instance);
            _collectedAt.Add(drop.Position);
            if (collector >= 0) _collectedBy.Add(collector);
        }
    }

    private float _mergeClock;
    // Reused by MergeAndExpire: the indices of the mergeable drops per (id, merge-grid cell), and the spare lists
    private readonly Dictionary<(ushort Id, int X, int Y, int Z), List<int>> _mergeGrid = new();
    private readonly Stack<List<int>> _mergeLists = new();
    private readonly HashSet<ItemDrop> _absorbed = [];

    /// <summary>
    /// The authoritative housekeeping of the loose drops (singleplayer and the server, never a client, whose drops
    /// mirror the server's): every <see cref="SimulationConfig.DropMergeIntervalSeconds"/> it removes the drops older
    /// than <see cref="SimulationConfig.DropDespawnSeconds"/> and merges the loose drops of one id lying within
    /// <see cref="SimulationConfig.DropMergeRadius"/> of each other into one carrying their summed
    /// <see cref="ItemDrop.Count"/> (at most <see cref="SimulationConfig.DropMaxMergedCount"/>), so fluids washing out a
    /// field of plants or a blast leave a few stacks rather than hundreds of entities to simulate and draw. The older
    /// drop (the lower index) keeps its place and takes the others in. Drops with their own instance data, stuck ones
    /// and ones flying to a collector take part in neither.
    /// </summary>
    public void MergeAndExpire(float deltaTime)
    {
        _mergeClock -= deltaTime;
        if (_mergeClock > 0f) return;
        _mergeClock = SimulationConfig.DropMergeIntervalSeconds;

        _drops.RemoveAll(d => d.CanMerge && d.Age >= SimulationConfig.DropDespawnSeconds);
        if (_drops.Count < 2) return;

        // Bucket every mergeable drop by id and a grid of DropMergeRadius cells; a pair within the radius always lies
        // in the same or a neighboring cell
        const float cell = SimulationConfig.DropMergeRadius;
        foreach (var list in _mergeGrid.Values) { list.Clear(); _mergeLists.Push(list); }
        _mergeGrid.Clear();
        for (var i = 0; i < _drops.Count; i++)
        {
            var drop = _drops[i];
            if (!drop.CanMerge) continue;
            var key = (drop.BlockId, (int)MathF.Floor(drop.Position.X / cell), (int)MathF.Floor(drop.Position.Y / cell),
                (int)MathF.Floor(drop.Position.Z / cell));
            if (!_mergeGrid.TryGetValue(key, out var bucket))
                _mergeGrid[key] = bucket = _mergeLists.Count > 0 ? _mergeLists.Pop() : [];
            bucket.Add(i);
        }

        _absorbed.Clear();
        for (var i = 0; i < _drops.Count; i++)
        {
            var keeper = _drops[i];
            if (!keeper.CanMerge || _absorbed.Contains(keeper)) continue;
            MergeAround(keeper, i, cell);
        }
        if (_absorbed.Count > 0) _drops.RemoveAll(_absorbed.Contains);
        _absorbed.Clear();
    }

    // Takes into keeper (index i) every later mergeable drop of its id within the radius, while its count has room
    private void MergeAround(ItemDrop keeper, int i, float cell)
    {
        var cx = (int)MathF.Floor(keeper.Position.X / cell);
        var cy = (int)MathF.Floor(keeper.Position.Y / cell);
        var cz = (int)MathF.Floor(keeper.Position.Z / cell);
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (!_mergeGrid.TryGetValue((keeper.BlockId, cx + dx, cy + dy, cz + dz), out var bucket)) continue;
            foreach (var j in bucket)
            {
                if (j <= i) continue;
                var other = _drops[j];
                if (_absorbed.Contains(other)) continue;
                if (keeper.Count + other.Count > SimulationConfig.DropMaxMergedCount) continue;
                if (Vector3.DistanceSquared(keeper.Position, other.Position)
                    > SimulationConfig.DropMergeRadius * SimulationConfig.DropMergeRadius) continue;
                keeper.Absorb(other);
                _absorbed.Add(other);
            }
        }
    }

    /// <summary>
    /// The multiplayer server's pickup: every drop flies to the nearest collector whose pool has
    /// room for it (attracted once within that collector's <see cref="DropCollector.Range"/>, by default
    /// <see cref="PickupRange"/>; a nearer collector whose own range does not hold the drop never keeps it from one
    /// whose range does), and a
    /// collected drop is reported in <see cref="Collected"/> with its collector's index in
    /// <see cref="CollectedBy"/>, so each player's own inventory is credited. A drop whose chunk is
    /// not loaded is left untouched (neither collected nor simulated, so it cannot fall through the
    /// unloaded air); one nobody can take lets go of any player it was flying at and falls back to
    /// the ground.
    /// </summary>
    public void Update(float deltaTime, IReadOnlyList<DropCollector> collectors, ChunkManager chunks)
    {
        _collected.Clear();
        _collectedInstances.Clear();
        _collectedBy.Clear();
        _collectedAt.Clear();
        _blockedCollectors.Clear();
        if (_drops.Count == 0) return;

        var lift = Vector3.UnitY * CollectHeightOffset;

        // Back to front so removing a collected drop doesn't skip the next one
        for (var i = _drops.Count - 1; i >= 0; i--)
        {
            var drop = _drops[i];
            var (cx, cy, cz) = drop.Position.BlockCell();
            if (chunks.ChunkAt(cx, cy, cz) == null) continue;

            // The nearest wanting collector whose own range holds the drop wins; failing that, the nearest wanting
            // one overall, toward which the drop only simulates (or keeps flying, once latched)
            var nearest = -1;
            var nearestSquared = float.MaxValue;
            var target = Vector3.Zero;
            var inRangeIndex = -1;
            var inRangeSquared = float.MaxValue;
            var inRangeTarget = Vector3.Zero;
            for (var c = 0; c < collectors.Count; c++)
            {
                var collector = collectors[c];
                var aim = collector.Eye - lift;
                var distanceSquared = Vector3.DistanceSquared(drop.Position, aim);
                var rangeSquared = collector.Range * collector.Range;
                // A collector within reach that refuses the drop is a blocked pool (see
                // BlockedCollectors), and is not a candidate to fly it in
                if (!(collector.CanCollect?.Invoke(drop.BlockId) ?? true))
                {
                    if (distanceSquared <= rangeSquared && !_blockedCollectors.Contains(c))
                        _blockedCollectors.Add(c);
                    continue;
                }
                if (distanceSquared <= rangeSquared && distanceSquared < inRangeSquared)
                {
                    inRangeIndex = c;
                    inRangeSquared = distanceSquared;
                    inRangeTarget = aim;
                }
                if (distanceSquared >= nearestSquared) continue;
                nearest = c;
                nearestSquared = distanceSquared;
                target = aim;
            }

            if (nearest < 0)
            {
                drop.Release();
                drop.Update(deltaTime, drop.Position, false, chunks);
                continue;
            }

            var inRange = inRangeIndex >= 0;
            if (inRange)
            {
                nearest = inRangeIndex;
                target = inRangeTarget;
            }
            if (!drop.Update(deltaTime, target, inRange, chunks)) continue;

            Collect(drop, nearest);
            _drops.RemoveAt(i);
        }
    }
}
