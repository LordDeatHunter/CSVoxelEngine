using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Graphics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// Ground-cover foliage: a tinted plant resolves its climate palette through <c>modelTint</c> and wears
/// the color of the turf it stands on (<see cref="PlantTint"/>), the mesher tints every one of their model quads (and leaves an untinted
/// cross block alone), the worldgen stamps each only on its own biome's ground, and each rolls
/// its own 0-2 loot.
/// </summary>
public sealed class FoliageTests
{
    public FoliageTests() => TestContent.EnsureLoaded();

    private static BlockType TallGrass => ContentRegistry.RequireBlock("tall_grass");
    private static BlockType DeadShrub => ContentRegistry.RequireBlock("dead_shrub");

    private static (byte R, byte G, byte B) Rgb(Vertex v) =>
        ((byte)(v.PackedColor & 0xFF), (byte)((v.PackedColor >> 8) & 0xFF), (byte)((v.PackedColor >> 16) & 0xFF));

    private static bool Near(Vertex v, byte r, byte g, byte b)
    {
        var (vr, vg, vb) = Rgb(v);
        return Math.Abs(vr - r) <= 1 && Math.Abs(vg - g) <= 1 && Math.Abs(vb - b) <= 1;
    }

    [Fact]
    public void ModelTintResolvesOnlyOnSubCellModels()
    {
        foreach (var plant in TintedPlants)
        {
            Assert.Equal(BlockRenderer.Model, plant.Renderer);
            Assert.False(BlockType.IsGreedy(plant.Id), $"{plant.Name} must keep the per-quad model path");
            Assert.Null(plant.BiomeTint);
        }

        // A full cube keeps the per-face biomeTint path and never a modelTint.
        var grass = ContentRegistry.RequireBlock("grass");
        Assert.Null(grass.ModelBiomeTint);
        Assert.NotNull(grass.BiomeTint);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ModelTintColorsEveryModelQuad(bool greedy)
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            center.SetBlockRaw(x, 0, z, TallGrass.Id, 0);

        var mesh = center.GenerateMeshData(manager, greedy);
        Assert.NotNull(mesh);
        Assert.NotEmpty(mesh.Vertices);

        var palette = TallGrass.ModelBiomeTint!.Value;
        var field = BiomeTint.FieldFor(palette, (int)center.Position.X, (int)center.Position.Z);
        var tile = TextureAtlas.TileOf("tall_grass_textureless");
        foreach (var v in mesh.Vertices)
        {
            Assert.True(v.IsBiomeTinted, $"plant vertex at {v.Position} is not flagged");
            Assert.Equal(tile, v.Layer);
            // The cross model is unshaded, so its vertex rgb is 255 * the field's tint.
            BiomeTint.Shade(255, field.Sample(v.Position.X, v.Position.Z), out var r, out var g, out var b);
            Assert.True(Near(v, r, g, b), $"vertex at {v.Position}: rgb {Rgb(v)} is not the field's tint");
        }
    }

    private static IEnumerable<BlockType> TintedPlants => BlockType.ById.OfType<BlockType>().Where(t => t.ModelBiomeTint != null);

    /// <summary>Every plant that grows from the ground wears the very palette of the turf under it, on both turfs.</summary>
    [Theory]
    [InlineData("grass")]
    [InlineData("sky_grass")]
    public void PlantsWearTheirTurfsColor(string turfName)
    {
        var turf = ContentRegistry.RequireBlock(turfName);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var plants = TintedPlants.Where(t => !t.SupportAttached && !t.SupportAbove).ToList();
        Assert.NotEmpty(plants);
        foreach (var plant in plants)
        {
            Assert.Equal(turf.BiomeTint!.Palette, PlantTint.PaletteOf(plant, turf.Id, stone));
            // On ground without a color of its own, and on turf that is only further down, it keeps the one it names
            Assert.Equal(plant.ModelBiomeTint, PlantTint.PaletteOf(plant, stone, turf.Id));
        }
    }

