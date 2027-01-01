using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The sea's animals, driven headless in a flooded pool.</summary>
public sealed class SeaLifeTests
{
    public SeaLifeTests() => TestContent.EnsureLoaded();

    private static readonly WildlifeKind[] SeaKinds =
        Enum.GetValues<WildlifeKind>().Where(WildlifeSpecies.Swims).ToArray();

    [Fact]
    public void EverySeaKindHasItsOwnWireKindThatMapsBack()
    {
        foreach (var kind in SeaKinds)
        {
            var wire = NetEntity.KindOf(kind);
            Assert.True(NetEntity.TryGetWildlife(wire, out var back));
            Assert.Equal(kind, back);
            Assert.True(NetEntity.IsMob(wire));
            Assert.IsAssignableFrom<AquaticAnimal>(WildlifeSpecies.Create(EntityRegistry.Require(WildlifeSpecies.NameOf(kind)),
                Vector3.Zero));
        }
    }
}
