using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.WorldGen.Caves;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Chests;

/// <summary>Cave chests (CB-4).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveChestTests
{
    public CaveChestTests() => TestContent.EnsureLoaded();

    private static ushort Chest => ContentRegistry.RequireBlock("ruin_chest_underground").Id;
    private static ChestProfile Profile => BlockType.ById[Chest]!.Chest!;

    private static string Describe(ChestState c) => string.Join(",", Enumerable.Range(0, c.SlotCount)
        .Select(i => c[i]).Where(s => !s.IsEmpty).Select(s => $"{s.Id}x{s.Count}:{s.Instance?.ResolvedName}"));

    [Fact]
    public void OpeningAndBreakingUnopenedRollTheSameBiomeTable()
    {
        var crystal = (byte)(ChestStates.Generated((int)CaveBiome.Crystal) | 1);
        var plain = (byte)(ChestStates.Generated((int)CaveBiome.Plain) | 1);

        Assert.Equal(Describe(ChestLoot.Materialize(Profile, crystal, 3, -80, 7, 4)),
            Describe(ChestLoot.Materialize(Profile, crystal, 3, -80, 7, 4)));
        Assert.Contains(Enumerable.Range(0, 8), x =>
            Describe(ChestLoot.Materialize(Profile, crystal, x, -80, 7, 4))
            != Describe(ChestLoot.Materialize(Profile, plain, x, -80, 7, 4)));

        var (manager, center) = MeshTestWorld.WalledArea(Vector3.Zero);
        center.SetBlockRaw(4, 4, 4, Chest, crystal);
        var chest = new ChestManager().Open(manager, 4, 4, 4)!;
        var shown = Enumerable.Range(0, chest.SlotCount).Select(i => chest[i]).Where(s => !s.IsEmpty)
            .SelectMany(s => Enumerable.Repeat(s.Id, s.Count)).OrderBy(i => i).ToList();
        Assert.NotEmpty(shown);

        var drops = new DropManager();
        new ChestManager().NotifyBlockRemoved(4, 4, 4, Profile, crystal, drops);
        Assert.Equal(shown, drops.Drops.ItemIds().OrderBy(i => i).ToList());
    }
}
