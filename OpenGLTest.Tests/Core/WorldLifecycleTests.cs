using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Simulation.Lanterns;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.Core;

/// <summary>
/// The World lifecycle on the headless path: a storeless world plays at once, a store-backed one
/// loads (streaming only, input refused) until its ready sphere is meshed, restores the saved
/// player, then plays; <see cref="World.SaveAndDispose"/> writes the player, frees the world and
/// ends it, so the seed can change and a second world reads the save back.
/// </summary>
/// <remarks>
/// Every world here keeps the player at y = 1e6, as <c>ChunkGenerationWorkerTests</c> does: every
/// chunk the workers stream there is all air, so meshes are empty (a null pool can apply them),
/// and no mob can spawn naturally (the spawn search needs solid ground). Updates are driven with
/// the measured wall-clock delta, so the config timeouts mean real seconds, and
/// <see cref="World.LoadTimedOut"/> is asserted false so a load is proven by readiness.
/// </remarks>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed partial class WorldLifecycleTests : IDisposable
{
    private const float High = 1e6f;
    private const double LoadWallSeconds = 60;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly List<World> _worlds = [];

    public WorldLifecycleTests() => TestContent.EnsureLoaded();

    public void Dispose()
    {
        // A failed assertion must not leave a live world behind: the next test's Apply would throw
        foreach (var world in _worlds)
            world.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
            // A teardown that timed out keeps the seed locked; the failing test already says why
        }

        try
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void SuccessfulSavedConsumableInstanceUseSpendsTheSelectedInstance()
    {
        WorldSeed.Apply(WorldSeed.Default);
        const string rawPlayer = """
            {"Position":[0,1000000,0],"Health":100,"Inventory":{"Tools":[
              {"InstanceId":101,"Name":"item/bandage"},
              {"InstanceId":200,"Name":"item/copper_pickaxe"}],
              "Hotbar":[
                {"IsTool":true,"ToolInstance":101},
                {"IsTool":true,"ToolInstance":101},
                {"IsTool":true,"ToolInstance":200}],
              "Offhand":{"IsTool":true,"ToolInstance":101},
              "SelectedIndex":0,"NextToolInstance":201}}
            """;
        var parsed = PlayerSaveCodec.TryParse(Encoding.UTF8.GetBytes(rawPlayer));
        Assert.NotNull(parsed);
        Assert.NotNull(parsed!.Inventory);
        WriteRawPlayerFile(rawPlayer);

        ChunkSaveStore? store = new(_dir);
        World? world = null;
        bool? closed = null;
        var primaryConsumed = false;
        var primaryAliasesCleared = false;
        var unrelatedInstancePreserved = false;
        var normalStackConsumed = false;
        try
        {
            world = NewWorld(store);
            store = null; // the World owns the store from here
            Assert.Equal(WorldPhase.Loading, world.Phase);
            Assert.True(RunUntil(world, () => world.IsPlaying, LoadWallSeconds), "the saved-player world did not start playing");
            Assert.False(world.LoadTimedOut, "the world started playing on timeout rather than readiness");
            Assert.Equal(100, world.Health);

            // A full-health refusal must leave this saved instance and both aliases alone.
            Assert.False(world.RightClick.TryUseSelected(World.InteractionReach, out _));
            var bandage = ContentRegistry.RequireItem("bandage").Id;
            Assert.Equal(bandage, world.Inventory.ToolItemId(101));
            Assert.Equal(101, world.Inventory.SlotAt(0).ToolInstance);
            Assert.Equal(101, world.Inventory.Offhand.ToolInstance);

            world.LocalPlayer.DamagePlayer(5);
            var before = world.Health;
            Assert.True(world.RightClick.TryUseSelected(World.InteractionReach, out var outcome));
            Assert.Equal(RightClickOutcome.ItemUse, outcome);
            Assert.True(world.Health > before, "the successful use did not heal the player");
            primaryConsumed = world.Inventory.ToolItemId(101) == 0;
            primaryAliasesCleared = world.Inventory.SlotAt(0).IsEmpty && world.Inventory.SlotAt(1).IsEmpty
                                    && world.Inventory.Offhand.IsEmpty;
            unrelatedInstancePreserved = world.Inventory.ToolItemId(200) == ContentRegistry.RequireItem("copper_pickaxe").Id;

            // The ordinary stack path still consumes one and clears the final stack slot.
            Assert.True(world.Inventory.Add(bandage));
            world.Inventory.EquipStackable(3, bandage);
            world.Inventory.Select(3);
            world.LocalPlayer.DamagePlayer(5);
            Assert.Equal(1, world.Inventory.CountFor(bandage));
            Assert.True(world.RightClick.TryUseSelected(World.InteractionReach, out outcome));
            Assert.Equal(RightClickOutcome.ItemUse, outcome);
            Assert.Equal(0, world.Inventory.CountFor(bandage));
            normalStackConsumed = world.Inventory.SlotAt(3).IsEmpty;
        }
        finally
        {
            if (world != null)
                closed = world.SaveAndDispose();
            else if (store != null)
                closed = store.Shutdown(TimeSpan.FromSeconds(10));
        }

        Assert.True(closed, "the test world/store did not close cleanly");
        Assert.Equal(WorldPhase.Disposed, world!.Phase);
        Assert.False(WorldSeed.WorldIsLive);
        Assert.True(unrelatedInstancePreserved, "spending the consumable changed an unrelated tool instance");
        Assert.True(normalStackConsumed, "the ordinary stack-backed consumable path failed to consume its final unit");
        Assert.True(primaryConsumed && primaryAliasesCleared,
            $"successful bandage use did not consume saved instance 101 and clear all hotbar/offhand aliases " +
            $"(instance id={world.Inventory.ToolItemId(101)}, main slot={world.Inventory.SlotAt(0)}, offhand={world.Inventory.Offhand})");
    }

    [Fact]
    public void CreativeSuccessfulSavedConsumableInstanceUseRemainsFree()
    {
        WorldSeed.Apply(WorldSeed.Default);
        const string rawPlayer = """
            {"Position":[0,1000000,0],"Health":50,"Creative":true,"Inventory":{"Tools":[
              {"InstanceId":301,"Name":"item/bandage"}],
              "Hotbar":[{"IsTool":true,"ToolInstance":301}],"SelectedIndex":0,"NextToolInstance":302}}
            """;
        WriteRawPlayerFile(rawPlayer);

        ChunkSaveStore? store = new(_dir);
        World? world = null;
        bool? closed = null;
        var effectApplied = false;
        var instanceRetained = false;
        try
        {
            world = NewWorld(store);
            store = null;
            Assert.True(RunUntil(world, () => world.IsPlaying, LoadWallSeconds), "the saved-player world did not start playing");
            Assert.False(world.LoadTimedOut, "the world started playing on timeout rather than readiness");
            Assert.True(world.Camera.IsCreative);
            var before = world.Health;
            effectApplied = world.RightClick.TryUseSelected(World.InteractionReach, out var outcome);
            Assert.Equal(RightClickOutcome.ItemUse, outcome);
            Assert.True(world.Health > before);
            instanceRetained = world.Inventory.ToolItemId(301) == ContentRegistry.RequireItem("bandage").Id;
        }
        finally
        {
            if (world != null)
                closed = world.SaveAndDispose();
            else if (store != null)
                closed = store.Shutdown(TimeSpan.FromSeconds(10));
        }

        Assert.True(closed, "the test world/store did not close cleanly");
        Assert.Equal(WorldPhase.Disposed, world!.Phase);
        Assert.False(WorldSeed.WorldIsLive);
        Assert.True(effectApplied && instanceRetained, "creative use spent the saved consumable instance");
    }

    [Fact]
    public void LanternInventoryPlacedAndDroppedStateSurvivesARealWorldSaveAndReopen()
    {
        WorldSeed.Apply(WorldSeed.Default);
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });
        var first = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(first, () => first.IsPlaying, LoadWallSeconds));
        var lantern = ContentRegistry.RequireBlock("lantern").Id;
        var coal = ContentRegistry.RequireItem("coal").Id;
        first.Inventory.Add(lantern);
        first.Inventory.PickBlock(lantern);
        first.Inventory.Add(coal, 3);
        var heldSlot = first.Inventory.SelectedIndex;
        var state = LanternState.Held(first.Inventory)!;
        state.Move(first.Inventory, ChestMove.DepositStack(coal, 3));
        state.Advance(.25f);
        var remaining = state.Remaining;
        var placed = LanternCodec.Export(state);
        placed.Cell = [2, (int)High, 2]; placed.Block = "block/lantern";
        first.Lanterns.Restore([placed]);
        var chunk = first.GetChunkManager().ChunkAt(2, (int)High, 2)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(2, (int)High, 2);
        chunk.SetBlockRaw(lx, ly, lz, lantern, 0);
        // A second independently fuelled lantern goes through the real Q-drop path.
        first.Inventory.Add(lantern);
        var thrown = first.Inventory.Tools.Last();
        first.Inventory.Add(coal, 3);
        var thrownState = LanternState.Of(thrown)!;
        thrownState.Move(first.Inventory, ChestMove.DepositStack(coal, 3));
        thrownState.Advance(.25f);
        first.Inventory.EquipTool(9, thrown.InstanceId); first.Inventory.Select(9);
        Assert.True(first.ThrowSelected(false, new Vector3(3f, High, 3f), Vector3.UnitX, first.Inventory));
        first.Inventory.Select(heldSlot);
        Assert.True(first.SaveAndDispose());
        var second = NewWorld(new ChunkSaveStore(_dir));
        second.GetChunkManager().Headless = true;
        Assert.Equal(remaining, LanternState.Held(second.Inventory)!.Remaining);
        Assert.Equal(2, LanternState.Held(second.Inventory)!.Storage.CountOf(coal));
        Assert.Equal(remaining, LanternState.Of(second.Lanterns.Peek((2, (int)High, 2)))!.Remaining);
        Assert.True(RunUntil(second, () => second.IsPlaying && second.Drops.Any(d => d.Instance != null), LoadWallSeconds));
        var drop = second.Drops.First(d => d.Instance != null);
        Assert.Equal(remaining, LanternState.Of(drop.Instance)!.Remaining);
        Assert.Equal(2, LanternState.Of(drop.Instance)!.Storage.CountOf(coal));
        Assert.True(second.SaveAndDispose());
        Assert.Equal(remaining, Assert.Single(ReadEntitiesFile()!.Drops!, d => d.Instance != null).Instance!.Lantern!.Remaining);
    }

    private World NewWorld(ChunkSaveStore? store, bool clientMode = false)
    {
        var world = new World(null!, null!, null!, null!, null!, null!, null, store,
            clientMode: clientMode);
        _worlds.Add(world);
        return world;
    }

    private const int CacheProbeX = 123456;
    private const int CacheProbeZ = -654321;

    // Keep the original ColumnData out of the test method's JIT locals. The array copies are an
    // output oracle, not a reference to the cache entry we expect the final world to release.
    private sealed record ColumnSnapshot(int[] Heights, byte[] DirtDepth, float[] EntranceWeight,
        float[] CaveIntensity, Biome[] Biomes, int[] Bed, int[] WaterLevel, bool[] Oasis,
        int MinHeight, int MaxHeight, int MaxWaterLevel, float CornerWarmth, float CornerWetness)
    {
        public static ColumnSnapshot From(ColumnData c) => new(c.Heights.ToArray(), c.DirtDepth.ToArray(),
            c.EntranceWeight.ToArray(), c.CaveIntensity.ToArray(), c.Biomes.ToArray(), c.Bed.ToArray(),
            c.WaterLevel.ToArray(), c.Oasis.ToArray(), c.MinHeight, c.MaxHeight, c.MaxWaterLevel,
            c.CornerWarmth, c.CornerWetness);

        public void AssertMatches(ColumnData c)
        {
            Assert.True(Heights.SequenceEqual(c.Heights));
            Assert.True(DirtDepth.SequenceEqual(c.DirtDepth));
            Assert.True(EntranceWeight.SequenceEqual(c.EntranceWeight));
            Assert.True(CaveIntensity.SequenceEqual(c.CaveIntensity));
            Assert.True(Biomes.SequenceEqual(c.Biomes));
            Assert.True(Bed.SequenceEqual(c.Bed));
            Assert.True(WaterLevel.SequenceEqual(c.WaterLevel));
            Assert.True(Oasis.SequenceEqual(c.Oasis));
            Assert.Equal(MinHeight, c.MinHeight);
            Assert.Equal(MaxHeight, c.MaxHeight);
            Assert.Equal(MaxWaterLevel, c.MaxWaterLevel);
            Assert.Equal(CornerWarmth, c.CornerWarmth);
            Assert.Equal(CornerWetness, c.CornerWetness);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference<ColumnData> Weak, ColumnSnapshot Snapshot) CacheProbe()
    {
        var column = ColumnCache.Get(CacheProbeX, CacheProbeZ);
        return (new WeakReference<ColumnData>(column), ColumnSnapshot.From(column));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AssertProbeStillCached(WeakReference<ColumnData> weak)
    {
        Assert.True(weak.TryGetTarget(out var original));
        Assert.Same(original, ColumnCache.Get(CacheProbeX, CacheProbeZ));
    }

    /// <summary>Updates <paramref name="world"/> with measured wall deltas (clamped to 0.1 s)
    /// until <paramref name="done"/> holds; false when <paramref name="wallSeconds"/> ran out.</summary>
    private static bool RunUntil(World world, Func<bool> done, double wallSeconds, Action? afterUpdate = null)
    {
        var sw = Stopwatch.StartNew();
        var last = 0.0;
        while (!done())
        {
            if (sw.Elapsed.TotalSeconds > wallSeconds)
                return false;
            var now = sw.Elapsed.TotalSeconds;
            world.Update(Math.Min(now - last, 0.1), null);
            last = now;
            afterUpdate?.Invoke();
            Thread.Sleep(1);
        }

        return true;
    }

    private void WritePlayerFile(PlayerSaveData data)
    {
        var store = new ChunkSaveStore(_dir);
        store.EnqueueFile(PlayerSaveCodec.FileName, PlayerSaveCodec.ToBytes(data));
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));
    }

    private void WriteRawPlayerFile(string json)
    {
        var store = new ChunkSaveStore(_dir);
        store.EnqueueFile(PlayerSaveCodec.FileName, Encoding.UTF8.GetBytes(json));
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));
    }

    private void WriteEntitiesFile(EntitySaveData data)
    {
        var store = new ChunkSaveStore(_dir);
        store.EnqueueFile(EntitySaveCodec.FileName, EntitySaveCodec.ToBytes(data));
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));
    }

    private EntitySaveData? ReadEntitiesFile()
    {
        var store = new ChunkSaveStore(_dir);
        var data = EntitySaveCodec.TryParse(store.ReadFile(EntitySaveCodec.FileName));
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));
        return data;
    }

    /// <summary>Grants a few stone, equips it on hotbar slot 0 and selects it: a new survival
    /// world starts empty, so a throw or a consume is a no-op until something is granted and
    /// equipped. Add may already have auto-equipped slot 0, hence the guard against toggling.</summary>
    private static ushort EquipRock(World world)
    {
        var id = TerrainGenerator.RockBlock;
        world.Inventory.Add(id, 10);
        if (world.Inventory.IdAt(0) != id)
            world.Inventory.EquipStackable(0, id);
        world.Inventory.Select(0);
        return id;
    }

    [Fact]
    public void StorelessWorldStartsPlayingAndTearsDown()
    {
        var world = NewWorld(null);
        Assert.Equal(WorldPhase.Playing, world.Phase);
        Assert.True(world.IsLoaded);
        Assert.Equal(1f, world.LoadProgress);
        Assert.Empty(world.Inventory.StackEntries(InventoryCategory.Blocks));

        var result = world.SaveAndDispose();
        Assert.True(result);
        Assert.Equal(WorldPhase.Disposed, world.Phase);
        Assert.False(WorldSeed.WorldIsLive);
        Assert.Equal(0, world.GetChunkManager().Chunks.Count);

        // Idempotent: the second call reports the first result and changes nothing
        Assert.Equal(result, world.SaveAndDispose());
        Assert.False(WorldSeed.WorldIsLive);
    }

    [Fact]
    public void FinalQuietWorldReleasesColumnValuesWhileAnotherWorldKeepsThem()
    {
        // Client Worlds also own the process seed. Neither generates columns in the background,
        // so the far-away probe cannot be evicted during this ownership check.
        var first = NewWorld(null, clientMode: true);
        var last = NewWorld(null, clientMode: true);
        var (weak, snapshot) = CacheProbe();

        Assert.True(first.SaveAndDispose());
        Assert.True(WorldSeed.WorldIsLive);
        AssertProbeStillCached(weak);
        Assert.True(first.SaveAndDispose()); // An ended owner must not release the live owner's cache.
        Assert.True(WorldSeed.WorldIsLive);
        AssertProbeStillCached(weak);

        Assert.True(last.SaveAndDispose());
        Assert.False(WorldSeed.WorldIsLive);
        GC.Collect(); // Test-only root check; production does not force a collection.
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(weak.TryGetTarget(out _), "the final world left ColumnData rooted by ColumnCache");

        var recomputed = ColumnCache.Get(CacheProbeX, CacheProbeZ);
        snapshot.AssertMatches(recomputed);
        Assert.True(last.SaveAndDispose()); // Repeated disposal must not clear a new entry.
        Assert.Same(recomputed, ColumnCache.Get(CacheProbeX, CacheProbeZ));

        // A menu-launched next world applies even the same seed before construction.
        WorldSeed.Apply(WorldSeed.Value);
        var reopened = NewWorld(null, clientMode: true);
        snapshot.AssertMatches(ColumnCache.Get(CacheProbeX, CacheProbeZ));
        Assert.True(reopened.SaveAndDispose());
    }

    [Fact]
    public void StoreBackedWorldIgnoresNonFiniteSavedLookAndClockFields()
    {
        WorldSeed.Apply(WorldSeed.Default);
        WriteRawPlayerFile($"{{\"Position\":[0,{High},0],\"Yaw\":1e1000,\"Pitch\":-1e1000,\"RespawnEye\":[1,1e1000,1],\"LightingClock\":1e9999,\"Health\":37}}");

        var world = NewWorld(new ChunkSaveStore(_dir));
        Assert.Equal(new Vector3(0f, High, 0f), world.Camera.Position);
        Assert.True(float.IsFinite(world.Camera.Yaw));
        Assert.True(float.IsFinite(world.Camera.Pitch));
        Assert.Equal(37, world.Health);
        Assert.True(RunUntil(world, () => world.IsPlaying, LoadWallSeconds));
        Assert.True(double.IsFinite(world.LightingTime));
        Assert.True(world.SaveAndDispose());
    }

    [Fact]
    public void StoreBackedWorldLoadsRestoresThePlayerThenPlays()
    {
        // An exported inventory with one block pool (not the stone thrown below) changed
        var source = TestInventory.Stocked();
        var exported = source.Export();
        var changed = exported.Blocks!.First(s =>
            SaveNames.TryResolve(s.Name, out var id) && id != TerrainGenerator.RockBlock && s.Count > 1);
        changed.Count -= 1;
        Assert.True(SaveNames.TryResolve(changed.Name, out var changedId));
        var changedCount = changed.Count!.Value;
        Assert.NotEqual(source.CountFor(changedId), changedCount);

        WritePlayerFile(new PlayerSaveData
        {
            Position = [0f, High, 0f],
            Yaw = 12f,
            Pitch = -20f,
            Creative = true,
            Flying = true,
            Health = 42,
            LightingClock = 500,
            RespawnEye = [1f, High, 1f],
            Inventory = exported
        });

        var world = NewWorld(new ChunkSaveStore(_dir));
        Assert.Equal(WorldPhase.Loading, world.Phase);
        Assert.False(world.IsLoaded);
        Assert.Equal(new Vector3(0f, High, 0f), world.Camera.Position);
        Assert.Equal(12f, world.Camera.Yaw);
        Assert.Equal(-20f, world.Camera.Pitch);
        Assert.True(world.Camera.IsFlying && world.Camera.IsCreative);
        Assert.Equal(42, world.Health);
        Assert.Equal(changedCount, world.Inventory.CountFor(changedId));
        Assert.True(world.Camera.SuppressLook);

        // Nothing may edit a world that is still loading: the throw spends nothing and drops nothing
        var rock = EquipRock(world);
        var before = world.Inventory.CountFor(rock);
        Assert.True(before > 1);
        world.Throws.ThrowSelected();
        Assert.Empty(world.Drops);
        Assert.Equal(before, world.Inventory.CountFor(rock));
        Assert.False(world.Throws.TryBeginThrowCharge());
        Assert.False(world.RightClick.TryUseSelected(World.InteractionReach));

        var progress = new List<float> { world.LoadProgress };
        Assert.True(RunUntil(world, () => world.IsLoaded, LoadWallSeconds, () => progress.Add(world.LoadProgress)),
            "the world did not finish loading");
        Assert.All(progress, p => Assert.InRange(p, 0f, 1f));
        for (var i = 1; i < progress.Count; i++)
            Assert.True(progress[i] >= progress[i - 1], $"load progress fell from {progress[i - 1]} to {progress[i]}");

        Assert.Equal(WorldPhase.Playing, world.Phase);
        Assert.False(world.LoadTimedOut, "the world started playing on the timeout, not on readiness");
        Assert.Equal(1f, world.LoadProgress);
        Assert.False(world.Camera.SuppressLook);
        Assert.True(Math.Abs(world.LightingTime - 500) < 1, $"lighting clock {world.LightingTime} did not resume");
        Assert.Equal(new Vector3(0f, High, 0f), world.Camera.Position);

        // Playing now: the same throw spends a unit and drops it
        world.Throws.ThrowSelected();
        Assert.Single(world.Drops);
        Assert.Equal(before - 1, world.Inventory.CountFor(rock));

        Assert.True(world.SaveAndDispose());
        Assert.False(WorldSeed.WorldIsLive);
        Assert.Equal(0, world.GetChunkManager().Chunks.Count);
        Assert.Empty(world.GetLodManager().RegionList);

        // The teardown ended the world: the seed may change and another world can be built on it
        WorldSeed.Apply(WorldSeed.Default + 5);
        var second = NewWorld(null);
        Assert.True(WorldSeed.WorldIsLive);
        Assert.True(second.SaveAndDispose());
        Assert.False(WorldSeed.WorldIsLive);
    }

    [Fact]
    public void OnlyCreditedFirstFindsReplaceTheHudToast()
    {
        WorldSeed.Apply(WorldSeed.Default);
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });

        World? world = null;
        var closed = false;
        var loaded = false;
        var loadTimedOut = false;
        var fillerAdded = false;
        var targetDropsSpawned = false;
        var initialItemsUnknown = false;
        var usedAfterFiller = -1;
        var collectedIds = Array.Empty<ushort>();
        var batchDropIds = Array.Empty<ushort>();
        var toastAfterBatch = "";
        var flintCountAfterBatch = -1;
        var coalCountAfterBatch = -1;
        var flintKnownAfterBatch = false;
        var coalKnownAfterBatch = true;
        var knownPickupSpawned = false;
        var flintCountAfterKnownPickup = -1;
        var toastAfterKnownPickup = "";
        try
        {
            world = NewWorld(new ChunkSaveStore(_dir));
            loaded = RunUntil(world, () => world.IsPlaying, LoadWallSeconds);
            loadTimedOut = world.LoadTimedOut;
            if (loaded && !loadTimedOut)
            {
                var bone = ContentRegistry.RequireItem("bone").Id;
                var coal = ContentRegistry.RequireItem("coal").Id;
                var flint = ContentRegistry.RequireItem("flint").Id;
                initialItemsUnknown = !world.Inventory.Knows(coal) && !world.Inventory.Knows(flint);
                var fillerCount = Inventory.MiscCapacity - world.Inventory.UsedOf(InventoryCategory.Misc) - 1;

                fillerAdded = Inventory.CategoryOf(bone) == InventoryCategory.Misc
                    && Inventory.CategoryOf(coal) == InventoryCategory.Misc
                    && Inventory.CategoryOf(flint) == InventoryCategory.Misc
                    && fillerCount > 0
                    && world.Inventory.Add(bone, fillerCount);
                usedAfterFiller = world.Inventory.UsedOf(InventoryCategory.Misc);
                if (fillerAdded)
                {
                    var target = world.Camera.Position - Vector3.UnitY * DropManager.CollectHeightOffset;
                    // The manager scans from newest to oldest, so flint is credited before coal.
                    // Only one shared misc-pool slot remains when both callbacks run.
                    var coalSpawned = world.DropSpawner.SpawnRestored(coal, target, Vector3.Zero, age: 5f);
                    var flintSpawned = world.DropSpawner.SpawnRestored(flint, target, Vector3.Zero, age: 5f);
                    targetDropsSpawned = coalSpawned && flintSpawned;
                    if (targetDropsSpawned)
                    {
                        world.Pickup.Update(1d / 60d);
                        collectedIds = world.DropSpawner.Collected.ToArray();
                        batchDropIds = world.Drops.ItemIds().ToArray();
                        toastAfterBatch = world.Toast.Text;
                        flintCountAfterBatch = world.Inventory.CountFor(flint);
                        coalCountAfterBatch = world.Inventory.CountFor(coal);
                        flintKnownAfterBatch = world.Inventory.Knows(flint);
                        coalKnownAfterBatch = world.Inventory.Knows(coal);

                        // Free one slot, move within the loaded high-air region but out of range
                        // of the refused coal, and confirm a known accepted pickup leaves the toast alone.
                        world.Inventory.Remove(bone, 1);
                        world.Camera.TestTeleport(new Vector3(5f, High, 0f), world.Camera.Yaw, world.Camera.Pitch);
                        world.Toast.Show("Keep this toast");
                        var knownTarget = world.Camera.Position - Vector3.UnitY * DropManager.CollectHeightOffset;
                        knownPickupSpawned = world.DropSpawner.SpawnRestored(flint, knownTarget, Vector3.Zero, age: 5f);
                        if (knownPickupSpawned)
                        {
                            world.Pickup.Update(1d / 60d);
                            flintCountAfterKnownPickup = world.Inventory.CountFor(flint);
                            toastAfterKnownPickup = world.Toast.Text;
                        }
                    }
                }
            }
        }
        finally
        {
            if (world != null)
                closed = world.SaveAndDispose();
        }

        Assert.True(closed, "the world did not shut down cleanly");
        Assert.True(loaded, "the world did not finish loading");
        Assert.False(loadTimedOut, "the world started playing on the timeout, not on readiness");
        Assert.True(initialItemsUnknown);
        Assert.True(fillerAdded);
        Assert.Equal(Inventory.MiscCapacity - 1, usedAfterFiller);
        Assert.True(targetDropsSpawned);
        var coalId = ContentRegistry.RequireItem("coal").Id;
        var flintId = ContentRegistry.RequireItem("flint").Id;
        Assert.Equal(new[] { flintId, coalId }, collectedIds);
        Assert.Equal(new[] { coalId }, batchDropIds);
        Assert.Equal(1, flintCountAfterBatch);
        Assert.Equal(0, coalCountAfterBatch);
        Assert.True(flintKnownAfterBatch);
        Assert.False(coalKnownAfterBatch);
        Assert.Equal($"New: {Inventory.DisplayName(flintId)}", toastAfterBatch);
        Assert.True(knownPickupSpawned);
        Assert.Equal(2, flintCountAfterKnownPickup);
        Assert.Equal("Keep this toast", toastAfterKnownPickup);
    }

    [Fact]
    public void SaveAndDisposeWritesThePlayerASecondWorldReadsBack()
    {
        // Only a position, so every other field takes its default
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });

        var first = NewWorld(new ChunkSaveStore(_dir));
        Assert.Equal(WorldPhase.Loading, first.Phase); // a store means loading, even for a fresh world
        Assert.Equal(new PlayerHealth().Health, first.Health);
        Assert.True(RunUntil(first, () => first.IsLoaded, LoadWallSeconds), "the first world did not finish loading");
        Assert.False(first.LoadTimedOut);

        var pose = new Vector3(5f, High + 3f, 7f);
        first.Camera.TestTeleport(pose, 45f, 10f);
        var rock = EquipRock(first);
        Assert.True(first.Inventory.ConsumeSelected());
        Assert.True(first.Inventory.ConsumeSelected());
        var rockCount = first.Inventory.CountFor(rock);
        var slot = first.Inventory.SlotAt(0);
        Assert.True(first.SaveAndDispose());
        Assert.False(WorldSeed.WorldIsLive);

        // A new store over the same folder: the first one was shut down by its world
        var second = NewWorld(new ChunkSaveStore(_dir));
        Assert.Equal(pose, second.Camera.Position);
        Assert.Equal(45f, second.Camera.Yaw);
        Assert.Equal(10f, second.Camera.Pitch);
        Assert.Equal(rockCount, second.Inventory.CountFor(rock));
        Assert.Equal(slot, second.Inventory.SlotAt(0));
        Assert.True(second.SaveAndDispose());
        Assert.False(WorldSeed.WorldIsLive);
    }

    [Fact]
    public void ASandwormRoundTripsThroughSaveAndReloadAndResumesTheHunt()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });

        var first = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(first, () => first.IsLoaded, LoadWallSeconds), "the first world did not finish loading");
        Assert.True(first.SpawnEntity(Sandworm.EntityName, new Vector3(2f, High - 1f, 2f)));
        var worm = Assert.Single(first.Sandworms);
        Assert.Equal(SandwormPhase.Thump, worm.Phase);
        var head = worm.Position;
        var wounded = worm.MaxHealth - 40;
        worm.RestoreState(wounded, 0.5f, Vector3.Zero);
        Assert.True(first.SaveAndDispose());

        var second = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(second, () => second.IsLoaded, LoadWallSeconds), "the second world did not finish loading");

        // The worm burrows under the surface, far under the spawn bubble, so it waits for its chunk like any saved mob
        Assert.True(RunUntil(second, () => second.Sandworms.Count > 0, LoadWallSeconds), "the worm was not restored");

        // Back where it was with its wounds, and already hunting: a restore never thumps a second time
        var restored = Assert.Single(second.Sandworms);
        Assert.Equal(head, restored.Position);
        Assert.Equal(wounded, restored.Health);
        Assert.NotEqual(SandwormPhase.Thump, restored.Phase);
        Assert.Contains(restored, second.Mobs);
        Assert.True(second.SaveAndDispose());
    }

    [Fact]
    public void ALostGardenRoomComesBackHiddenRootedAndHarryingAsItWasLeft()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });

        var first = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(first, () => first.IsLoaded, LoadWallSeconds), "the first world did not finish loading");
        Assert.True(first.SpawnEntity(WokenStatue.EntityName, new Vector3(5f, High - 1f, 2f)));
        Assert.True(first.GardenMobs.TrySpawn(SpitterBloom.EntityName, new Vector3(-3f, High - 1f, 2f),
            new GardenMobState(Face: GardenFace.WallEast), out _));
        Assert.True(first.GardenMobs.TrySpawn(MossBoar.EntityName, new Vector3(3f, High - 1f, -4f),
            new GardenMobState(Harry: true), out _));
        Assert.True(first.GardenMobs.TrySpawn(DriftSpore.EntityName, new Vector3(-3f, High - 1f, -4f),
            new GardenMobState(HomeHeight: High + 1f), out _));
        foreach (var mob in first.GardenMobs.Mobs)
            mob.RestoreState(mob.MaxHealth - 2, mob.Facing, Vector3.Zero);
        var saved = first.GardenMobs.Mobs.Select(m => (m.Type.Name, m.Position, m.Health, m.State)).OrderBy(m => m.Name).ToList();
        Assert.Equal(4, saved.Count);
        Assert.True(first.SaveAndDispose());

        var second = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(second, () => second.IsLoaded, LoadWallSeconds), "the second world did not finish loading");
        // Read right after the flip, before a manager has run
        Assert.Equal(saved, second.GardenMobs.Mobs.Select(m => (m.Type.Name, m.Position, m.Health, m.State))
            .OrderBy(m => m.Name).ToList());
        Assert.True(second.SaveAndDispose());
    }

    [Fact]
    public void EntitiesRoundTripThroughSaveAndReload()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });

        var first = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(first, () => first.IsLoaded, LoadWallSeconds), "the first world did not finish loading");
        Assert.False(first.LoadTimedOut);

        // A large slime, so the restore cannot pass on the default size either
        Assert.True(first.SpawnEntity("slime", new Vector3(2f, High - 1f, 2f), SlimeSize.Max));
        Assert.True(first.SpawnEntity("goblin", new Vector3(-2f, High - 1f, 3f)));
        Assert.True(first.SpawnEntity(Hellbrute.EntityName, new Vector3(3f, High - 1f, -3f)));
        Assert.True(first.SpawnEntity(Cinderwitch.EntityName, new Vector3(-3f, High - 1f, -3f)));
        Assert.True(first.SpawnEntity(Galeraptor.EntityName, new Vector3(4f, High - 1f, 4f)));
        Assert.True(first.SpawnEntity(Cloudgolem.EntityName, new Vector3(-4f, High - 1f, 4f)));
        // One of each wild animal, in rows near the player: one over a chunk that never loads would wait, not restore
        foreach (var (name, i) in WildlifeSpecies.Names.Select((name, i) => (name, i)))
            Assert.True(first.SpawnEntity(name, new Vector3(-8f + 2f * (i % 10), High - 1f, 8f + 2f * (i / 10))));
        // A tower skeleton above the first floor
        Assert.True(first.SpawnEntity(Skeleton.EntityName, new Vector3(5f, High - 1f, -5f)));
        // A second, first-floor skeleton left unbound, beside the first one bound to a tower floor
        Assert.True(first.SpawnEntity(Skeleton.EntityName, new Vector3(-5f, High - 1f, -5f)));
        // The three cave kinds beside the surface player (their chunks load with it), one at a scenario tier its
        // position (far above the caves, depth tier 0) cannot give back
        Assert.True(first.SpawnEntity(Shardling.EntityName, new Vector3(6f, High - 1f, 6f)));
        Assert.True(first.SpawnEntity(Sporeling.EntityName, new Vector3(-6f, High - 1f, 6f), tier: 3));
        Assert.True(first.SpawnEntity(Magmaborn.EntityName, new Vector3(6f, High - 1f, -6f)));
        var tieredCave = Assert.Single(first.CaveMobs, m => m.Tier > 0);
        // A raptor at a zone tier its position cannot give back, as one that flew off its spawn's storey or zone
        var tieredSky = Assert.Single(first.SkyMobs, m => m is Galeraptor);
        tieredSky.RestoreTier(SkyDifficulty.TierAt(tieredSky.Position.X, tieredSky.Position.Y, tieredSky.Position.Z) == 0 ? 1 : 0);
        var boundFloor = new TowerFloorRef(7, -3, 4);
        var bound = Assert.Single(first.Skeletons, s => s.Position.X > 0f);
        bound.Floor = boundFloor;
        var slime = Assert.Single(first.Slimes);
        var goblin = Assert.Single(first.Goblins);
        Assert.True(slime.Size > SlimeSize.Min);
        // A wounded, turned and moving slime, so the restore cannot pass on spawn defaults
        var slimeHealth = slime.MaxHealth - 1;
        var slimeVelocity = new Vector3(0.5f, 0f, -0.25f);
        slime.RestoreState(slimeHealth, 1.25f, slimeVelocity);
        // The body center as the mob reports it, not the feet handed to SpawnEntity
        var slimeCenter = slime.Position;
        var slimeFacing = slime.Facing;
        var goblinCenter = goblin.Position;
        var goblinAmmo = goblin.Ammo;
        var goblinHealth = goblin.Health;
        // Every hell, sky, cave and tower kind wounded and turned, so the restore keeps each kind and its own state
        var realmSaved = new List<(Type Kind, Vector3 Center, int Health, float Facing)>();
        var realmSpawned = first.HellMobs.Concat<RealmMob>(first.SkyMobs).Concat(first.CaveMobs).Concat(first.Skeletons)
            .Concat(first.Wildlife).ToList();
        foreach (var realmMob in realmSpawned)
        {
            realmMob.RestoreState(realmMob.MaxHealth - 2, 0.75f, Vector3.Zero);
            realmSaved.Add((realmMob.GetType(), realmMob.Position, realmMob.Health, realmMob.Facing));
        }
        // Two hell, two sky, three cave kinds, two skeletons and every wild animal, each spawned above
        Assert.Equal(2 + 2 + 3 + 2 + WildlifeSpecies.Names.Length, realmSaved.Count);
        var caveTier = tieredCave.Tier;
        var caveCenter = tieredCave.Position;
        var cavePool = tieredCave.MaxHealth;
        var (skyCenter, skyTier, skyPool) = (tieredSky.Position, tieredSky.Tier, tieredSky.MaxHealth);
        var boundCenter = bound.Position;
        var unboundCenter = Assert.Single(first.Skeletons, s => s != bound).Position;

        // The whole stack thrown leaves as one pile, which the save keeps with every item
        var rock = EquipRock(first);
        var held = first.Inventory.CountFor(rock);
        first.Throws.ThrowSelected(wholeStack: true);
        var thrown = Assert.Single(first.Drops);
        Assert.Equal(held, thrown.Count);
        Assert.Equal(0, first.Inventory.CountFor(rock));
        var dropPosition = thrown.Position;
        var dropVelocity = thrown.Velocity;
        Assert.True(first.SaveAndDispose());

        var second = NewWorld(new ChunkSaveStore(_dir));
        Assert.Empty(second.Mobs); // nothing spawns before the flip
        Assert.True(RunUntil(second, () => second.IsLoaded, LoadWallSeconds), "the second world did not finish loading");
        Assert.False(second.LoadTimedOut);

        // Read right after the flipping Update: FinishLoading spawns before any manager has run,
        // and one more Update would let gravity pull everything down through the all-air chunks.
        var restoredSlime = Assert.Single(second.Slimes);
        Assert.Equal(slime.Size, restoredSlime.Size);
        Assert.Equal(slimeCenter, restoredSlime.Position);
        Assert.Equal(slimeHealth, restoredSlime.Health);
        Assert.Equal(slimeFacing, restoredSlime.Facing);
        Assert.Equal(slimeVelocity, restoredSlime.Velocity);

        var restoredGoblin = Assert.Single(second.Goblins);
        Assert.Equal(goblinCenter, restoredGoblin.Position);
        Assert.Equal(goblinAmmo, restoredGoblin.Ammo);
        Assert.Equal(goblinHealth, restoredGoblin.Health);
        var restoredRealm = second.HellMobs.Concat<RealmMob>(second.SkyMobs).Concat(second.CaveMobs)
            .Concat(second.Skeletons).Concat(second.Wildlife).ToList();
        Assert.Equal(realmSaved.Count, restoredRealm.Count);
        foreach (var (kind, center, health, facing) in realmSaved)
        {
            var restored = Assert.Single(restoredRealm, m => m.GetType() == kind && m.Position == center);
            Assert.Equal(center, restored.Position);
            Assert.Equal(health, restored.Health);
            Assert.Equal(facing, restored.Facing);
        }
        // The bound skeleton came back bound to the same tower floor; the unbound one came back bound to none
        var restoredSkeleton = Assert.Single(second.Skeletons, s => s.Position == boundCenter);
        Assert.Equal(boundFloor, restoredSkeleton.Floor);
        Assert.Null(Assert.Single(second.Skeletons, s => s.Position == unboundCenter).Floor);
        // The tiered cave mob came back at its saved tier with the same, tier-scaled pool, not its position's tier 0
        var restoredCave = Assert.Single(second.CaveMobs, m => m.Position == caveCenter);
        Assert.Equal(caveTier, restoredCave.Tier);
        Assert.Equal(cavePool, restoredCave.MaxHealth);
        Assert.True(restoredCave.MaxHealth > restoredCave.Type.MaxHealth);
        // The sky one likewise came back at its saved zone tier and pool
        var restoredSky = Assert.Single(second.SkyMobs, m => m.Position == skyCenter);
        Assert.Equal(skyTier, restoredSky.Tier);
        Assert.Equal(skyPool, restoredSky.MaxHealth);
        Assert.Equal(2 + realmSaved.Count, second.Mobs.Count); // RefreshMobs ran at the flip

        var restoredDrop = Assert.Single(second.Drops);
        Assert.Equal(rock, restoredDrop.BlockId);
        Assert.Equal(dropPosition, restoredDrop.Position);
        Assert.Equal(dropVelocity, restoredDrop.Velocity);
        Assert.Equal(held, restoredDrop.Count);
        Assert.True(second.SaveAndDispose());
    }

    [Fact]
    public void AGoblinReturnsFlintItCannotCreditAfterACompletedPickupBatch()
    {
        WorldSeed.Apply(WorldSeed.Default);
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });
        WriteEntitiesFile(new EntitySaveData
        {
            Mobs =
            [
                new EntitySaveData.MobData
                {
                    Type = "goblin",
                    Position = [0f, High, 0f],
                    Ammo = MobConfig.GoblinStoneMax - 1
                }
            ]
        });

        World? world = null;
        var closed = false;
        var collected = 0;
        var ammoDelta = 0;
        var remainingDrops = 0;
        try
        {
            world = NewWorld(new ChunkSaveStore(_dir));
            Assert.True(RunUntil(world, () => world.IsPlaying, LoadWallSeconds), "the world did not finish loading");
            Assert.False(world.LoadTimedOut);

            var goblin = Assert.Single(world.Goblins);
            var ammoBefore = goblin.Ammo;
            Assert.Equal(MobConfig.GoblinStoneMax - 1, ammoBefore);

            // Keep the local player out of the pickup range; this update still runs the world's
            // production DropPickup path with its real GoblinManager and DropManager.
            world.Camera.TestTeleport(new Vector3(1_000f, High, 1_000f), world.Camera.Yaw, world.Camera.Pitch);
            var target = goblin.Position - Vector3.UnitY * DropManager.CollectHeightOffset;
            var flint = ContentRegistry.RequireItem("flint").Id;
            Assert.True(world.DropSpawner.SpawnRestored(flint, target, Vector3.Zero, age: 5f));
            Assert.True(world.DropSpawner.SpawnRestored(flint, target, Vector3.Zero, age: 5f));
            Assert.Equal(2, world.Drops.Count);

            world.Pickup.Update(1d / 60d);
            collected = world.DropSpawner.CollectedCounts.ToArray().Sum();
            ammoDelta = goblin.Ammo - ammoBefore;
            remainingDrops = world.Drops.Count;
        }
        finally
        {
            if (world != null)
                closed = world.SaveAndDispose();
        }

        Assert.True(closed, "the world did not shut down cleanly");
        Assert.Equal(2, collected);
        Assert.Equal(1, ammoDelta);
        Assert.Equal(1, remainingDrops);
    }

    [Fact]
    public void ACaveMobSpawnedWithNoTierTakesTheDepthTierOfItsFeet()
    {
        var world = NewWorld(null);
        Assert.True(world.IsPlaying);

        // Above the echo bottom the depth tier is 0, so the spawn op's tierless sporeling is a tier-0 one
        var feet = new Vector3(0f, High - 1f, 0f);
        Assert.True(world.SpawnEntity(Sporeling.EntityName, feet));
        var sporeling = Assert.IsType<Sporeling>(Assert.Single(world.CaveMobs));
        Assert.Equal(CaveDifficulty.TierAt(feet.Y), sporeling.Tier);
        Assert.Equal(0, sporeling.Tier);
        Assert.Contains(sporeling, world.Mobs);
        Assert.True(world.SaveAndDispose());
    }

    // The default seed's nearest battle tower: only a site-built tower record is saved and restored
    private static TowerSite NearestTower()
    {
        Assert.True(TowerPlacement.TryFindNearest(0, 0, 4, out var site), "no tower within the window");
        return site;
    }

    // An awake tower record of the nearest site in world, and a king bound to it standing at (x, High, z): the state a
    // finished ritual leaves, without the ritual's frames over terrain this all-air test world never streams
    private static (TowerRecord Record, SkeletonKing King) RaiseBoundKing(World world, float x, float z)
    {
        var record = world.Towers.Track(NearestTower());
        record.AltarState = TowerAltarState.Awake;
        var king = world.SkeletonKingManager!.Spawn(new Vector3(x, High, z), record.KingHome, spawnIn: false);
        Assert.NotNull(king);
        return (record, king);
    }

    [Fact]
    public void TheSkeletonKingRoundTripsAndResumesItsFight()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });

        var first = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(first, () => first.IsLoaded, LoadWallSeconds), "the first world did not finish loading");

        // An unbound king (the scenario's spawn op), wounded so the restore cannot pass on a fresh pool
        Assert.True(first.SpawnEntity(SkeletonKing.EntityName, new Vector3(-3f, High - 1f, 3f)));
        var unbound = Assert.Single(first.SkeletonKings);
        Assert.Null(unbound.Home.Tower);
        unbound.RestoreState(unbound.MaxHealth - 30, 0.5f, Vector3.Zero);
        var unboundCenter = unbound.Position;
        var unboundHealth = unbound.Health;

        // A tower-bound king wounded into the second phase
        var (record, bound) = RaiseBoundKing(first, 3f, 3f);
        bound.RestoreState(bound.MaxHealth / 2, 0.25f, Vector3.Zero);
        var boundHealth = bound.Health;
        var share = boundHealth / (float)bound.MaxHealth;
        Assert.True(SkeletonKingBrain.PhaseOf(share) >= 2, "the saved king must be past the first phase");
        var home = bound.Home;
        var altar = record.AltarCell;
        Assert.True(first.SaveAndDispose());

        var second = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(second, () => second.IsLoaded, LoadWallSeconds), "the second world did not finish loading");

        // Both kings came back by kind with their wounds, read right after the flipping Update like the other mobs
        Assert.Equal(2, second.SkeletonKings.Count);
        var restoredUnbound = Assert.Single(second.SkeletonKings, k => k.Home.Tower == null);
        Assert.Equal(unboundCenter, restoredUnbound.Position);
        Assert.Equal(unboundHealth, restoredUnbound.Health);
        var restored = Assert.Single(second.SkeletonKings, k => k.Home.Tower != null);
        Assert.Equal(boundHealth, restored.Health);
        Assert.Equal(home.Tower, restored.Home.Tower);
        Assert.Equal(home.Feet, restored.Home.Feet);
        Assert.Contains(restored, second.Mobs);

        // The fight resumes where it stood: the restored health sets the phase silently, and no summon is owed
        // (an owed summon would win the next choice whatever the range)
        restored.Brain.Observe(restored.Health / (float)restored.MaxHealth);
        Assert.Equal(SkeletonKingBrain.PhaseOf(share), restored.Phase);
        Assert.Equal(SkeletonKingAttack.None, restored.Brain.Choose(1000f, false, false, false));

        // The tower stayed awake across the reload: no second ritual while its king walks
        var tower = Assert.Single(second.Towers.Records, r => r.Key == home.Tower);
        Assert.Equal(TowerAltarState.Awake, tower.AltarState);
        Assert.Equal(AltarVerdict.Awake, second.UseAltar(new Vector3(altar.X, altar.Y, altar.Z)));
        Assert.True(second.SaveAndDispose());
    }

    [Fact]
    public void AKingKilledBeforeASaveLeavesItsTowerDefeated()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });

        var first = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(first, () => first.IsLoaded, LoadWallSeconds), "the first world did not finish loading");
        var (record, king) = RaiseBoundKing(first, 3f, 3f);
        var key = record.Key;
        var altar = record.AltarCell;

        // The killing blow lands with no update after it: the save itself settles the altar, never dormant
        king.TakeDamage(king.Health);
        Assert.True(king.IsDead);
        Assert.True(first.SaveAndDispose());

        var second = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(second, () => second.IsLoaded, LoadWallSeconds), "the second world did not finish loading");
        Assert.Empty(second.SkeletonKings);
        var tower = Assert.Single(second.Towers.Records, r => r.Key == key);
        Assert.Equal(TowerAltarState.Defeated, tower.AltarState);
        Assert.True(tower.BossDefeated);
        Assert.Equal(AltarVerdict.Defeated, second.UseAltar(new Vector3(altar.X, altar.Y, altar.Z)));
        Assert.True(second.SaveAndDispose());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MalformedStationSaveIsArchivedBeforeWorldReplacement(bool serverMode)
    {
        WorldSeed.Apply(WorldSeed.Default);
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, StationSaveCodec.FileName);
        var original = System.Text.Encoding.UTF8.GetBytes("{\"Querns\":[");
        File.WriteAllBytes(path, original);

        var world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir),
            serverMode: serverMode);
        _worlds.Add(world);
        Assert.True(world.SaveAndDispose());

        var archivePath = path + ".bad";
        var archiveExists = File.Exists(archivePath);
        var archiveMatches = archiveExists && File.ReadAllBytes(archivePath).SequenceEqual(original);
        var reopened = new ChunkSaveStore(_dir);
        var replacement = StationSaveCodec.TryParse(reopened.ReadFile(StationSaveCodec.FileName));
        var replacementParses = replacement != null;
        Assert.True(reopened.Shutdown(TimeSpan.FromSeconds(10)));

        Assert.True(archiveMatches && replacementParses,
            $"archive exists={archiveExists}, archived bytes match={archiveMatches}, replacement parses={replacementParses}");
    }

    [Fact]
    public void StationsSurviveASaveAndReloadWhileTheirChunkIsAway()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });
        var seeded = new ChunkSaveStore(_dir);
        seeded.EnqueueFile(StationSaveCodec.FileName, StationSaveCodec.ToBytes(new StationSaveData
        {
            Querns = [new StationSaveData.QuernData { Cell = [0, 0, 0], Input = "item/malachite_ore" }],
            Campfires = [new StationSaveData.CampfireData { Cell = [4, 0, 0], Lit = true, BurnLeft = 12f }],
        }));
        Assert.True(seeded.Shutdown(TimeSpan.FromSeconds(10)));

        // The stations' cells are nowhere near the player, so their chunks never load: the managers
        // freeze them (no sweep), and a save must still carry them
        var world = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(world, () => world.IsLoaded, LoadWallSeconds), "the world did not finish loading");
        // Play a moment (RunUntil reports false when its time runs out, which is the point here)
        Assert.False(RunUntil(world, () => false, 0.5));
        Assert.True(world.SaveAndDispose());

        var store = new ChunkSaveStore(_dir);
        var data = StationSaveCodec.TryParse(store.ReadFile(StationSaveCodec.FileName));
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));
        Assert.NotNull(data);
        var quern = Assert.Single(data!.Querns!);
        Assert.Equal("item/malachite_ore", quern.Input);
        var fire = Assert.Single(data.Campfires!);
        Assert.True(fire.Lit);
        Assert.Equal(12f, fire.BurnLeft);
    }

    [Fact]
    public void APendingLanternSurvivesRestoreTimeoutWithoutRepeatedDiscardWarningsAndRestoresOnce()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });
        var lantern = ContentRegistry.RequireBlock("lantern").Id;
        var coal = ContentRegistry.RequireItem("coal").Id;
        var inventory = Inventory.Empty();
        inventory.Add(lantern); inventory.PickBlock(lantern); inventory.Add(coal, 2);
        var fuel = LanternState.Held(inventory)!;
        fuel.Move(inventory, ChestMove.DepositStack(coal, 2)); fuel.Advance(.5f);
        var far = new Vector3(100000f, High, 0f);
        WriteEntitiesFile(new EntitySaveData
        {
            Drops =
            [
                new() { Item = SaveNames.NameOf(lantern), Position = [far.X, far.Y, far.Z],
                    Instance = InventorySaveCodec.ExportInstance(inventory.Tools.Single(), []) },
                new() { Item = SaveNames.NameOf(TerrainGenerator.RockBlock), Position = [far.X, far.Y, far.Z] },
            ],
        });
        var first = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(first, () => first.IsPlaying, LoadWallSeconds));
        Assert.Null(first.GetChunkManager().ChunkAt((int)far.X, (int)far.Y, (int)far.Z));
        var original = Console.Out;
        using var text = new StringWriter();
        var capture = TextWriter.Synchronized(text);
        string report;
        try
        {
            Console.SetOut(capture);
            first.Persistence.RestorePendingEntities(SaveConfig.EntityRestoreTimeoutSeconds + 1);
            for (var i = 0; i < 5; i++) first.Persistence.RestorePendingEntities(1);
            const string marker = "lantern timeout log drained";
            Log.WriteLine(marker);
            Assert.True(SpinWait.SpinUntil(() =>
            {
                lock (capture) return text.ToString().Contains(marker, StringComparison.Ordinal);
            }, TimeSpan.FromSeconds(5)));
            lock (capture) report = text.ToString();
        }
        finally { Console.SetOut(original); }
        Assert.Single(report.Split('\n'), line => line.Contains("Entity save: discarded", StringComparison.Ordinal));
        Assert.Contains("1 drop(s)", report);
        Assert.Empty(first.Drops);
        Assert.True(first.SaveAndDispose());
        var pending = Assert.Single(ReadEntitiesFile()!.Drops!);
        Assert.Equal(fuel.Remaining, pending.Instance!.Lantern!.Remaining);
        Assert.Equal(1, pending.Instance.Lantern.Storage!.Slots!.Single().Count);

        // Stream the retained drop's chunk in a fresh session, out of pickup range.
        WritePlayerFile(new PlayerSaveData { Position = [far.X + 10f, High, far.Z] });
        var second = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(second, () => second.IsPlaying && second.Drops.Any(d => d.Instance != null), LoadWallSeconds));
        for (var i = 0; i < 5; i++) second.Persistence.RestorePendingEntities(1);
        var restored = Assert.Single(second.Drops);
        Assert.Equal(fuel.Remaining, LanternState.Of(restored.Instance)!.Remaining);
        Assert.Equal(1, LanternState.Of(restored.Instance)!.Storage.CountOf(coal));
        Assert.True(second.SaveAndDispose());
        Assert.Equal(fuel.Remaining, Assert.Single(ReadEntitiesFile()!.Drops!).Instance!.Lantern!.Remaining);
    }

    [Fact]
    public void AFarSavedDropWaitsForItsChunk()
    {
        var rock = SaveNames.NameOf(TerrainGenerator.RockBlock);
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });
        // Twelve chunks out: inside the load sphere, outside the ready sphere the flip waits for
        var far = new Vector3(200f, High, 0f);
        Assert.True(far.X / Chunk.Size > StreamingConfig.LoadReadyRadiusChunks);
        Assert.True(far.X / Chunk.Size < StreamingConfig.ChunkRadius);
        WriteEntitiesFile(new EntitySaveData
        {
            Drops =
            [
                // A merged stack keeps its size across the restore and the next save
                new EntitySaveData.DropData { Item = rock, Position = [1f, High, 1f], Count = 4 },
                new EntitySaveData.DropData { Item = rock, Position = [far.X, far.Y, far.Z] }
            ]
        });

        var world = NewWorld(new ChunkSaveStore(_dir));
        var chunks = world.GetChunkManager();
        bool FarLoaded() => chunks.ChunkAt((int)far.X, (int)far.Y, (int)far.Z) != null;

        // The generation workers stream concurrently, so the far chunk's state is sampled on both
        // sides of the flipping Update: loaded before it means the flip must spawn the far drop,
        // still unloaded after it means the flip must have left it pending.
        var loadedBeforeFlip = false;
        var sw = Stopwatch.StartNew();
        var last = 0.0;
        while (!world.IsLoaded)
        {
            Assert.True(sw.Elapsed.TotalSeconds < LoadWallSeconds, "the world did not finish loading");
            loadedBeforeFlip = FarLoaded();
            var now = sw.Elapsed.TotalSeconds;
            world.Update(Math.Min(now - last, 0.1), null);
            last = now;
            Thread.Sleep(1);
        }

        var loadedAfterFlip = FarLoaded();
        if (loadedBeforeFlip)
            Assert.Equal(2, world.Drops.Count);
        else if (!loadedAfterFlip)
            Assert.Single(world.Drops); // the far chunk is not loaded, so its drop is still pending

        Assert.True(RunUntil(world, () => world.Drops.Count == 2, LoadWallSeconds),
            "the far drop never spawned once its chunk streamed in");
        // Horizontal only: the drop has had one frame of gravity since it spawned
        Assert.Contains(world.Drops, d => MathF.Abs(d.Position.X - far.X) < 0.5f && MathF.Abs(d.Position.Z - far.Z) < 0.5f);
        Assert.Contains(world.Drops, d => d.Count == 4);
        Assert.True(world.SaveAndDispose());
        Assert.Contains(ReadEntitiesFile()!.Drops!, d => d.Count == 4);
    }

    [Fact]
    public void AFlushBeforeTheRestoreKeepsThePendingEntities()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });
        WriteEntitiesFile(new EntitySaveData
        {
            Mobs = [new EntitySaveData.MobData { Type = "slime", Position = [3f, High, 3f], Health = 1 }],
            Drops = [new EntitySaveData.DropData { Item = SaveNames.NameOf(TerrainGenerator.RockBlock), Position = [1f, High, 1f] }]
        });

        // Torn down while still loading: nothing was spawned, and the save must still hold both
        var world = NewWorld(new ChunkSaveStore(_dir));
        Assert.Equal(WorldPhase.Loading, world.Phase);
        Assert.True(world.SaveAndDispose());

        var saved = ReadEntitiesFile();
        Assert.NotNull(saved);
        var mob = Assert.Single(saved!.Mobs!);
        Assert.Equal("slime", mob.Type);
        Assert.Equal([3f, High, 3f], mob.Position);
        var drop = Assert.Single(saved.Drops!);
        Assert.Equal([1f, High, 1f], drop.Position);
    }

    [Fact]
    public void AThrownQDropKeepsItsPickupGraceAcrossWorldSaveAndReopen()
    {
        WorldSeed.Apply(WorldSeed.Default);
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });

        var first = NewWorld(new ChunkSaveStore(_dir));
        World? second = null;
        Exception? primaryFailure = null;
        var firstClosed = false;
        var secondClosed = true;
        string? cleanupFailure = null;
        try
        {
            Assert.True(RunUntil(first, () => first.IsPlaying, LoadWallSeconds), "the first world did not finish loading");
            Assert.False(first.LoadTimedOut);

            EquipRock(first);
            Assert.True(first.ThrowSelected(false, first.Camera.Position, first.Camera.ViewDirection, first.Inventory));
            var thrown = Assert.Single(first.Drops);

            // Keep the actual local collector beyond the supported pickup radius while ordinary
            // gameplay updates the real Q-drop's age through the rest of its grace period.
            var away = first.Camera.Position + new Vector3(8f, 0f, 0f);
            first.Camera.TestTeleport(away, first.Camera.Yaw, first.Camera.Pitch);
            Assert.True(RunUntil(first, () => thrown.Age >= 0.8f, 5), "the thrown drop did not age while out of pickup range");
            Assert.InRange(thrown.Age, 0.4f, 2f);
            Assert.False(thrown.IsAttracted);

            // Save close to the drop, but do not update between teleport and ordinary teardown.
            // The target offset keeps the first restored pickup update in range but outside contact.
            var collectorEye = thrown.Position + Vector3.UnitZ * 2.5f + Vector3.UnitY * DropManager.CollectHeightOffset;
            first.Camera.TestTeleport(collectorEye, first.Camera.Yaw, first.Camera.Pitch);
            firstClosed = first.SaveAndDispose();
            Assert.True(firstClosed);

            var saved = Assert.Single(ReadEntitiesFile()!.Drops!);
            Assert.NotNull(saved.Age);
            Assert.InRange(saved.Age.Value, 0.4f, 2f);

            second = NewWorld(new ChunkSaveStore(_dir));
            Assert.True(RunUntil(second, () => second.IsPlaying && second.Drops.Count > 0, LoadWallSeconds),
                "the reopened world did not restore its nearby drop");
            Assert.False(second.LoadTimedOut);
            var restored = Assert.Single(second.Drops);
            second.Update(1f / 60f, null);
            Assert.True(restored.Age < 2f);
            Assert.False(restored.IsAttracted,
                $"a thrown drop with only {restored.Age:0.00}s of age should retain its original 2s pickup grace after reload");
        }
        catch (Exception ex)
        {
            primaryFailure = ex;
        }
        finally
        {
            try
            {
                if (first.Phase != WorldPhase.Disposed)
                    firstClosed = first.SaveAndDispose();
                if (second != null && second.Phase != WorldPhase.Disposed)
                    secondClosed = second.SaveAndDispose();
            }
            catch (Exception ex)
            {
                cleanupFailure = ex.ToString();
            }
            Console.WriteLine($"Q-drop lifecycle cleanup: first={firstClosed}, second={secondClosed}, error={cleanupFailure ?? "none"}");
        }

        if (primaryFailure != null)
            ExceptionDispatchInfo.Capture(primaryFailure).Throw();
        Assert.True(firstClosed && secondClosed, $"world cleanup failed: {cleanupFailure ?? "unknown failure"}");
    }

    [Fact]
    public void SavedMobsRestorePastTheNaturalCapButNeverPastTheHardCapAndTheSurplusStaysSaved()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });
        // More mobs than may ever be alive together, all inside the ready sphere, of both kinds
        var mobs = new List<EntitySaveData.MobData>();
        for (var i = 0; i < MobConfig.MobHardCap + 3; i++)
            mobs.Add(new EntitySaveData.MobData { Type = "slime", Position = [i % 16 * 0.5f, High, i / 16 * 0.5f] });
        mobs.Add(new EntitySaveData.MobData { Type = "goblin", Position = [0f, High, -2f] });
        WriteEntitiesFile(new EntitySaveData { Mobs = mobs });

        var world = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(world, () => world.IsLoaded, LoadWallSeconds), "the world did not finish loading");
        Assert.False(world.LoadTimedOut);

        // Read right after the flipping Update, before any manager could move or despawn a mob. A
        // restore is a forced spawn: the whole hard cap fills, well past the natural cap, and no more.
        Assert.Equal(world.Slimes.Count + world.Goblins.Count, world.Mobs.Count);
        Assert.Equal(MobConfig.MobHardCap, world.Mobs.Count);
        Assert.True(world.Mobs.Count > MobConfig.MobNaturalCap);
        Assert.True(world.Mobs.Count <= MobConfig.MobsMaxAlive);
        // The entries name no size, as a file saved before slimes had sizes: all the smallest
        Assert.All(world.Slimes, s => Assert.Equal(SlimeSize.Min, s.Size));

        // The live mobs plus the surplus still pending are all written back
        Assert.True(world.SaveAndDispose());
        var saved = ReadEntitiesFile();
        Assert.NotNull(saved);
        Assert.Equal(mobs.Count, saved!.Mobs!.Count);
    }

    [Fact]
    public void ASaveBeforeTheSpawnSettledKeepsNoPosition()
    {
        // No player file: the camera starts at the surface spawn, unsettled. Torn down with no
        // Update, so no mesh is ever applied through the null pools.
        var world = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(world.SaveAndDispose());

        var store = new ChunkSaveStore(_dir);
        var saved = PlayerSaveCodec.TryParse(store.ReadFile(PlayerSaveCodec.FileName));
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));
        Assert.NotNull(saved);
        Assert.Null(saved!.Position);
        // Everything but the pose is still written
        Assert.NotNull(saved.Creative);
        Assert.NotNull(saved.Flying);
    }

    [Fact]
    public void ACorruptPlayerFileIsPreservedWhenTheWorldWritesItsFallback()
    {
        WorldSeed.Apply(WorldSeed.Default);
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, PlayerSaveCodec.FileName);
        byte[] original = "{\"Position\":["u8.ToArray();
        File.WriteAllBytes(file, original);

        var world = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(world.SaveAndDispose());

        var backup = file + ".bad";
        Assert.True(File.Exists(backup), "a rejected player file should be archived before the fallback save");
        Assert.Equal(original, File.ReadAllBytes(backup));
        Assert.NotNull(PlayerSaveCodec.TryParse(File.ReadAllBytes(file)));
    }

    [Fact]
    public void ExhaustedLegacyLanternMigrationLeavesOriginalPlayerFileUntouched()
    {
        WorldSeed.Apply(WorldSeed.Default);
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, PlayerSaveCodec.FileName);
        var original = """{"Inventory":{"Tools":[{"InstanceId":2147483647,"Name":"block/lantern"}],"Blocks":[{"Name":"block/lantern","Count":1}]}}"""u8.ToArray();
        File.WriteAllBytes(file, original);
        var store = new ChunkSaveStore(_dir);
        World? opened = null;
        ChunkSaveStore? reopened = null;
        try
        {
            Assert.Throws<InvalidDataException>(() => opened = NewWorld(store));
            Assert.False(WorldSeed.WorldIsLive);
            // The failed constructor, not this test, must close the transferred store.
            reopened = new ChunkSaveStore(_dir);
            Assert.Equal(original, reopened.ReadFile(PlayerSaveCodec.FileName));
            Assert.False(File.Exists(file + ".bad"));
        }
        finally
        {
            if (opened != null) opened.SaveAndDispose();
            else if (reopened == null) store.Shutdown(TimeSpan.FromSeconds(10));
            reopened?.Shutdown(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public void UnknownEntityNamesAreDroppedWithoutFailingTheLoad()
    {
        WritePlayerFile(new PlayerSaveData { Position = [0f, High, 0f] });
        WriteEntitiesFile(new EntitySaveData
        {
            Mobs =
            [
                new EntitySaveData.MobData { Type = "dragon", Position = [1f, High, 1f] },
                new EntitySaveData.MobData { Type = "slime", Position = [2f, High, 2f] }
            ],
            Drops = [new EntitySaveData.DropData { Item = "item/unobtainium", Position = [1f, High, 1f] }]
        });

        var world = NewWorld(new ChunkSaveStore(_dir));
        Assert.True(RunUntil(world, () => world.IsLoaded, LoadWallSeconds), "the world did not finish loading");
        Assert.Single(world.Slimes);
        Assert.Empty(world.Goblins);
        Assert.Empty(world.Drops);
        Assert.True(world.SaveAndDispose());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MalformedEntityJsonIsArchivedBeforeWorldSave(bool serverMode)
    {
        WorldSeed.Apply(WorldSeed.Default);
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, EntitySaveCodec.FileName);
        var original = Encoding.UTF8.GetBytes("{\"Mobs\":[");
        File.WriteAllBytes(path, original);

        var world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir),
            serverMode: serverMode, spawn: new Vector3(0f, High, 0f));
        _worlds.Add(world);
        Assert.True(world.SaveAndDispose());

        var badPath = path + ".bad";
        var archived = File.Exists(badPath) ? File.ReadAllBytes(badPath) : null;
        var reopened = new ChunkSaveStore(_dir);
        var replacement = reopened.ReadFile(EntitySaveCodec.FileName);
        var replacementParses = EntitySaveCodec.TryParse(replacement) != null;
        var shutdown = reopened.Shutdown(TimeSpan.FromSeconds(10));
        var archiveMatches = archived != null && archived.SequenceEqual(original);

        Assert.True(shutdown, "the read-only verification store did not shut down");
        Assert.True(archiveMatches,
            $"serverMode={serverMode}; .bad exists={archived != null}; archived bytes match={archiveMatches}; replacement parses={replacementParses}");
        Assert.True(replacementParses, "the replacement entities.json did not parse after reopening the store");
    }
}
