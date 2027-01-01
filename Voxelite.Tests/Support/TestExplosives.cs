using System;
using System.Numerics;
using System.Reflection;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// An explosive block and a charge for the tests. No block of the game is explosive now (<see cref="BlockType.Explosive"/>),
/// so plaster, which no other test names, stands in for one: its registry entry is replaced by a copy that carries what the
/// flag parses to.
/// </summary>
internal static class TestExplosives
{
    /// <summary>What <see cref="Block"/> and <see cref="Blast"/> go off with.</summary>
    internal static ExplosiveProfile Charge { get; } = ExplosiveParser.ParseBlock(
        new BlockDefinition { Explosive = new ExplosiveDefinition { Radius = 4f, Damage = 70, Fuse = 1f } }, "test")!;

    private static readonly Lazy<ushort> LazyBlock = new(() =>
    {
        TestContent.EnsureLoaded();
        var plain = ContentRegistry.RequireBlock("white_plaster");
        var copy = (BlockType)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(plain, null)!;
        typeof(BlockType).GetProperty(nameof(BlockType.Explosive))!.SetValue(copy, Charge);
        BlockType.ById[plain.Id] = copy;
        return plain.Id;
    });

    /// <summary>The explosive block.</summary>
    internal static ushort Block => LazyBlock.Value;

    /// <summary>Sets a charge off in <paramref name="cell"/> at once.</summary>
    internal static void Blast(Vector3 cell, ChunkManager chunks, DropManager drops)
    {
        var explosions = new ExplosionManager(new Random(1));
        explosions.Prime(cell, ContentRegistry.RequireBlock("stone").Id, 0f, Charge);
        explosions.Update(1e-4f, chunks, drops, new FluidManager(), new FallingBlockManager());
        Xunit.Assert.Single(explosions.Blasts);
    }
}
