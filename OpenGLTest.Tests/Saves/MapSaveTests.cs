using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Map;
using VoxelEngine.Saves;
using VoxelEngine.Tests.Map;
using Xunit;

namespace VoxelEngine.Tests.Saves;

/// <summary>
/// The explored map's save (<see cref="MapSaveCodec"/>, <see cref="MapTracker.ExportExplored"/> and
/// <see cref="MapTracker.Import"/>): the surface and sky tiles round-trip exactly and a cave slice is never saved, a
/// damaged file reads as an unexplored map, only an explored-map change asks for a write, and a world that closes
/// hands its map to the next world opened over the same folder.
/// </summary>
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
    public void AClientsMapIsCachedPerServerAndWorldAndReadBack()
    {
        var server = new VoxelEngine.Networking.ServerAddress("Example.org", 25566);
        var path = ClientMapCache.PathFor(server, "Valley", 42, _dir);

        // The same world on the same server (whatever the host's case) finds the same file; another world on that
        // address, another seed or another server a different one
        Assert.Equal(path, ClientMapCache.PathFor(server with { Host = "example.ORG" }, "Valley", 42, _dir));
        foreach (var other in new[]
                 {
                     ClientMapCache.PathFor(server, "Valley 2", 42, _dir),
                     ClientMapCache.PathFor(server, "Valley", 43, _dir),
                     ClientMapCache.PathFor(server with { Port = 25567 }, "Valley", 42, _dir),
                     ClientMapCache.PathFor(server with { Host = "10.0.0.2" }, "Valley", 42, _dir),
                 })
            Assert.NotEqual(path, other);

        // Nothing cached reads as an unexplored map; a written map reads back exactly, and a rewrite replaces it
        Assert.Null(ClientMapCache.Read(path));
        var tiles = new[] { (MapLayer.Surface, Painted(-3, 7, 1)), (MapLayer.Sky, Painted(12, -40, 2)) };
        ClientMapCache.Write(path, tiles);
        AssertSameTiles(tiles, ClientMapCache.Read(path)!);
        var more = new[] { (MapLayer.Surface, Painted(5, 5, 9)) };
        ClientMapCache.Write(path, more);
        AssertSameTiles(more, ClientMapCache.Read(path)!);
        Assert.False(File.Exists(path + ".tmp"));
    }

    private static void AssertSameTiles(IReadOnlyList<(MapLayer Layer, MapTile Tile)> expected,
        IReadOnlyList<(MapLayer Layer, MapTile Tile)> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].Layer, actual[i].Layer);
            Assert.Equal((expected[i].Tile.ChunkX, expected[i].Tile.ChunkZ), (actual[i].Tile.ChunkX, actual[i].Tile.ChunkZ));
            Assert.Equal(expected[i].Tile.Texels, actual[i].Tile.Texels);
        }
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
    public void OnlyTheExploredMapIsSavedAndOnlyItsChangesAskForAWrite()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var cells = new FakeMapCells();
        for (var cy = -1; cy <= 12; cy++) cells.Load(0, cy, 0);
        for (var x = 0; x < 16; x++)
        for (var z = 0; z < 16; z++)
            cells.Column(x, z, 0, 10, stone);
        var tracker = new MapTracker(cells);
        var eye = new Vector3(8.5f, 12.6f, 8.5f);

        tracker.Update(eye, 0.016f);
        var surfaceVersion = tracker.ExploredVersion;
        Assert.True(surfaceVersion > 0);

        // A roof over the head: the cave slice's scans are no part of the explored map
        cells.Set(8, 20, 8, stone);
        tracker.Update(eye, MapConfig.LayerSwitchSeconds * 2f);
        tracker.Update(eye, 0.016f);
        Assert.Equal(MapLayerKind.Cave, tracker.Layer.Kind);
        Assert.Equal(surfaceVersion, tracker.ExploredVersion);

        var saved = tracker.ExportExplored();
        Assert.Equal(MapLayer.Surface, Assert.Single(saved).Layer);
    }

    /// <summary>The save encodes the exported tiles off the main thread while the tracker goes on reusing its tile
    /// objects: no later scan may write into one it handed out.</summary>
    [Fact]
    public void LaterScansNeverChangeAnExportedTile()
    {
        var cells = new FakeMapCells();
        for (var cy = -1; cy <= 12; cy++)
            cells.Load(0, cy, 0);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var sand = ContentRegistry.RequireBlock("sand").Id;
        void Pave(ushort id)
        {
            for (var x = 0; x < 16; x++)
            for (var z = 0; z < 16; z++)
                cells.Column(x, z, 0, 10, id);
        }

        Pave(stone);
        var tracker = new MapTracker(cells);
        var eye = new Vector3(8.5f, 12.6f, 8.5f);
        tracker.Update(eye, 0.016f);
        var exported = Assert.Single(tracker.ExportExplored()).Tile;
        var texels = (uint[])exported.Texels.Clone();
        var heights = (short[])exported.Heights.Clone();

        // Twice, so a replaced tile taken back as the spare would be scanned into
        for (var i = 0; i < 2; i++)
        {
            Pave(sand);
            tracker.MarkChunkDirty(0, 0, 0);
            tracker.Update(eye, 0.016f);
        }

        Assert.True(tracker.TryGetTile(0, 0, out var now));
        Assert.NotEqual(texels, now.Texels);
        Assert.Equal(texels, exported.Texels);
        Assert.Equal(heights, exported.Heights);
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

    [Theory]
    [MemberData(nameof(RejectedMapFiles))]
    public void RejectedMapIsUntouchedUntilAnExploredChangeIsSaved(string _, byte[] rejected)
    {
        Directory.CreateDirectory(_dir);
        var mapPath = Path.Combine(_dir, MapSaveCodec.FileName);
        var badPath = mapPath + ".bad";
        File.WriteAllBytes(mapPath, rejected);

        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir));
        Assert.Empty(_world.Renderer.EnsureMap().ExportExplored());
        Assert.True(_world.SaveAndDispose());
        _world = null;

        Assert.False(File.Exists(badPath));
        Assert.Equal(rejected, File.ReadAllBytes(mapPath));
    }

    [Fact]
    public void AnUnopenedMapFileIsUntouchedWhenTheWorldCloses()
    {
        Directory.CreateDirectory(_dir);
        var mapPath = Path.Combine(_dir, MapSaveCodec.FileName);
        var bytes = "CVMP\u0001"u8.ToArray();
        File.WriteAllBytes(mapPath, bytes);

        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir));
        Assert.True(_world.SaveAndDispose());
        _world = null;

        Assert.Equal(bytes, File.ReadAllBytes(mapPath));
        Assert.False(File.Exists(mapPath + ".bad"));
    }

    [Fact]
    public void AMissingMapRemainsAbsentWithoutExploration()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir));
        Assert.Empty(_world.Renderer.EnsureMap().ExportExplored());
        Assert.True(_world.SaveAndDispose());
        _world = null;

        Assert.False(File.Exists(Path.Combine(_dir, MapSaveCodec.FileName)));
        Assert.False(File.Exists(Path.Combine(_dir, MapSaveCodec.FileName + ".bad")));
    }

    public static IEnumerable<object[]> ValidMapFiles()
    {
        yield return new object[] { "empty", MapSaveCodec.ToBytes([]), Array.Empty<(MapLayer, MapTile)>() };
        var tile = Painted(5, -9, 4);
        yield return new object[] { "tile", MapSaveCodec.ToBytes([(MapLayer.Surface, tile)]), new[] { (MapLayer.Surface, tile) } };
    }

    [Theory]
    [MemberData(nameof(ValidMapFiles))]
    public void ValidMapFilesRemainUnarchivedAndKeepTheirTiles(string _, byte[] valid, (MapLayer Layer, MapTile Tile)[] expected)
    {
        Directory.CreateDirectory(_dir);
        var mapPath = Path.Combine(_dir, MapSaveCodec.FileName);
        File.WriteAllBytes(mapPath, valid);

        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir));
        Assert.Equal(expected.Length, _world.Renderer.EnsureMap().ExportExplored().Count);
        Assert.True(_world.SaveAndDispose());
        _world = null;

        Assert.False(File.Exists(mapPath + ".bad"));
        var actual = MapSaveCodec.TryParse(File.ReadAllBytes(mapPath));
        Assert.NotNull(actual);
        Assert.Equal(expected.Length, actual!.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].Layer, actual[i].Layer);
            Assert.Equal(expected[i].Tile.ChunkX, actual[i].Tile.ChunkX);
            Assert.Equal(expected[i].Tile.ChunkZ, actual[i].Tile.ChunkZ);
            Assert.Equal(expected[i].Tile.Texels, actual[i].Tile.Texels);
            Assert.Equal(expected[i].Tile.Heights, actual[i].Tile.Heights);
        }
    }
}
