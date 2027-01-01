using System;
using System.Linq;
using Xunit;

namespace VoxelEngine.Tests.Core;

/// <summary>
/// <c>tools/test.py</c> runs the "Worldgen seed" collection in its own test process, selected by the
/// <c>Isolation=Seed</c> trait, so the seed swaps never share a process with the parallel collections.
/// A class that joins the collection without the trait would land in the parallel process instead,
/// where its swap is still serialized by xUnit but costs that process its parallel tail; a class with the
/// trait outside the collection would swap the seed under the seed process's other classes.
/// </summary>
public class TestIsolationTraitTests
{
    [Fact]
    public void EverySeedCollectionClassCarriesTheSeedIsolationTraitAndNoOtherClassDoes()
    {
        var mismatched = typeof(TestIsolationTraitTests).Assembly.GetTypes()
            .Where(t => InSeedCollection(t) != HasSeedTrait(t))
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(mismatched);
    }

    private static bool InSeedCollection(Type type) =>
        type.GetCustomAttributesData().Any(d =>
            d.AttributeType == typeof(CollectionAttribute)
            && (string)d.ConstructorArguments[0].Value == "Worldgen seed");

    private static bool HasSeedTrait(Type type) =>
        type.GetCustomAttributesData().Any(d =>
            d.AttributeType == typeof(TraitAttribute)
            && (string)d.ConstructorArguments[0].Value == "Isolation"
            && (string)d.ConstructorArguments[1].Value == "Seed");
}