    /// <summary>Both halves of a tall plant take the color of the turf under it, wherever a chunk border cuts it.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    public void ATallPlantHasOneColorAcrossAChunkBorder(int topY)
    {
        var turf = ContentRegistry.RequireBlock("sky_grass");
        var top = ContentRegistry.RequireBlock("tall_fern_top");
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        var below = manager.Chunks[MeshTestWorld.HighAbove - System.Numerics.Vector3.UnitY];
        void Set(int y, ushort id)
        {
            if (y >= 0) center.SetBlockRaw(7, y, 4, id, 0);
            else below.SetBlockRaw(7, y + Chunk.Size, 4, id, 0);
        }
        Set(topY, top.Id);
        Set(topY - 1, ContentRegistry.RequireBlock("tall_fern").Id);
        Set(topY - 2, turf.Id);

        var mesh = center.GenerateMeshData(manager);
        Assert.NotNull(mesh);
        var tile = TextureAtlas.TileOf("tall_fern_top_textureless");
        var vertices = mesh.Vertices.Where(v => v.Layer == tile).ToList();
        Assert.NotEmpty(vertices);
        var field = BiomeTint.FieldFor(turf.BiomeTint!.Palette, (int)center.Position.X, (int)center.Position.Z);
        foreach (var v in vertices)
        {
            BiomeTint.Shade(255, field.Sample(v.Position.X, v.Position.Z), out var r, out var g, out var b);
            Assert.True(Near(v, r, g, b), $"vertex at {v.Position}: rgb {Rgb(v)} is not the turf's color");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUntintedCrossBlockStaysUncolored(bool greedy)
    {
        var flower = ContentRegistry.RequireBlock("rose");
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            center.SetBlockRaw(x, 0, z, flower.Id, 0);

        var mesh = center.GenerateMeshData(manager, greedy);
        Assert.NotNull(mesh);
        Assert.NotEmpty(mesh.Vertices);
        Assert.DoesNotContain(mesh.Vertices, v => v.IsBiomeTinted);
    }

    [Fact]
    public void FoliageStampsOnlyOnItsOwnGround()
    {
        // A biome boundary can run through a chunk, so sum a few of each and gate every plant
        // cell rather than pinning one chunk's count.
        var grassFound = 0;
        var shrubFound = 0;
        foreach (var (cx, cz) in FindChunks((x, z) => TerrainGenerator.BiomeAt(x, z) == Biome.Forest, 4))
            grassFound += StampMixedGround(cx, cz).Grass;
        foreach (var (cx, cz) in FindChunks((x, z) => TerrainGenerator.BiomeAt(x, z) == Biome.Desert, 8))
            shrubFound += StampMixedGround(cx, cz).DesertShrub;

        Assert.True(grassFound > 0, "expected tall grass across the sampled forest chunks");
        Assert.True(shrubFound > 0, "expected dead shrubs across the sampled desert chunks");
    }

    [Fact]
    public void TundraShrubsStandOnPermafrost()
    {
        // The snow pass stamps first, so a tundra shrub takes the snow cell over permafrost; the
        // per-cell gate in StampMixedGround keeps the snow over stone untouched.
        var shrubFound = 0;
        foreach (var (cx, cz) in FindChunks((x, z) => TerrainGenerator.BiomeAt(x, z) == Biome.Frozen, 16))
            shrubFound += StampMixedGround(cx, cz).TundraShrub;

        Assert.True(shrubFound > 0, "expected dead shrubs on permafrost across the sampled frozen chunks");
    }

    [Fact]
    public void LootIsOnlyTheNamedDrop()
    {
        var vine = ContentRegistry.RequireItem("vine").Id;
        var branch = ContentRegistry.RequireItem("branch").Id;

        var grassSupport = Support(into => TallGrass.LootTable!.Roll(new LootContext(3, 40, -7), into));
        Assert.Equal(new HashSet<ushort> { vine }, grassSupport);

        var shrubSupport = Support(into => DeadShrub.LootTable!.Roll(new LootContext(3, 40, -7), into));
        Assert.Equal(new HashSet<ushort> { branch }, shrubSupport);
    }

    private const int LootRolls = 500;

    private static HashSet<ushort> Support(Action<List<ushort>> roll)
    {
        var into = new List<ushort>();
        var ids = new HashSet<ushort>();
        for (var i = 0; i < LootRolls; i++)
        {
            into.Clear();
            roll(into);
            foreach (var id in into) ids.Add(id);
        }
        return ids;
    }

    /// <summary>
    /// Stamps ground cover over a synthetic chunk whose ground cycles stone / grass / sand, then
    /// permafrost and stone each under a snow cell (the snow pass stamps before the foliage), and
    /// checks the gate both ways: every plant sits on its own ground and the biome agrees, nothing
    /// lands on stone, snow over stone is never taken, and the counts are returned so the caller
    /// can require the plants actually appeared (a zero-plant run must not pass vacuously).
    /// </summary>
    private static (int Grass, int DesertShrub, int TundraShrub) StampMixedGround(int chunkX, int chunkZ)
    {
        var tallGrass = TallGrass.Id;
        var deadShrub = DeadShrub.Id;
        var grass = ContentRegistry.RequireBlock("grass").Id;
        var sand = ContentRegistry.RequireBlock("sand").Id;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var permafrost = ContentRegistry.RequireBlock("permafrost").Id;
        var snow = ContentRegistry.RequireBlock("snow").Id;

        const int groundLy = 8;
        var cells = Chunk.Size * Chunk.Size;
        var groundY = WorldGenerationConfig.SeaLevel + 20;
        var heights = new int[cells];
        var ground = new ushort[cells];
        var cover = new ushort[cells];
        var blocks = new ushort[Chunk.BlockCount];

        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            heights[i] = groundY;
            (ground[i], cover[i]) = ((x + z) % 5) switch
            {
                0 => (stone, BlockType.Air),
                1 => (grass, BlockType.Air),
                2 => (sand, BlockType.Air),
                3 => (permafrost, snow),
                _ => (stone, snow),
            };
            blocks[Chunk.Idx(x, groundLy, z)] = ground[i];
            blocks[Chunk.Idx(x, groundLy + 1, z)] = cover[i];
        }

        var column = new ColumnData(heights, new byte[cells], new float[cells], new float[cells]);
        FoliageGenerator.Stamp(blocks, column, chunkX * Chunk.Size, groundY - groundLy, chunkZ * Chunk.Size);

        var grassFound = 0;
        var desertShrubs = 0;
        var tundraShrubs = 0;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            var cell = blocks[Chunk.Idx(x, groundLy + 1, z)];
            if (cell == cover[i]) continue;

            var surface = ground[i];
            var wx = chunkX * Chunk.Size + x;
            var wz = chunkZ * Chunk.Size + z;
            Assert.True(cover[i] == BlockType.Air || surface == permafrost,
                $"the snow over {surface} at ({wx}, {wz}) was replaced by {cell}");
            if (cell == tallGrass)
            {
                grassFound++;
                Assert.Equal(grass, surface);
                Assert.True(TerrainGenerator.BiomeAt(wx, wz) is Biome.Forest or Biome.Steppe or Biome.Savanna,
                    $"tall grass at ({wx}, {wz}) outside the grass biomes");
            }
            else if (cell == deadShrub)
            {
                var biome = TerrainGenerator.BiomeAt(wx, wz);
                Assert.True((surface == sand && biome == Biome.Desert) || (surface == permafrost && biome == Biome.Frozen),
                    $"dead shrub at ({wx}, {wz}) over {surface} in {biome}");
                if (surface == sand) desertShrubs++;
                else tundraShrubs++;
            }
            else
            {
                Assert.Fail($"unexpected foliage block {cell} at ({wx}, {wz}) over {surface}");
            }
        }

        return (grassFound, desertShrubs, tundraShrubs);
    }

    private static List<(int Cx, int Cz)> FindChunks(Func<int, int, bool> predicate, int wanted)
    {
        const int maxChunks = 320;
        const int step = 2;
        var found = new List<(int, int)>();
        for (var cx = -maxChunks; cx <= maxChunks && found.Count < wanted; cx += step)
        for (var cz = -maxChunks; cz <= maxChunks && found.Count < wanted; cz += step)
        {
            if (predicate(cx * Chunk.Size + 8, cz * Chunk.Size + 8)) found.Add((cx, cz));
        }

        Assert.True(found.Count >= wanted, $"found only {found.Count} matching chunks of {wanted}");
        return found;
    }
}
