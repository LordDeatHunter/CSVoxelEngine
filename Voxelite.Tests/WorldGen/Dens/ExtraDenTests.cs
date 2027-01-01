using System;
using System.Collections.Generic;
using System.IO;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Dens;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Dens;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Dens;

/// <summary>The dens a Dynamic world has over the first ones (<see cref="ExtraDens"/>, <see cref="WithheldDenSave"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ExtraDenTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public ExtraDenTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose()
    {
        WorldSeed.Apply(WorldSeed.Default);
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static List<DenSite> TwoExtraDens()
    {
        var dens = new List<DenSite>();
        for (var x = 0; x < 12; x++)
        for (var z = 0; z < 12; z++)
        {
            if (!SpiderDenSites.IsExtra(x, z) || !SpiderDenSites.TryGetSite(x, z, out var den)) continue;
            dens.Add(den);
            if (dens.Count == 2) return dens;
        }
        throw new InvalidOperationException("no two extra dens near the origin");
    }

    // Opens the world's folder, saves the chunk at the den's heart if one is given, and closes it
    private void Open(DenSite? edited = null)
    {
        var store = new ChunkSaveStore(_dir);
        WithheldDenSave.Load(store);
        if (edited != null)
        {
            var (x, y, z) = edited.Heart;
            store.Enqueue(ChunkKey.Pack(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(y), VoxelCoords.WorldToChunk(z)),
                new ChunkSnapshot(new ushort[Chunk.BlockCount], null, null));
        }
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(30)));
    }

    private static bool Stands(DenSite den) => SpiderDenSites.TryGetSite(den.CellX, den.CellZ, out _);

    [Fact]
    public void ADenNeverReachesIntoAChunkSavedBeforeItAndNeverLeavesForOneSavedAfter()
    {
        var dens = TwoExtraDens();
        // The old game saved a chunk where the first den would lie
        Directory.CreateDirectory(_dir);
        Open(edited: dens[0]);
        File.Delete(Path.Combine(_dir, WithheldDenSave.FileName));

        // This game's first opening withholds that den, and a chunk edited in the other one meanwhile changes nothing later
        Open(edited: dens[1]);
        Assert.False(Stands(dens[0]));
        Assert.True(Stands(dens[1]));

        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        Open();
        Assert.False(Stands(dens[0]));
        Assert.True(Stands(dens[1]));
    }
}
