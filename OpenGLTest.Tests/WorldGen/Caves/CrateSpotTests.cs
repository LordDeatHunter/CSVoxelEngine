using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Loot;
using VoxelEngine.Player;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Outposts;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// The crates in generated terrain, over a few seeds: the caves hold crates, clearly fewer than pots, and every
/// outpost a handful of ore crates. It prints what the pacing is judged by (crates and pots per stretch of cave, ore
/// crates and their ore per outpost) and a spot per crate kind for <c>visual-examples/crates.json</c>. In the
/// "Worldgen seed" collection because it swaps the seed; run it in a process of its own.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CrateSpotTests(ITestOutputHelper output)
{
    private const int Run = 3;
    private const int ChunkColumns = 180;
    private const int ChunksDown = 7;
    private const int SitesPerSeed = 8;
    private static readonly int[] Seeds = [WorldSeed.Default, 7, 20261224];

    [Fact]
    public void TheCavesHoldCratesFarFewerThanPotsAndEveryOutpostAHandfulOfOre()
    {
        TestContent.EnsureLoaded();
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                var (crates, pots) = Caves(seed);
                Assert.True(crates > 0, $"seed {seed}: no crate in the sampled caves");
                Assert.True(crates * 3 < pots, $"seed {seed}: {crates} crates to {pots} pots, crates are not clearly the rarer");
                Outposts(seed);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private (int Crates, int Pots) Caves(int seed)
    {
        ushort pot = ContentRegistry.RequireBlock("clay_pot").Id, urn = ContentRegistry.RequireBlock("clay_urn").Id;
        var counts = new int[CaveCrates.Kinds.Length];
        int pots = 0, chunks = 0, caveChunks = 0, stacks = 0;
        var spots = new Dictionary<ushort, Vector4>();
        foreach (var (cx, cz) in Ring().Take(ChunkColumns))
        {
            var column = ColumnCache.Get(cx, cz);
            if (column.Biomes[(8 << Chunk.SizeShift) | 8] == Biome.Ocean) continue;
            var top = (column.MaxHeight >> Chunk.SizeShift) - 1;
            for (var cy = top; cy > top - ChunksDown; cy--)
            {
                var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                var blocks = chunk.Storage.ToDense();
                chunks++;
                var open = false;
                for (var i = 0; i < blocks.Length; i++)
                {
                    var id = blocks[i];
                    open |= id == BlockType.Air;
                    if (id == pot || id == urn) pots++;
                    var kind = Array.IndexOf(CaveCrates.Kinds, id);
                    if (kind < 0) continue;
                    counts[kind]++;
                    if (i >= Chunk.Size && Array.IndexOf(CaveCrates.Kinds, blocks[i - Chunk.Size]) >= 0) stacks++;
                }
                if (open) caveChunks++;
                foreach (var kind in CaveCrates.Kinds) Note(spots, kind, blocks, cx, cy, cz);
            }
        }

        var crates = counts.Sum();
        output.WriteLine($"seed {seed}: {chunks} chunks ({caveChunks} with open cells) hold {pots} pots and {crates} crates "
                         + $"({stacks} stacked): " + string.Join(", ", CaveCrates.Kinds.Select((k, i) => $"{BlockType.ById[k].Name} {counts[i]}")));
        foreach (var (kind, eye) in spots)
            output.WriteLine($"  {BlockType.ById[kind].Name}: eye {eye.X:0.0#},{eye.Y:0.0#},{eye.Z:0.0#} yaw {eye.W:0}");
        return (crates, pots);
    }

    private void Outposts(int seed)
    {
        var plank = ContentRegistry.RequireItem("plank").Id;
        var sites = new List<OutpostSite>();
        for (var ring = 0; ring <= 4 && sites.Count < SitesPerSeed; ring++)
        for (var cx = -ring; cx <= ring; cx++)
        for (var cz = -ring; cz <= ring; cz++)
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) == ring && sites.Count < SitesPerSeed
                                                             && OutpostSites.TryGetSite(cx, cz, out var site))
                sites.Add(site);

        foreach (var site in sites)
        {
            var crates = new List<(ushort Id, byte State)>();
            int hall = 0, gallery = 0, huts = 0;
            var reach = (int)MathF.Ceiling(Math.Max(site.RadiusX, site.RadiusZ) * 1.2f) + 1;
            for (var x = site.CenterX - reach; x <= site.CenterX + reach; x++)
            for (var z = site.CenterZ - reach; z <= site.CenterZ + reach; z++)
            {
                if (!site.Holds(x, site.FloorY, z) || !OutpostCrates.HallHolds(site, x, site.FloorY, z)) continue;
                var cell = OutpostStamp.HallCell(site, x, site.FloorY, z);
                if (!OutpostCrates.IsOreCrate(cell.Id)) continue;
                hall++;
                crates.Add(cell);
            }

            var bridges = OutpostPlans.Of(site);
            for (var g = 0; g < bridges.Length; g++)
            for (var t = site.Galleries[g].Start; t <= site.Galleries[g].End; t++)
            {
                var side = OutpostCrates.GallerySide(site, site.Galleries[g], bridges[g], t);
                if (side == 0) continue;
                var (x, z) = site.Galleries[g].Column(site.CenterX, site.CenterZ, t, side);
                if (site.Holds(x, site.FloorY, z)) continue;
                gallery++;
                crates.Add(OutpostCrates.CrateAt(site, x, site.FloorY, z));
            }

            foreach (var hut in site.Huts)
            for (var y = 0; y < hut.Template.Height; y++)
            for (var z = 0; z < hut.Template.Size; z++)
            for (var x = 0; x < hut.Template.Size; x++)
            {
                var cell = hut.Template.CellAt(hut.Turns, x, y, z);
                if (cell < 0 || !OutpostCrates.IsOreCrate(VoxelEngine.Content.Structures.StructureCell.BlockOf(cell))) continue;
                huts++;
                crates.Add(OutpostCrates.CrateAt(site, hut.OriginX + x, hut.OriginY + y, hut.OriginZ + z));
            }

            // What the crates hold on average, by ore
            var ore = new SortedDictionary<string, float>();
            var loot = new List<ushort>();
            foreach (var (id, state) in crates)
            {
                const int rolls = 50;
                loot.Clear();
                for (var i = 0; i < rolls; i++)
                    BlockType.ById[id].LootTable!.Roll(new LootContext(0, site.FloorY, 0, State: state), loot, new Random(i));
                foreach (var group in loot.Where(item => item != plank).GroupBy(item => item))
                {
                    var name = VoxelEngine.Items.ItemRegistry.TryGet(group.Key)?.Name ?? group.Key.ToString();
                    ore[name] = ore.GetValueOrDefault(name) + group.Count() / (float)rolls;
                }
            }

            output.WriteLine($"  outpost at {site.CenterX},{site.FloorY},{site.CenterZ}: {crates.Count} ore crates ({hall} hall, "
                             + $"{gallery} gallery, {huts} huts), {site.Galleries.Length} galleries, about "
                             + string.Join(", ", ore.Select(o => $"{o.Value:0.#} {o.Key}")));
            Assert.All(crates, c => Assert.True(c.Id == OutpostCrates.Coal || OutpostCrates.FoundAt(c.Id, site.FloorY)));
        }
    }

    // Records the first crate of a kind with a clear run of three cells beside it, two high: the eye of a player
    // standing at the run's far end and the yaw (in W) that looks back at the crate
    private static void Note(Dictionary<ushort, Vector4> found, ushort id, ushort[] blocks, int cx, int cy, int cz)
    {
        if (found.ContainsKey(id)) return;
        for (var x = Run; x < Chunk.Size - Run; x++)
        for (var z = Run; z < Chunk.Size - Run; z++)
        for (var y = 1; y < Chunk.Size - 2; y++)
        {
            if (blocks[Chunk.Idx(x, y, z)] != id) continue;
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var clear = true;
                for (var k = 1; k <= Run && clear; k++)
                    clear = blocks[Chunk.Idx(x + dx * k, y, z + dz * k)] == BlockType.Air
                            && blocks[Chunk.Idx(x + dx * k, y + 1, z + dz * k)] == BlockType.Air
                            && BlockType.IsSolid(blocks[Chunk.Idx(x + dx * k, y - 1, z + dz * k)]);
                if (!clear) continue;
                found[id] = new Vector4(cx * Chunk.Size + x + dx * Run + 0.5f, cy * Chunk.Size + y + Camera.EyeHeight,
                    cz * Chunk.Size + z + dz * Run + 0.5f, MathF.Atan2(-dz, -dx) * 180f / MathF.PI);
                return;
            }
        }
    }

    // Chunk columns in square rings around the origin, nearest first
    private static IEnumerable<(int Cx, int Cz)> Ring()
    {
        yield return (0, 0);
        for (var ring = 1; ; ring++)
        for (var i = -ring; i < ring; i++)
        {
            yield return (i, -ring);
            yield return (ring, i);
            yield return (-i, ring);
            yield return (-ring, -i);
        }
    }
}
