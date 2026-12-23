using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation.Arcana;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Arcana;

/// <summary>
/// An alembic's glass (<see cref="GasColumn"/>): gas lies in layers in the order it came, never past the glass's capacity,
/// is drawn from its highest layer of a kind, and a stir fuses neighbors and cancels opposites by the ring rule on an
/// open row, unit for unit, a gas between two reactions torn and left alone.
/// </summary>
public sealed class GasColumnTests
{
    public GasColumnTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    // Two base aspects that fuse and are not opposites, the fusion read from the data
    private static (ArcanaOrb A, ArcanaOrb B, ArcanaAspect Fusion) FusingPair()
    {
        foreach (var fused in Catalog.All.Where(a => a.IsFused))
        {
            var (a, b) = fused.Parents!.Value;
            if (a.Opposite != b) return (new ArcanaOrb(a, 1), new ArcanaOrb(b, 1), fused);
        }
        throw new Xunit.Sdk.XunitException("the catalog holds no fusion");
    }

    private static ArcanaOrb WithOpposite(out ArcanaOrb opposite)
    {
        var aspect = Catalog.All.First(a => !a.IsFused && a.Opposite != null);
        opposite = new ArcanaOrb(aspect.Opposite!, 1);
        return new ArcanaOrb(aspect, 1);
    }

    [Fact]
    public void GasLiesInLayersInTheOrderItCameAndMergesOnlyWithTheSameTopLayer()
    {
        var (a, b, _) = FusingPair();
        var glass = new GasColumn(100);

        Assert.True(glass.Add(a, 10));
        Assert.True(glass.Add(a, 5));
        Assert.True(glass.Add(b, 7));
        Assert.True(glass.Add(a, 3));

        Assert.Equal([a, b, a], glass.Layers.Select(l => l.Gas));
        Assert.Equal([15, 7, 3], glass.Layers.Select(l => l.Amount));
        Assert.Equal(25, glass.Total);
        Assert.Equal(18, glass.AmountOf(a));
    }

    [Fact]
    public void GasPastTheGlasssRoomIsRefusedWholeAndNothingChanges()
    {
        var (a, b, _) = FusingPair();
        var glass = new GasColumn(20);
        Assert.True(glass.Add(a, 15));

        Assert.False(glass.Add(b, glass.Room + 1));

        Assert.Equal(15, glass.Total);
        Assert.Single(glass.Layers);
        Assert.True(glass.Add(b, glass.Room));
        Assert.Equal(0, glass.Room);
    }

    [Fact]
    public void TakingDrawsTheHighestLayerOfThatGasFirstAndTheLayersAroundAGoneOneMerge()
    {
        var (a, b, _) = FusingPair();
        var glass = new GasColumn(100);
        glass.Add(a, 10);
        glass.Add(b, 4);
        glass.Add(a, 6);

        Assert.Equal(6, glass.Take(a, 6));
        Assert.Equal([a, b], glass.Layers.Select(l => l.Gas));
        Assert.Equal(10, glass.AmountOf(a));

        // Emptying the middle layer lets the same gas above and below it lie together
        glass.Add(a, 2);
        Assert.Equal(4, glass.Take(b, 50));
        Assert.Single(glass.Layers);
        Assert.Equal(12, glass.Total);
    }

    [Fact]
    public void AStirFusesNeighborsUnitForUnitAndLaysTheFusionBetweenTheirRests()
    {
        var (a, b, fusion) = FusingPair();
        var glass = new GasColumn(100);
        glass.Add(a, 10);
        glass.Add(b, 4);

        var outcome = glass.Stir(Catalog);

        Assert.Equal(4, outcome.Fused);
        Assert.Equal(0, outcome.Destroyed);
        Assert.Equal([a.Aspect, fusion], glass.Layers.Select(l => l.Gas.Aspect));
        Assert.Equal([6, 4], glass.Layers.Select(l => l.Amount));
        // Two parent units make one fused unit: the glass holds less gas, never more
        Assert.Equal(10, glass.Total);
    }

    [Fact]
    public void AStirCancelsOppositesUnitForUnit()
    {
        var a = WithOpposite(out var opposite);
        var glass = new GasColumn(100);
        glass.Add(a, 9);
        glass.Add(opposite, 4);

        var outcome = glass.Stir(Catalog);

        Assert.Equal(8, outcome.Destroyed);
        Assert.Equal([a], glass.Layers.Select(l => l.Gas));
        Assert.Equal(5, glass.Total);
    }

    [Fact]
    public void AGasBetweenTwoReactionsIsTornAndAStirOfItChangesNothing()
    {
        var (a, b, _) = FusingPair();
        var glass = new GasColumn(100);
        glass.Add(a, 5);
        glass.Add(b, 5);
        glass.Add(a, 5);
        var before = glass.Layers.ToList();

        Assert.False(glass.Stir(Catalog).Reacted);

        Assert.Equal(before, glass.Layers);
    }
}
