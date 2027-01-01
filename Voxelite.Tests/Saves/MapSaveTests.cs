using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using VoxelEngine.Map;
using VoxelEngine.Saves;
using Xunit;

namespace VoxelEngine.Tests.Saves;

/// <summary>The explored map's save (<see cref="MapSaveCodec"/>, <see cref="MapTracker.ExportExplored"/> and <see
/// cref="MapTracker.Import"/>).</summary>
[Collection("Map scanner")]
public sealed class MapSaveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private World? _world;

    public MapSaveTests() => TestContent.EnsureLoaded();

    public void Dispose()
    {
        _world?.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }

        try
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    // A tile whose every texel and height is distinct, so a swapped or shifted array shows
    private static MapTile Painted(int chunkX, int chunkZ, uint seed)
    {
        var tile = new MapTile(chunkX, chunkZ);
        for (var i = 0; i < MapTile.TexelCount; i++)
        {
            tile.Texels[i] = 0xFF000000u | (seed * 7919u + (uint)i);
            tile.Heights[i] = (short)(i - 100 + (int)seed);
        }
        return tile;
    }

    [Fact]
    public void SurfaceAndSkyTilesRoundTripExactly()
    {
        var tiles = new[]
        {
            (MapLayer.Surface, Painted(-3, 7, 1)), (MapLayer.Sky, Painted(12, -40, 2)),
            (MapLayer.SkyTier(MapLayer.SkyTiers - 1), Painted(12, -40, 3)),
        };

        var back = MapSaveCodec.TryParse(MapSaveCodec.ToBytes(tiles));

        Assert.NotNull(back);
        Assert.Equal(tiles.Length, back!.Count);
        for (var i = 0; i < tiles.Length; i++)
        {
            Assert.Equal(tiles[i].Item1, back[i].Layer);
            Assert.Equal((tiles[i].Item2.ChunkX, tiles[i].Item2.ChunkZ), (back[i].Tile.ChunkX, back[i].Tile.ChunkZ));
            Assert.Equal(tiles[i].Item2.Texels, back[i].Tile.Texels);
            Assert.Equal(tiles[i].Item2.Heights, back[i].Tile.Heights);
        }
    }

    [Fact]
    public void AMapSavedBeforeTheSkyTiersReadsItsSkyTilesAsTheLowestTier()
    {
        var surface = Painted(2, 3, 5);
        var sky = Painted(-8, 1, 6);
        using var output = new MemoryStream();
        output.Write("CVMP"u8);
        output.WriteByte(1);
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
        using (var writer = new BinaryWriter(deflate))
        {
            writer.Write(2);
            foreach (var (kind, tile) in new[] { (MapLayerKind.Surface, surface), (MapLayerKind.Sky, sky) })
            {
                writer.Write((byte)kind);
                writer.Write(tile.ChunkX);
                writer.Write(tile.ChunkZ);
                writer.Write(MemoryMarshal.AsBytes(tile.Texels.AsSpan()));
                writer.Write(MemoryMarshal.AsBytes(tile.Heights.AsSpan()));
            }
        }

        var back = MapSaveCodec.TryParse(output.ToArray());

        Assert.NotNull(back);
        Assert.Equal([MapLayer.Surface, MapLayer.Sky], back!.Select(t => t.Layer));
        Assert.Equal(sky.Texels, back[1].Tile.Texels);
        Assert.Equal(sky.Heights, back[1].Tile.Heights);
    }

    [Fact]
    public void ADamagedOrForeignFileReadsAsAnUnexploredMap()
    {
        var bytes = MapSaveCodec.ToBytes([(MapLayer.Surface, Painted(0, 0, 3))]);

        Assert.Null(MapSaveCodec.TryParse(bytes[..(bytes.Length / 2)]));
        Assert.Null(MapSaveCodec.TryParse("CVWD\u0001garbage"u8.ToArray()));
        Assert.Null(MapSaveCodec.TryParse(null));
    }

    [Fact]
    public void AClosingWorldHandsItsMapToTheNextOneOpenedOverTheSameFolder()
    {
        var tile = Painted(5, -9, 4);

        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir));
        _world.Renderer.EnsureMap().Import([(MapLayer.Surface, tile)]);
        _world.SaveAndDispose();
        _world = null;

        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir));
        Assert.True(_world.Renderer.EnsureMap().TryGetTile(5, -9, out var back));
        Assert.Equal(tile.Texels, back.Texels);
        Assert.Equal(tile.Heights, back.Heights);
    }

    public static IEnumerable<object[]> RejectedMapFiles()
    {
        var tile = Painted(5, -9, 4);
        var currentFormat = MapSaveCodec.ToBytes([(MapLayer.Surface, tile)]);
        yield return new object[] { "truncated-body", currentFormat[..(currentFormat.Length / 2)] };
        yield return new object[] { "short-header", "CV"u8.ToArray() };
        yield return new object[] { "foreign-magic", "CVWD\u0001garbage"u8.ToArray() };
        yield return new object[]
        {
            "unsupported-version",
            new byte[] { (byte)'C', (byte)'V', (byte)'M', (byte)'P', (byte)(MapSaveCodec.Version + 1), 0x42 }
        };
    }

    [Theory]
    [MemberData(nameof(RejectedMapFiles))]
    public void RejectedMapIsPreservedWhenAnImportedExploredMapReplacesIt(string _, byte[] rejected)
    {
        Directory.CreateDirectory(_dir);
        var mapPath = Path.Combine(_dir, MapSaveCodec.FileName);
        var badPath = mapPath + ".bad";
        File.WriteAllBytes(mapPath, rejected);

        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir));
        var map = _world.Renderer.EnsureMap();
        Assert.Empty(map.ExportExplored());
        var oldVersion = map.ExploredVersion;
        var tile = Painted(5, -9, 4);
        map.Import([(MapLayer.Surface, tile)]);
        Assert.True(map.ExploredVersion > oldVersion);

        Assert.True(_world.SaveAndDispose());
        _world = null;

        var archiveExists = File.Exists(badPath);
        var archived = archiveExists ? File.ReadAllBytes(badPath) : [];
        var replacement = File.Exists(mapPath) ? MapSaveCodec.TryParse(File.ReadAllBytes(mapPath)) : null;
        Assert.True(archiveExists && archived.SequenceEqual(rejected),
            $"archiveExists={archiveExists}, archivedBytesMatch={archived.SequenceEqual(rejected)}, replacementParses={replacement != null}");
        var restored = Assert.Single(replacement!);
        Assert.Equal((MapLayer.Surface, tile.ChunkX, tile.ChunkZ), (restored.Layer, restored.Tile.ChunkX, restored.Tile.ChunkZ));
        Assert.Equal(tile.Texels, restored.Tile.Texels);
        Assert.Equal(tile.Heights, restored.Tile.Heights);
    }
}
