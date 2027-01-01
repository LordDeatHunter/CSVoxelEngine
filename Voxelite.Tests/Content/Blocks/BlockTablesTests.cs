using System;
using System.Linq;
using System.Reflection;
using VoxelEngine.Content.Blocks;
using Xunit;

namespace VoxelEngine.Tests.Content.Blocks;

public sealed class BlockTablesTests
{
    public BlockTablesTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryPerIdTableCoversEveryAssignedId()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var tables = typeof(BlockType).GetFields(flags)
            .Where(f => f.FieldType.IsArray)
            .Select(f => (f.Name, Table: (Array)f.GetValue(null)!))
            .Concat(typeof(BlockType).GetProperties(flags)
                .Where(p => p.PropertyType.IsArray)
                .Select(p => (p.Name, Table: (Array)p.GetValue(null)!)))
            .ToArray();

        // Two tables are indexed by atlas slice, not by id, and FightSealIds is a list of ids
        string[] notPerId = [nameof(BlockType.FringeLayers), nameof(BlockType.SpreadLayers), nameof(BlockType.FightSealIds)];
        tables = tables.Where(t => !notPerId.Any(n => t.Name == n || t.Name == $"<{n}>k__BackingField")).ToArray();

        Assert.Contains(tables, t => t.Name == nameof(BlockType.ById));
        Assert.Equal(1 + ContentRegistry.BlockIds.Count + ContentRegistry.ItemIds.Count, BlockTables.IdCount);
        Assert.All(tables, t => Assert.True(t.Table.Length == BlockTables.IdCount,
            $"{t.Name} holds {t.Table.Length} entries for {BlockTables.IdCount} ids"));
    }
}
