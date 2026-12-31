using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Crumble;
using VoxelEngine.Quests;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.Interaction;

/// <summary>
/// Fells one tree nobody sees, on a thread of its own as the process starts, so the first real fell does not compile the
/// whole path on the main thread (about 100 ms in its frame, and the fall then ran its catch-up ticks in unoptimized code).
/// The tree stands in a private <see cref="ChunkManager"/> of a few chunks: no world, entity, particle, sound, save or
/// message is touched, no worldgen column is read (a world may be opened, with its seed, meanwhile), and the loot rolls draw
/// from this thread's own stream. What only runs against a live world is compiled without running it.
/// The thread keeps its normal priority: on a busy machine a lowered one is starved, and every garbage collection then waits
/// for it with the main thread stopped.
/// </summary>
public static class FellWarmUp
{
    // Longer than any fall takes to rest (SimulationConfig.TreeFellMaxSimSeconds and the breaks' extra time)
    private const int MaxTicks = 20 * 120;
    private const int GroundReach = 24;
    private const string SpeciesName = "oak";
    // A young tree with a few branches: every path of a fall at a tenth of a grown one's cost
    private const int GrowthSteps = 40;
    private const BindingFlags Declared =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    // What a break and a fell run against a live world
    private static readonly Type[] LiveOnly =
    [
        typeof(LeftClickAction), typeof(BlockEditor), typeof(BlockCrumbles), typeof(BlockPieces), typeof(FellRemesh),
        typeof(TopplingTree), typeof(FellPart), typeof(ChunkMeshScheduler), typeof(HeldMeshes), typeof(LeafParticleSystem),
        typeof(GroundDust), typeof(BlockDebrisSystem), typeof(FallingBlockManager), typeof(QuestLog)
    ];

    private static int _started;

    /// <summary>Starts the warm-up, once a process; later calls do nothing. Any thread, once the content is loaded.</summary>
    public static void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0) return;
        new Thread(Run) { IsBackground = true, Name = "FellWarmUp" }.Start();
    }

    private static void Run()
    {
        try
        {
            foreach (var type in LiveOnly) Compile(type);
            var cells = Grow();
            Fall(Fell(Plant(cells), cells));
        }
        catch (Exception e)
        {
            // Only the warm-up is lost: the first fell hitches as it would without it
            Log.WriteLine($"[fell] warm-up failed: {e}");
        }
    }

    // Compiles the methods of a type, its lambdas and nested types included, without running any
    private static void Compile(Type type)
    {
        if (type.ContainsGenericParameters) return;
        foreach (var method in type.GetMethods(Declared))
            if (!method.IsAbstract && !method.ContainsGenericParameters)
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
        foreach (var constructor in type.GetConstructors(Declared))
            RuntimeHelpers.PrepareMethod(constructor.MethodHandle);
        foreach (var nested in type.GetNestedTypes(Declared))
            Compile(nested);
    }

    private static List<TreeCell> Grow()
    {
        var species = TreeSpeciesRegistry.Require(SpeciesName);
        var space = new VirtualTreeSpace((_, _) => 0);
        var graph = TreeGrower.GrowSteps(species, 0, 1, 0, space, 0, GrowthSteps, applyFeatures: false);
        return TreeRasterizer.Rasterize(graph, species, space);
    }

    // Air around the tree, over a stone floor its root stands on
    private static ChunkManager Plant(List<TreeCell> cells)
    {
        var top = 0;
        foreach (var cell in cells) top = Math.Max(top, cell.Y);
        var chunks = new ChunkManager(null!);
        var reach = GroundReach + top;
        for (var cx = -reach >> Chunk.SizeShift; cx <= reach >> Chunk.SizeShift; cx++)
        for (var cz = -reach >> Chunk.SizeShift; cz <= reach >> Chunk.SizeShift; cz++)
        for (var cy = -1; cy <= (top + 2) >> Chunk.SizeShift; cy++)
        {
            var position = new Vector3(cx, cy, cz);
            chunks.Chunks[position] = new Chunk(null!, position, generateBlockData: false) { IsBlockDataReady = true };
        }

        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = -reach; x <= reach; x++)
        for (var z = -reach; z <= reach; z++)
        for (var y = -1; y <= 0; y++)
            Write(chunks, x, y, z, stone, 0);
        return chunks;
    }

    private static void Write(ChunkManager chunks, int x, int y, int z, ushort id, byte state) =>
        chunks.ChunkAt(x, y, z)?.SetBlockRaw(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask, id, state);

    // Stands the tree up and cuts it at its root, as BlockEditor.FellWood does
    private static TopplingTree Fell(ChunkManager chunks, List<TreeCell> cells)
    {
        foreach (var cell in cells)
            if (cell.Y > 0) Write(chunks, cell.X, cell.Y, cell.Z, cell.Block, cell.State);

        var root = Vector3.UnitY;
        chunks.TryGetCell(0, 1, 0, out var id, out var state);
        var felled = TopplingTree.Collect(chunks, root, id, state);
        foreach (var block in felled)
            chunks.ChunkAt((int)block.Cell.X, (int)block.Cell.Y, (int)block.Cell.Z)?.ClearBlockAt(block.Cell);
        return new TopplingTree(felled, root + new Vector3(0.5f, 0f, 0.5f), Vector3.UnitX, terrain: FellTerrain.Of(chunks));
    }

    private static void Fall(TopplingTree tree)
    {
        var victim = new object();
        var landed = new List<TopplingTree.FellBlock>();
        for (var tick = 0; tick < MaxTicks && !tree.IsDone; tick++)
        {
            tree.Update(FellBody.Step);
            tree.TryStrike(victim, new Vector3(3f, 1f, -0.5f), new Vector3(4f, 3f, 0.5f), out _);
            if (tree.TryTakeLanding()) tree.GatherLanded(landed);
        }
        DropManager.PilesWithin(tree.TakeDrops(), SimulationConfig.FellPileReachBlocks);
    }
}
