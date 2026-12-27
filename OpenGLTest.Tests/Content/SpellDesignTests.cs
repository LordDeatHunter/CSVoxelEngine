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
}
