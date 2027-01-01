using System.Collections.Generic;
using System.Linq;
using VoxelEngine.UI.Crafting;
using VoxelEngine.UI.Steps;
using Xunit;

namespace VoxelEngine.Tests.UI.Steps;

/// <summary>
/// The steps to an item end for everything that can be crafted, whatever is held or flipped: each thing is made once, after
/// all it takes, the item last and never as a part of itself; and holding what a late step gives puts the ones before it
/// behind the player.
/// </summary>
public sealed class StepResolverTests
{
    private static readonly Dictionary<int, StepWay> NoFlips = new();

    public StepResolverTests() => TestContent.EnsureLoaded();

    private static IEnumerable<ushort> Craftable() => ContentRegistry.CraftingRecipes.Select(r => r.ResultId).Distinct();

    private static StepPlan Resolve(ushort id, System.Func<int, int>? stock = null, Dictionary<int, StepWay>? flips = null) =>
        StepResolver.Resolve(id, stock ?? (_ => 0), flips ?? NoFlips, new CraftChoices());

    private static void AssertInOrder(StepPlan plan)
    {
        var name = StepWay.NameOf(plan.ItemId);
        var given = new HashSet<int>();
        foreach (var row in plan.Rows)
        {
            Assert.All(row.Parts, part => Assert.True(given.Contains(part.Node), $"{name}: {row.Title} before {StepWay.NameOf(part.Node)}"));
            Assert.True(given.Add(row.Node), $"{name}: {row.Title} twice");
        }
        Assert.Equal(plan.ItemId, plan.Rows[^1].Node);
        Assert.False(plan.Rows[^1].Done);
        Assert.True(plan.Rows[^1].Parts.Count > 0, $"{name}: made of nothing, {plan.Rows[^1].Line}");
    }

    [Fact]
    public void EveryCraftableItemHasStepsThatEndAndNeverNeedTheItem()
    {
        foreach (var id in Craftable())
        {
            AssertInOrder(Resolve(id));
            // Holding one of everything tempts the walk into every loop there is
            AssertInOrder(Resolve(id, _ => 1));
            AssertInOrder(Resolve(id, _ => 1000));
        }
    }

    [Fact]
    public void EveryWayAStepOffersLeadsToTheItemAndIsRemembered()
    {
        foreach (var id in Craftable().Where((_, i) => i % 9 == 0))
            foreach (var row in Resolve(id).Rows)
                foreach (var way in row.Ways)
                {
                    var flips = new Dictionary<int, StepWay> { [row.Node] = way };
                    var plan = Resolve(id, flips: flips);
                    AssertInOrder(plan);
                    Assert.Same(way, plan.Rows.Single(r => r.Node == row.Node).Way);
                    // A flip made for one item may be a loop for what it goes through
                    foreach (var part in way.Inputs.SelectMany(i => i.Nodes).Where(n => !StepWay.IsMolten(n)).Select(n => (ushort)n)
                                 .Intersect(Craftable()).Take(2))
                        AssertInOrder(Resolve(part, flips: flips));
                }
    }

    [Fact]
    public void HoldingAPartPutsTheStepsToItBehindThePlayer()
    {
        var pickaxe = ContentRegistry.RequireItem("bronze_pickaxe").Id;
        var head = ContentRegistry.RequireItem("bronze_pickaxe_head").Id;
        var bare = Resolve(pickaxe);
        var plan = Resolve(pickaxe, node => node == head ? 1 : 0);
        Assert.Equal(bare.Rows.Select(r => r.Node), plan.Rows.Select(r => r.Node));

        var behind = new HashSet<int> { head };
        foreach (var row in plan.Rows.Reverse().Where(r => behind.Contains(r.Node))) behind.UnionWith(row.Parts.Select(p => p.Node));
        Assert.True(behind.Count > 3);
        Assert.All(plan.Rows, row => Assert.Equal(behind.Contains(row.Node), row.Done));
    }
}
