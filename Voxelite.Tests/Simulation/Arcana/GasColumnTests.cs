using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation.Arcana;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Arcana;

/// <summary>An alembic's glass (<see cref="GasColumn"/>).</summary>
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
}
