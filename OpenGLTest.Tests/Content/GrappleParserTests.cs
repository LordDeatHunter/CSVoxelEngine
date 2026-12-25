using System;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>A hook's <c>equip.grapple</c> data: required in the grapple slot, refused on any other piece, and kept in a
/// sane range; a strike names an effect and stays small; the shipped hooks load with a profile and fit only the grapple
/// slot, and their models load.</summary>
public sealed class GrappleParserTests
{
    public GrappleParserTests() => TestContent.EnsureLoaded();

    private static ItemDefinition.GrappleDefinition Hook(float? reach = 20f, float? reel = 12f) =>
        new() { Reach = reach, ReelSpeed = reel };

    [Fact]
    public void AHookInTheGrappleSlotKeepsItsReachAndReelSpeed()
    {
        var profile = GrappleParser.Parse(Hook(), GearSlot.Grapple, "items/test.json");
        Assert.Equal(new GrappleProfile(20f, 12f), profile);
    }

    [Fact]
    public void TheSlotAndTheGrappleDataMustAgree()
    {
        Assert.Throws<InvalidOperationException>(() => GrappleParser.Parse(null, GearSlot.Grapple, "items/test.json"));
        Assert.Throws<InvalidOperationException>(() => GrappleParser.Parse(Hook(), GearSlot.Accessory, "items/test.json"));
        Assert.Null(GrappleParser.Parse(null, GearSlot.Head, "items/test.json"));
    }

    [Theory]
    [InlineData(null, 12f)]
    [InlineData(0f, 12f)]
    [InlineData(float.NaN, 12f)]
    [InlineData(1000f, 12f)]
    [InlineData(20f, null)]
    [InlineData(20f, -1f)]
    [InlineData(20f, float.PositiveInfinity)]
    public void AMissingOrAbsurdNumberIsRefused(float? reach, float? reel) =>
        Assert.Throws<InvalidOperationException>(() => GrappleParser.Parse(Hook(reach, reel), GearSlot.Grapple, "items/test.json"));

    [Fact]
    public void AStrikeKeepsItsBlowAndIsRefusedWithoutAnEffectOrWithAnAbsurdNumber()
    {
        ItemDefinition.GrappleDefinition Striking(int? damage, string? effect, float? seconds)
        {
            var hook = Hook();
            hook.Strike = new() { Damage = damage, Effect = effect, Seconds = seconds };
            return hook;
        }

        Assert.Equal(new HookStrike(4, "poison", 3f),
            GrappleParser.Parse(Striking(4, "poison", 3f), GearSlot.Grapple, "items/test.json")!.Strike);
        foreach (var bad in new[]
                 {
                     Striking(null, "poison", 3f), Striking(0, "poison", 3f), Striking(5000, "poison", 3f),
                     Striking(4, null, 3f), Striking(4, "poison", null), Striking(4, "poison", -1f),
                 })
            Assert.Throws<InvalidOperationException>(() => GrappleParser.Parse(bad, GearSlot.Grapple, "items/test.json"));
    }

    [Fact]
    public void AModelThatIsNoFileIsRefused()
    {
        var hook = Hook();
        hook.RopeModel = "assets/models/item/no_such_rope.bbmodel";
        Assert.Throws<InvalidOperationException>(() => GrappleParser.Parse(hook, GearSlot.Grapple, "items/test.json"));
    }

    [Fact]
    public void TheShippedHookIsWornOnlyInTheGrappleSlot()
    {
        var hook = Assert.IsType<GearItem>(ItemRegistry.TryGet(ContentRegistry.RequireItem("grappling_hook").Id));
        Assert.Equal(GearSlot.Grapple, hook.Info.Slot);
        Assert.NotNull(hook.Info.Grapple);
    }

    [Fact]
    public void EveryShippedHooksAndRopesModelLoadsWithItsSkin()
    {
        var hooks = ItemRegistry.All.OfType<GearItem>().Select(item => item.Info.Grapple).OfType<GrappleProfile>().ToList();
        Assert.NotEmpty(hooks);
        foreach (var path in hooks.SelectMany(hook => new[] { hook.HookModel, hook.RopeModel }).Distinct())
            Assert.NotEmpty(HeldModel.Load(path).TexturePixels);
    }
}
