using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures.Dungeons;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Dungeons;

/// <summary>
/// A player's dungeon marks (<see cref="DungeonDiscovery"/>, <see cref="DungeonMarks"/>): coming near a dungeon of a mapped
/// kind marks it once, at its way in; a player far off, or near a kind that names no map icon, marks nothing; and the
/// marks survive the save and the inventory snapshot.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DungeonDiscoveryTests
{
    public DungeonDiscoveryTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    private static DungeonSite NearestOf(DungeonSpec spec)
    {
        for (var r = 0; r < 16; r++)
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
            if (System.Math.Max(System.Math.Abs(cx), System.Math.Abs(cz)) == r && DungeonPlacement.SiteOf(spec, cx, cz) is { } site)
                return site;
        throw new Xunit.Sdk.XunitException($"no {spec.Name} found");
    }

    private static Vector3 Above(DungeonSite site) => new(site.CenterX + 0.5f, site.CeilingY + 20f, site.CenterZ + 0.5f);

    [Fact]
    public void ComingNearAMappedDungeonMarksItOnceAtItsWayIn()
    {
        var spec = DungeonRegistry.All.First(s => s.MapIcon != null);
        var site = NearestOf(spec);
        var marks = new DungeonMarks();

        var far = new Vector3(site.MaxX + WorldFeatureConfig.DungeonDiscoverRadiusBlocks + 40f, 0f, site.CenterZ);
        Assert.False(DungeonDiscovery.Discover(marks, far));
        Assert.Equal(0, marks.Count);

        Assert.True(DungeonDiscovery.Discover(marks, Above(site)));
        var (x, z) = site.WayIn;
        Assert.Equal(new DungeonMark(spec.Name, x, z), Assert.Single(marks.Items));
        var version = marks.Version;
        Assert.False(DungeonDiscovery.Discover(marks, Above(site)));
        Assert.Equal(version, marks.Version);
    }

    [Fact]
    public void ADungeonOfAKindWithNoMapIconIsNeverMarked()
    {
        var unmapped = DungeonRegistry.All.First(s => s.MapIcon == null);
        var marks = new DungeonMarks();
        DungeonDiscovery.Discover(marks, Above(NearestOf(unmapped)));
        Assert.DoesNotContain(marks.Items, m => m.Dungeon == unmapped.Name);
    }

    [Fact]
    public void TheMarksSurviveTheSaveAndTheInventorySnapshot()
    {
        var inventory = Inventory.Empty();
        inventory.DungeonMarks.Add(new DungeonMark("goblin_hideout", -215, -143));
        inventory.DungeonMarks.Add(new DungeonMark("goblin_hideout", 400, 12));

        var restored = Inventory.Empty();
        restored.Import(InventoryNetCodec.Decode(InventoryNetCodec.Encode(inventory.Export())));
        Assert.Equal(inventory.DungeonMarks.Items, restored.DungeonMarks.Items);
    }
}
