using System.IO;
using VoxelEngine.Content.Models;
using Xunit;

namespace VoxelEngine.Tests.Content.Models;

/// <summary>Every Blockbench model that ships can be read: most are loaded as the game starts, so one that cannot keeps it
/// from opening at all, and nothing headless would notice.</summary>
public sealed class ShippedBbmodelTests
{
    [Fact]
    public void EveryShippedBbmodelLoads()
    {
        foreach (var path in Directory.EnumerateFiles("assets/models", "*.bbmodel", SearchOption.AllDirectories))
            Assert.Null(Record.Exception(() => BbmodelLoader.Load(path, [])));
    }
}
