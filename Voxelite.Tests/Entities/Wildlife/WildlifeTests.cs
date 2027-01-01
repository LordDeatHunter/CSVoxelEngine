using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The animals of the wild, driven headless.</summary>
public sealed class WildlifeTests
{
    private readonly ITestOutputHelper _output;

    public WildlifeTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    private static IEnumerable<EntityType> AnimalTypes() => WildlifeSpecies.Names.Select(EntityRegistry.Require);

    private static WildlifeManager NewManager(MobCaps? caps = null) => new(AnimalTypes(), caps);

    [Fact]
    public void AnimalsFillTheirOwnBudgetBesideTheHostileCap()
    {
        var caps = new MobCaps();
        var wildlife = NewManager(caps);
        Assert.True(wildlife.IsWildlife);

        // A wild full of animals leaves the hostile natural cap untouched
        for (var i = 0; i < caps.WildlifeCap; i++)
            Assert.NotNull(wildlife.Spawn(Deer.EntityName, new Vector3(i, 100f, 0f), spawnIn: false));
        Assert.False(caps.AllowsWildlifeSpawn);
        Assert.True(caps.AllowsNaturalSpawn);
        Assert.Equal(1f, caps.WildlifeSpawnHaste, 1e-5f);
        Assert.True(caps.SpawnHaste > 1f);

        // ... and a world full of hostiles leaves the animals theirs; both count toward the one hard cap
        var roomy = new MobCaps();
        var animals = NewManager(roomy);
        var hostile = new SlimeManager(EntityRegistry.Require("slime"), roomy);
        for (var i = 0; i < roomy.NaturalCap; i++)
            Assert.NotNull(hostile.Spawn(new Vector3(i, 100f, 0f)));
        Assert.False(roomy.AllowsNaturalSpawn);
        Assert.True(roomy.AllowsWildlifeSpawn);
        Assert.Equal(roomy.NaturalCap, roomy.Living);
        Assert.NotNull(animals.Spawn(Boar.EntityName, new Vector3(0f, 100f, 5f), spawnIn: false));
        Assert.Equal(roomy.NaturalCap + 1, roomy.Living);
    }

    [Fact]
    public void EachSpeciesHasItsOwnNetworkKindAndNothingElseReadsAsOne()
    {
        var kinds = new HashSet<NetEntityKind>();
        foreach (var name in WildlifeSpecies.Names)
        {
            var species = WildlifeSpecies.KindOf(name)!.Value;
            var kind = NetEntity.KindOf(species);
            Assert.True(kinds.Add(kind));
            Assert.True(NetEntity.IsMob(kind));
            Assert.True(NetEntity.TryGetWildlife(kind, out var back));
            Assert.Equal(species, back);
        }

        foreach (var kind in System.Enum.GetValues<NetEntityKind>())
            if (!kinds.Contains(kind)) Assert.False(NetEntity.TryGetWildlife(kind, out _), $"{kind} read as a wild animal");
    }
}
