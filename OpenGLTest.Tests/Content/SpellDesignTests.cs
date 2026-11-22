using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Spells;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The rules a <see cref="SpellDesign"/> compiles by: how its stages link through payload triggers, the
/// stage limit, that nesting never makes a spell cheaper or safer, and the key list a staff slot stores.
/// </summary>
public class SpellDesignTests
{
    private static SpellPart Part(SpellPartKind kind, string name, string? onHit = null, float complexity = 1f) =>
        SpellPartLoader.Compile(kind, name, new SpellPartDefinition
        {
            CostShare = 0.1f, Complexity = complexity, Tags = ["basic"], OnHit = onHit,
            Radius = onHit == "burst" ? 2f : null,
        }, "test/" + name + ".json");

    private static readonly SpellPart Fire = Part(SpellPartKind.Element, "fire");
    private static readonly SpellPart Bolt = Part(SpellPartKind.Shape, "bolt");
    private static readonly SpellPart Burst = Part(SpellPartKind.Trigger, "burst", "burst");
    private static readonly SpellPart Payload = Part(SpellPartKind.Trigger, "payload", "payload");

    private static SpellDesign Design(params SpellPart[][] stages) => new(stages);

    private static SpellPart? Lookup(string key) =>
        new[] { Fire, Bolt, Burst, Payload }.FirstOrDefault(part => part.Key == key);

    [Fact]
    public void ASingleStageCompilesExactlyLikeItsRecipe()
    {
        SpellPart[] parts = [Fire, Bolt, Burst];

        Assert.Equal(new SpellRecipe(parts).Compile(), SpellDesign.Single(parts).Compile());
    }

    [Fact]
    public void AStageIsFollowedOnlyThroughAPayloadTrigger()
    {
        Assert.Equal(SpellVerdict.Valid, Design([Fire, Bolt, Payload], [Fire, Bolt]).Compile().Verdict);
        Assert.Equal(SpellVerdict.StageWithoutPayload, Design([Fire, Bolt], [Fire, Bolt]).Compile().Verdict);
        Assert.Equal(SpellVerdict.StageWithoutPayload, Design([Fire, Bolt, Burst], [Fire, Bolt]).Compile().Verdict);
        Assert.Equal(SpellVerdict.MissingPayloadStage, Design([Fire, Bolt, Payload]).Compile().Verdict);
        Assert.Equal(SpellVerdict.MissingPayloadStage,
            Design([Fire, Bolt, Payload], [Fire, Bolt, Payload]).Compile().Verdict);
    }

    [Fact]
    public void ABrokenStageGivesItsOwnVerdictWhereverItSits()
    {
        Assert.Equal(SpellVerdict.MissingShape, Design([Fire, Payload], [Fire, Bolt]).Compile().Verdict);
        Assert.Equal(SpellVerdict.MissingElement, Design([Fire, Bolt, Payload], [Bolt]).Compile().Verdict);
        Assert.Equal(SpellVerdict.MissingElement, new SpellDesign([]).Compile().Verdict);
    }

    [Fact]
    public void ADesignDeeperThanItsLimitIsRefused()
    {
        var stages = new List<SpellPart[]>();
        for (var depth = 1; depth <= SpellConfig.MaxStages + 1; depth++)
        {
            stages.Clear();
            for (var i = 0; i < depth; i++)
                stages.Add(i < depth - 1 ? [Fire, Bolt, Payload] : [Fire, Bolt]);
            var design = new SpellDesign(stages);

            for (var limit = 1; limit <= SpellConfig.MaxStages + 1; limit++)
            {
                var allowed = depth <= Math.Min(limit, SpellConfig.MaxStages);
                Assert.Equal(allowed ? SpellVerdict.Valid : SpellVerdict.TooManyStages,
                    design.Compile(maxStages: limit).Verdict);
            }
        }
    }

    [Fact]
    public void EveryPayloadStageCostsMoreThanTheSameStageCastAlone()
    {
        SpellPart[] carrier = [Fire, Bolt, Payload];
        SpellPart[] inner = [Fire, Bolt];
        var alone = SpellDesign.Single(inner).Compile();
        var one = Design(carrier).Compile();
        var two = Design(carrier, inner).Compile();
        var three = Design(carrier, carrier, inner).Compile();

        Assert.True(two.Cost - one.Cost > alone.Cost);
        Assert.True(three.Cost - two.Cost > two.Cost - one.Cost);
        Assert.True(two.Complexity > one.Complexity + alone.Complexity);
        Assert.True(three.FizzleChance >= two.FizzleChance);
    }

    [Fact]
    public void KeysRoundTripThroughParse()
    {
        var design = Design([Fire, Bolt, Payload], [Fire, Bolt, Burst]);

        var keys = design.Keys();
        Assert.True(SpellDesign.TryParse(keys, Lookup, out var parsed, out var missing));

        Assert.Null(missing);
        Assert.Equal(keys, parsed.Keys());
        Assert.Equal(design.Stages.Count, parsed.Stages.Count);
        Assert.Equal(design.Compile(), parsed.Compile());
        Assert.Equal(SpellDesign.Single([Fire, Bolt]).Keys(), new[] { Fire.Key, Bolt.Key });
    }

    [Fact]
    public void AnUnknownKeyIsNamed()
    {
        Assert.False(SpellDesign.TryParse([Fire.Key, "shape/nothing", Bolt.Key], Lookup, out _, out var missing));

        Assert.Equal("shape/nothing", missing);
    }
}
