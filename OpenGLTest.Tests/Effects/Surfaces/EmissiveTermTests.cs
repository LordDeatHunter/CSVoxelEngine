using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Entities;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Effects.Surfaces;

/// <summary>
/// Emissive textures: the shader term (<see cref="EmissiveTerm"/>), the block <c>emissive</c> schema and
/// the per-tile table it lands in (<see cref="TileMaterials"/>), and the masks' upkeep.
/// </summary>
public sealed class EmissiveTermTests
{
    public EmissiveTermTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AMaskedOutTexelOrAZeroStrengthEmitsNothing()
    {
        var texel = new Vector3(0.9f, 0.6f, 0.2f);
        Assert.Equal(Vector3.Zero, EmissiveTerm.Emit(texel, 0f, 2f));
        Assert.Equal(Vector3.Zero, EmissiveTerm.Emit(texel, 1f, 0f));
    }

    [Fact]
    public void TheGlowScalesWithStrengthAndMaskAndKeepsTheTexelsHue()
    {
        var texel = new Vector3(0.9f, 0.6f, 0.2f);
        var one = EmissiveTerm.Emit(texel, 1f, 1f);
        Assert.Equal(one * 2f, EmissiveTerm.Emit(texel, 1f, 2f));
        Assert.Equal(one * 0.5f, EmissiveTerm.Emit(texel, 0.5f, 1f));
        Assert.Equal(texel.X / texel.Y, one.X / one.Y, 4);
    }

    [Fact]
    public void FogTakesItsShareOfTheGlowAndAllOfItWhenFull()
    {
        var emitted = new Vector3(2f, 1f, 0.5f);
        Assert.Equal(emitted, EmissiveTerm.Glow(emitted, 0f));
        Assert.Equal(Vector3.Zero, EmissiveTerm.Glow(emitted, 1f));
        Assert.True(EmissiveTerm.Glow(emitted, 0.3f).X > EmissiveTerm.Glow(emitted, 0.6f).X);
    }

    [Fact]
    public void AWaystoneGlowsOnlyOnItsRunesNeverItsStone()
    {
        foreach (var name in new[] { "waystone_surface", "waystone_hell", "waystone_sky" })
        {
            var type = ContentRegistry.RequireBlock(name);
            var lit = type.WornTiles().Distinct().Where(t => TileMaterials.Of(t).IsEmissive).ToArray();
            var dark = type.WornTiles().Distinct().Where(t => !TileMaterials.Of(t).IsEmissive).ToArray();
            Assert.NotEmpty(lit);
            Assert.NotEmpty(dark);
            Assert.All(lit, t => Assert.Contains("runes", TextureAtlas.TileNames[t]));
        }
    }

    [Fact]
    public void ABlockThatDeclaresNoEmissiveLeavesItsTilesDark()
    {
        foreach (var name in new[] { "stone", "dirt", "sand", "snow" })
            Assert.All(ContentRegistry.RequireBlock(name).WornTiles(), t => Assert.False(TileMaterials.Of(t).IsEmissive));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("9")]
    [InlineData("\"bright\"")]
    [InlineData("{\"tiles\": [\"torch\"]}")]
    [InlineData("{\"strength\": 1, \"tiles\": []}")]
    [InlineData("{\"strength\": 1, \"glow\": 2}")]
    public void AnEmissiveOutsideTheSchemaFailsTheLoad(string json)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Throws<System.InvalidOperationException>(() => BlockSchemaParser.ParseEmissive(doc.RootElement, "test.json"));
    }

    [Fact]
    public void ABareStrengthLightsEveryTileAndAnObjectNamesItsTiles()
    {
        using var bare = JsonDocument.Parse("1.5");
        Assert.Equal(new BlockEmissive(1.5f, null), BlockSchemaParser.ParseEmissive(bare.RootElement, "test.json"));
        using var named = JsonDocument.Parse("{\"strength\": 2, \"tiles\": [\"a\", \"b\"]}");
        var parsed = BlockSchemaParser.ParseEmissive(named.RootElement, "test.json")!;
        Assert.Equal(2f, parsed.Strength);
        Assert.Equal(["a", "b"], parsed.Tiles);
    }

    /// <summary>A mask only matters on a tile some block's emissive lights; any other is dead art, and
    /// one of the wrong size would throw at startup.</summary>
    [Fact]
    public void EveryBlockMaskBelongsToAnEmissiveTileOfTheTileSize()
    {
        var folder = Path.Combine(TestContent.FindAssetsRoot(), "textures", "blocks_emissive");
        foreach (var path in Directory.GetFiles(folder, "*.png"))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            Assert.True(TileMaterials.Of(TextureAtlas.TileOf(name)).IsEmissive, $"mask '{name}' is on a tile that does not glow");
            using var stream = File.OpenRead(path);
            var info = StbImageSharp.ImageInfo.FromStream(stream)!.Value;
            Assert.Equal((TextureAtlas.TileWidth, TextureAtlas.TileHeight), (info.Width, info.Height));
        }
    }

    /// <summary>An item mask is laid out like its sprite and only read for a glowing item.</summary>
    [Fact]
    public void EveryItemMaskBelongsToAGlowingItemAndMatchesItsSprite()
    {
        var folder = Path.Combine(TestContent.FindAssetsRoot(), "textures", "items_emissive");
        foreach (var path in Directory.GetFiles(folder, "*.png"))
        {
            var file = Path.GetFileName(path);
            var owners = ItemRegistry.All.Where(i => Path.GetFileName(i.TexturePath) == file).ToArray();
            Assert.NotEmpty(owners);
            Assert.All(owners, item =>
            {
                Assert.True(item.Emissive > 0f, $"mask '{file}' is on item '{item.Name}', which does not glow");
                Assert.Equal(Path.GetFullPath(path), Path.GetFullPath(item.EmissiveMaskPath!));
            });
            Assert.Equal(Size(owners[0].TexturePath), Size(path));
        }
    }

    /// <summary>An entity mask is only read for a glowing entity of that model (the loader already refuses a
    /// glowing entity without one, or with one sized unlike its skin).</summary>
    [Fact]
    public void EveryEntityMaskBelongsToAGlowingEntity()
    {
        var folder = Path.Combine(TestContent.FindAssetsRoot(), "textures", "entities_emissive");
        foreach (var path in Directory.GetFiles(folder, "*.png"))
        {
            var owner = EntityRegistry.ByName.Values.FirstOrDefault(e =>
                e.EmissiveMaskPath is { } mask && Path.GetFullPath(mask) == Path.GetFullPath(path));
            Assert.True(owner is { Emissive: > 0f }, $"mask '{Path.GetFileName(path)}' belongs to no glowing entity");
        }
    }

    private static (int, int) Size(string path)
    {
        using var stream = File.OpenRead(path);
        var info = StbImageSharp.ImageInfo.FromStream(stream)!.Value;
        return (info.Width, info.Height);
    }
}
