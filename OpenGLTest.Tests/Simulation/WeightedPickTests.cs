using System.Linq;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>The weighted roll the spawn rule tables share: each rule as likely as its weight, a weightless one never.</summary>
public sealed class WeightedPickTests
{
    private readonly record struct Rule(int Id, float Weight);

    private static readonly Rule[] Rules = [new(0, 1f), new(1, 0f), new(2, 3f)];

    [Fact]
    public void ARuleIsPickedAsOftenAsItsWeightAndAWeightlessOneNever()
    {
        const int Rolls = 400;
        var picks = Enumerable.Range(0, Rolls)
            .Select(i => WeightedPick.Of(Rules, i / (float)Rolls, rule => rule.Weight)!.Value.Id).ToArray();

        Assert.DoesNotContain(1, picks);
        var share = Rules[2].Weight / Rules.Sum(rule => rule.Weight);
        Assert.Equal(share, picks.Count(id => id == 2) / (float)Rolls, 2);
    }

    [Fact]
    public void NothingIsPickedWhenNoRuleWeighsAnything()
    {
        Assert.Null(WeightedPick.Of(Rules, 0.5f, _ => 0f));
        Assert.Null(WeightedPick.Of(System.Array.Empty<Rule>(), 0.5f, rule => rule.Weight));
    }
}
