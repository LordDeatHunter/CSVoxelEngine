using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Audio;

/// <summary>The sounds content and code name: every one of them is a group with clips on disk, a block's place and
/// break groups follow its hit group unless it names its own, and a player's health drop picks the hurt or the death.</summary>
public sealed class ContentSoundsTests
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _groups;

    public ContentSoundsTests()
    {
        TestContent.EnsureLoaded();
        _groups = SfxLibrary.Scan(Path.Combine(TestContent.FindAssetsRoot(), "sfx"));
    }

    [Fact]
    public void EveryGroupTheCodeNamesHasClips()
    {
        var named = new[] { typeof(SfxLibrary), typeof(ItemUseSounds) }
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToArray();

        Assert.NotEmpty(named);
        Assert.All(named, group => Assert.Contains(group, _groups.Keys));
    }

    [Fact]
    public void EveryBlockPlacesAndBreaksWithALoadedGroup()
    {
        Assert.All(BlockType.Types.Values, type =>
        {
            Assert.Contains(type.PlaceSfx, _groups.Keys);
            Assert.Contains(type.BreakSfx, _groups.Keys);
        });
    }

    [Fact]
    public void EveryHitGroupABlockUsesHasItsMaterialsPlaceAndBreakGroups()
    {
        // The default a block gets without a placeSfx/breakSfx of its own must exist for whatever hit group it names
        Assert.All(BlockType.Types.Values.Select(type => type.Sfx).Distinct(), hit =>
        {
            Assert.Contains(BlockSounds.PlaceGroupFor(hit), _groups.Keys);
            Assert.Contains(BlockSounds.BreakGroupFor(hit), _groups.Keys);
        });
    }

    [Fact]
    public void ABlocksOwnEditGroupWinsAndAnUnknownOrUnsetOneFallsBackToItsMaterials()
    {
        var fallback = BlockSounds.PlaceGroupFor(SfxLibrary.StoneGroup);
        var own = BlockSounds.BreakGroupFor(SfxLibrary.WoodGroup);

        Assert.Equal(own, BlockLoader.ResolveEditSfx("test.json", "placeSfx", own, fallback));
        Assert.Equal(fallback, BlockLoader.ResolveEditSfx("test.json", "placeSfx", null, fallback));
        Assert.Equal(fallback, BlockLoader.ResolveEditSfx("test.json", "placeSfx", "  ", fallback));
        Assert.Equal(fallback, BlockLoader.ResolveEditSfx("test.json", "placeSfx", "not_a_group", fallback));
    }

    [Fact]
    public void EveryMobSoundIsALoadedGroupOrSilence()
    {
        var named = EntityRegistry.ByName.Values
            .SelectMany(type => new[] { type.HitSfx, type.DeathSfx })
            .Where(group => group != null);

        Assert.All(named, group => Assert.Contains(group, _groups.Keys));
    }

    [Fact]
    public void EveryItemUseSoundIsALoadedGroupOrSilence()
    {
        var named = ItemRegistry.All.Select(item => item.UseSfx).Where(group => group != null);

        Assert.All(named, group => Assert.Contains(group, _groups.Keys));
    }

    [Fact]
    public void AHealthDropSoundsHurtADropToNothingSoundsDeathAndNoDropIsSilent()
    {
        Assert.Equal(SfxLibrary.PlayerHurtGroup, SfxLibrary.PlayerDamageGroup(before: 10, after: 4));
        Assert.Equal(SfxLibrary.PlayerDeathGroup, SfxLibrary.PlayerDamageGroup(before: 10, after: 0));
        Assert.Null(SfxLibrary.PlayerDamageGroup(before: 10, after: 10));
        Assert.Null(SfxLibrary.PlayerDamageGroup(before: 4, after: 10));
        // A body already down stays silent however long it lies there
        Assert.Null(SfxLibrary.PlayerDamageGroup(before: 0, after: 0));
    }
}
