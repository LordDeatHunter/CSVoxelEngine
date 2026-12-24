using System;
using System.Diagnostics;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// A MEASUREMENT HARNESS, not a regression guard: how open the underground of a Dynamic world is per depth band
/// (the share of cells that are not solid, in chunks wholly under their columns' surface), how many sampled chunks
/// are nearly all air (a giant hall's signature), how many spawnable floor cells a chunk holds (air on solid under air),
/// and what the carving stages cost per chunk in each band, warm. The
/// numbers are printed for a human; the only assertion is that the workload is not empty. Run it with
/// <c>--filter FullyQualifiedName~CaveOpennessProbe --logger "console;verbosity=detailed"</c>, and with
/// <c>DOTNET_TieredCompilation=0</c> before judging a cost.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Category", "Probe")]
[Trait("Isolation", "Seed")]
public sealed class CaveOpennessProbe
{
    private readonly ITestOutputHelper _output;

    public CaveOpennessProbe(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    private static readonly int[] Seeds = [1337, 424242, 9001];
    private static readonly (int Top, int Bottom)[] Bands = [(0, -64), (-64, -160), (-160, -264), (-264, -400), (-400, -496)];
    private const int ChunksPerBand = 48;
    private const float NearlyAllAir = 0.6f;

    private static readonly WorldgenStageTimer.Stage[] CarveStages =
    [
        WorldgenStageTimer.Stage.NoiseCaves, WorldgenStageTimer.Stage.WormCaves,
    ];

    [Fact]
    public void OpennessAndCarveCostPerDepthBand()
    {
        try
        {
            var timer = new WorldgenStageTimer();
            var stageNames = Enum.GetNames<WorldgenStageTimer.Stage>();
            var extra = Array.IndexOf(stageNames, "Chambers");
            var sampled = 0;
            for (var b = 0; b < Bands.Length; b++)
            {
                long open = 0, cells = 0, floors = 0;
                var hollow = 0;
                var chunks = 0;
                double whole = 0, noise = 0, worms = 0, chambers = 0;
                foreach (var seed in Seeds)
                {
                    WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                    var state = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + (ulong)b;
                    var taken = 0;
                    for (var draw = 0; draw < ChunksPerBand * 20 && taken < ChunksPerBand; draw++)
                    {
                        state = SplitMix64.Mix(state + 1);
                        var cx = (int)(state % 600) - 300;
                        var cz = (int)((state >> 20) % 600) - 300;
                        var span = Bands[b].Top - Bands[b].Bottom;
                        var y0 = Bands[b].Bottom + (int)((state >> 40) % (ulong)Math.Max(1, span - Chunk.Size));
                        var cy = (int)MathF.Floor(y0 / (float)Chunk.Size);
                        var column = ColumnCache.Get(cx, cz);
                        if ((cy + 1) * Chunk.Size > column.MinHeight - 8) continue;

                        // A cold pass fills the caches; the timed pass is warm
                        var pos = new System.Numerics.Vector3(cx, cy, cz);
                        ChunkTerrainFill.GenerateBlockData(new Chunk(null!, pos, generateBlockData: false));
                        var chunk = new Chunk(null!, pos, generateBlockData: false);
                        timer.Clear();
                        var t0 = Stopwatch.GetTimestamp();
                        ChunkTerrainFill.GenerateBlockData(chunk, timer);
                        whole += Ms(Stopwatch.GetTimestamp() - t0);
                        noise += Ms(timer.TicksOf(CarveStages[0]));
                        worms += Ms(timer.TicksOf(CarveStages[1]));
                        if (extra >= 0) chambers += Ms(timer.TicksOf((WorldgenStageTimer.Stage)extra));

                        var chunkOpen = 0;
                        for (var x = 0; x < Chunk.Size; x++)
                        for (var y = 0; y < Chunk.Size; y++)
                        for (var z = 0; z < Chunk.Size; z++)
                        {
                            var block = chunk.GetLocalBlock(x, y, z);
                            if (BlockType.IsSolid(block)) continue;
                            chunkOpen++;
                            // A spawnable floor: air standing on solid ground under another air cell
                            if (block == BlockType.Air && y > 0 && y < Chunk.Size - 1
                                && BlockType.IsSolid(chunk.GetLocalBlock(x, y - 1, z))
                                && chunk.GetLocalBlock(x, y + 1, z) == BlockType.Air) floors++;
                        }
                        open += chunkOpen;
                        cells += Chunk.BlockCount;
                        if (chunkOpen > NearlyAllAir * Chunk.BlockCount) hollow++;
                        chunks++;
                        taken++;
                    }
                }

                sampled += chunks;
                if (chunks == 0)
                {
                    _output.WriteLine($"band {Bands[b].Top}..{Bands[b].Bottom}: no chunk sampled");
                    continue;
                }
                _output.WriteLine(
                    $"band {Bands[b].Top,5}..{Bands[b].Bottom,5}: {chunks,3} chunks  open {100.0 * open / cells,5:F2} %  floor cells/chunk {floors / (double)chunks,6:F1}  " +
                    $"nearly-all-air chunks {hollow,3}  warm ms/chunk whole {whole / chunks:F3} noise {noise / chunks:F3} " +
                    $"worms {worms / chunks:F3} chambers {chambers / chunks:F3}");
            }
            Assert.True(sampled > 0, "no chunk was sampled");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
}
