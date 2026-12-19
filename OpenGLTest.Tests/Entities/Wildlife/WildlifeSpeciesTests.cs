using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The species table's invariants: one row per kind in the kinds' order, each building an animal of its own
/// kind and size, and each its own kind on the wire.</summary>
public sealed class WildlifeSpeciesTests
{
    public WildlifeSpeciesTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryKindHasItsOwnRowThatBuildsAnAnimalOfThatKind()
    {
        var kinds = Enum.GetValues<WildlifeKind>();
        Assert.Equal(kinds.Length, WildlifeSpecies.Names.Length);
        Assert.Equal(kinds.Length, WildlifeSpecies.Names.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var kind in kinds)
        {
            var name = WildlifeSpecies.NameOf(kind);
            Assert.Equal(kind, WildlifeSpecies.KindOf(name));

            var animal = WildlifeSpecies.Create(EntityRegistry.Require(name), new Vector3(8.5f, 4f, 8.5f), spawnIn: false);
            Assert.NotNull(animal);
            Assert.Equal(kind, animal.Kind);
            // The table's size is the body the animal really has, which a spawn places by
            Assert.Equal(WildlifeSpecies.HeightOf(name), animal.BodyHalfHeight * 2f, 3);
            Assert.True(WildlifeSpecies.HalfExtentOf(name) > 0f);
            Assert.Equal(WildlifeSpecies.Flies(kind) || WildlifeSpecies.Swims(kind), animal.Flies);

            Assert.True(NetEntity.TryGetWildlife(NetEntity.KindOf(kind), out var back), $"{kind} has no wire kind");
            Assert.Equal(kind, back);
            Assert.True(Enum.IsDefined(NetEntity.KindOf(kind)), $"{kind} is not named in NetEntityKind");

            // No other entry kind shares the number, or a client would build the wrong thing from it
            var sharing = Enum.GetNames<NetEntityKind>().Where(n => Enum.Parse<NetEntityKind>(n) == NetEntity.KindOf(kind)).ToArray();
            Assert.True(sharing.SequenceEqual([kind.ToString()]),
                $"{kind}'s wire kind {(int)NetEntity.KindOf(kind)} is named {string.Join(", ", sharing)}");
        }
    }

    [Fact]
    public void EverySpeciesHasAGroupAndOnlyACritterKeepsHoursOrIsSquashed()
    {
        foreach (var kind in Enum.GetValues<WildlifeKind>())
        {
            var (min, max) = WildlifeSpecies.GroupOf(kind);
            Assert.True(min >= 1 && max >= min);
            if (WildlifeSpecies.IsCritter(kind)) continue;
            Assert.Equal(CritterHours.Any, WildlifeSpecies.HoursOf(kind));
            Assert.False(WildlifeSpecies.IsSquashable(kind));
        }
    }
}
