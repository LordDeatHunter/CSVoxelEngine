using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.DesertRocks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Structures;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.DesertRocks;

/// <summary>
/// The desert rock formations (<see cref="DesertRockSites"/>, <see cref="DesertRockForms"/>,
/// <see cref="DesertRockColumns"/>, <see cref="DesertRockStrata"/>): every kind turns up, only in the desert and clear
/// of the spawn, the oases, the anomalies and the towers; every formation stands on its ground with nothing floating;
/// an arch's span is open under its crown; a cave rock's hollows are roofed rooms open to the outside; the rock wears
/// several sandstone strata; and all of it is a function of the seed.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DesertRockTests : IDisposable
{
    private const int Seed = 1337;
    // The square of formation cells the survey reads, round the origin
    private const int SurveyCells = 40;

    private readonly ITestOutputHelper _output;
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public DesertRockTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void EveryKindTurnsUpOnlyInTheDesert()
    {
        var survey = Survey.Get();
        var byKind = survey.Sites.GroupBy(s => s.Kind).ToDictionary(g => g.Key, g => g.Count());
        _output.WriteLine($"{survey.Sites.Count} sites in {survey.Cells.Count} cells, verdicts {survey.VerdictMs:F2} ms per cell");
        foreach (var kind in Enum.GetValues<DesertRockKind>())
        {
            _output.WriteLine($"  {kind}: {byKind.GetValueOrDefault(kind)}");
            Assert.True(byKind.GetValueOrDefault(kind) > 0, $"no {kind} in the survey");
        }
        foreach (var site in survey.Sites)
            Assert.Equal(Biome.Desert, TerrainGenerator.BiomeAt(site.CenterX, site.CenterZ));

        // A Legacy world has none
        WorldSeed.Apply(Seed, WorldGenProfile.Legacy);
        Assert.False(DesertRockSites.Active);
        Assert.Null(DesertRockSites.SiteAt(survey.Cells[0].X, survey.Cells[0].Z));
    }

    [Fact]
    public void TheSpawnTheOasesTheAnomaliesAndTheStructuresStayClear()
    {
        var survey = Survey.Get();
        foreach (var site in survey.Sites)
        {
            var (minX, minZ, maxX, maxZ) = site.Box;
            long nx = Math.Clamp(0, minX, maxX), nz = Math.Clamp(0, minZ, maxZ);
            Assert.True(nx * nx + nz * nz >= (long)DesertRockConfig.SpawnClearRadius * DesertRockConfig.SpawnClearRadius,
                $"a {site.Kind} reaches into the spawn clearing");
            Assert.False(FeatureExclusion.Intersects(minX, minZ, maxX, maxZ), $"a {site.Kind} meets a volcano or the erg");
            Assert.False(AnomalySites.Meets(minX, minZ, maxX, maxZ), $"a {site.Kind} meets an anomaly");
            var cx = (minX + maxX) / 2;
            var cz = (minZ + maxZ) / 2;
            var radius = Math.Max(maxX - minX, maxZ - minZ) / 2;
            Assert.False(OasisGenerator.IntersectsCandidateDisc(cx, cz, radius), $"a {site.Kind} meets an oasis");
        }
        var half = SurveyCells * DesertRockConfig.CellBlocks;
        var towers = 0;
        for (var cx = TowerPlacement.CellOf(-half); cx <= TowerPlacement.CellOf(half); cx++)
        for (var cz = TowerPlacement.CellOf(-half); cz <= TowerPlacement.CellOf(half); cz++)
        {
            if (!TowerPlacement.TryGetSite(cx, cz, out var tower)) continue;
            towers++;
            var r = TowerPlacement.Reach;
            Assert.False(DesertRockSites.Meets(tower.CenterX - r, tower.CenterZ - r, tower.CenterX + r, tower.CenterZ + r),
                $"a tower stands in a desert rock at ({tower.CenterX}, {tower.CenterZ})");
        }
        _output.WriteLine($"towers checked: {towers}");
    }

    [Fact]
    public void FormationsStandOnTheirGroundWithNothingFloating()
    {
        // Round each formation, every solid mass touches the ground under the box (or its sides): no rock hangs in the air
        var survey = Survey.Get();
        var columns = new Columns();
        var checkedSites = 0;
        foreach (var kind in Enum.GetValues<DesertRockKind>())
        foreach (var site in survey.Sites.Where(s => s.Kind == kind).Take(4))
        {
            checkedSites++;
            var (minX, minZ, maxX, maxZ) = site.Box;
            minX -= 2; minZ -= 2; maxX += 2; maxZ += 2;
            var minY = int.MaxValue;
            var maxY = int.MinValue;
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                var (column, i) = columns.At(x, z);
                minY = Math.Min(minY, column.UndergroundTop(i));
                maxY = Math.Max(maxY, column.Heights[i] + 1);
            }
            foreach (var (size, x, y, z) in FloatingMasses(columns, minX, minY, minZ, maxX, maxY, maxZ))
                Assert.Fail($"a {size}-cell mass floats by a {kind} at ({x}, {y}, {z})");
            // And the rock really stands there: the center's column (or the arch's foot) holds the formation's cells
            Assert.True(site.Box.MaxX > site.Box.MinX && columns.Top((int)site.CenterX, (int)site.CenterZ) > 0);
        }
        _output.WriteLine($"sites checked: {checkedSites}");
    }

    [Fact]
    public void ArchesAreOpenUnderTheirCrown()
    {
        // Under an arch's crown the span is open: a line straight through the rib's depth, at every height from the
        // ground to the minimum opening, is air, and the crown above the center is rock
        var survey = Survey.Get();
        var columns = new Columns();
        var arches = 0;
        foreach (var site in survey.Sites.Where(s => s.Kind is DesertRockKind.SlenderArch or DesertRockKind.GreatArch).Take(10))
        {
            arches++;
            var rib = site.Ribs[0];
            var cx = (int)MathF.Floor(rib.CenterX);
            var cz = (int)MathF.Floor(rib.CenterZ);
            var (column, i) = columns.At(cx, cz);
            var ground = column.UndergroundTop(i);
            var crown = Enumerable.Range(ground + 1, rib.Top - ground).FirstOrDefault(y => columns.Solid(cx, y, cz));
            Assert.True(crown > ground + DesertRockConfig.ArchMinOpening,
                $"the {site.Kind} at ({cx}, {cz}) is not open {DesertRockConfig.ArchMinOpening} cells over its ground {ground}");
            var reach = (int)MathF.Ceiling(MathF.Max(rib.FootDepth, rib.Depth) * 1.5f) + 2;
            for (var y = ground + 1; y <= ground + DesertRockConfig.ArchMinOpening; y++)
            for (var s = -reach; s <= reach; s++)
            {
                var x = (int)MathF.Floor(rib.CenterX - rib.AxisZ * s);
                var z = (int)MathF.Floor(rib.CenterZ + rib.AxisX * s);
                if (y <= columns.Ground(x, z)) continue;
                Assert.False(columns.Solid(x, y, z), $"rock at ({x}, {y}, {z}) closes the {site.Kind}'s span");
            }
        }
        Assert.True(arches > 0, "no arch in the survey");
    }

    [Fact]
    public void CaveHollowsAreRoofedRoomsOpenToTheOutside()
    {
        // Every hollow's floor line deep inside (short of an alcove's rounded back wall) is air under rock (a roof), and its
        // air reaches its mouth: a tunnel's at both ends, an alcove's at its one
        var survey = Survey.Get();
        var columns = new Columns();
        var hollows = 0;
        foreach (var site in survey.Sites.Where(s => s.Hollows.Length > 0).Take(12))
        foreach (var bore in site.Hollows)
        {
            hollows++;
            var y = bore.FloorY + 1;
            var roofed = 0;
            var path = new List<(int X, int Z)>();
            var end = bore.Through ? bore.Length : bore.Length - bore.HalfWidth;
            for (var a = 0f; a <= end; a += 0.5f)
            {
                var x = (int)MathF.Floor(bore.StartX + bore.DirX * a);
                var z = (int)MathF.Floor(bore.StartZ + bore.DirZ * a);
                if (path.Count == 0 || path[^1] != (x, z)) path.Add((x, z));
            }
            var inside = path.Where(p => site.Contains(p.X, y + DesertRockConfig.HollowMinRoof + 3, p.Z)
                                         || columns.Top(p.X, p.Z) > y + 2).ToList();
            foreach (var (x, z) in inside)
            {
                if (y <= columns.Ground(x, z)) continue;
                Assert.False(columns.Solid(x, y, z), $"the {site.Kind}'s hollow is filled at ({x}, {y}, {z})");
                if (columns.Top(x, z) > y + 1) roofed++;
            }
            Assert.True(roofed > 0, $"the {site.Kind}'s hollow at ({bore.StartX}, {bore.StartZ}) has no roof");
            // Its air reaches the open sky (a cell over its column's top) out of every end it opens at: an alcove's
            // mouth, a tunnel's both
            var ends = bore.Through ? new[] { inside[0], inside[^1] } : new[] { inside[0] };
            foreach (var (x, z) in ends)
            {
                if (y <= columns.Ground(x, z)) continue;
                var steps = StepsToSky(columns, x, y, z, (int)bore.Length + 16);
                Assert.True(steps >= 0, $"the {site.Kind}'s hollow at ({x}, {y}, {z}) is sealed from the sky");
            }
        }
        Assert.True(hollows > 0, "no hollow in the survey");
    }

    [Fact]
    public void TheRockWearsSeveralSandstoneStrata()
    {
        // A formation's exposed rock is sandstone strata (no plain stone), several kinds of them, and the wave rock's
        // swept stripes show at least three
        var survey = Survey.Get();
        string[] strata = ["sandstone", "red_sandstone", "orange_sandstone", "cream_sandstone", "dark_red_sandstone"];
        var sandstones = strata.Select(n => ContentRegistry.RequireBlock(n).Id).ToHashSet();
        foreach (var kind in Enum.GetValues<DesertRockKind>())
        {
            var site = survey.Sites.First(s => s.Kind == kind);
            var seen = new HashSet<ushort>();
            var stone = 0;
            foreach (var (block, _) in SurfaceBlocks(site))
            {
                if (sandstones.Contains(block)) seen.Add(block);
                if (block == TerrainGenerator.RockBlock) stone++;
            }
            _output.WriteLine($"{kind}: {seen.Count} strata, {stone} stone faces");
            Assert.Equal(0, stone);
            Assert.True(seen.Count >= (kind == DesertRockKind.WaveRock ? 3 : 2), $"the {kind} shows {seen.Count} strata");
        }
    }

    [Fact]
    public void TheSameSeedGivesTheSameFormationsAndAnotherSeedOthers()
    {
        var survey = Survey.Get();
        var picks = survey.Sites.Take(6)
            .Select(s => ((int)MathF.Floor(s.CenterX / Chunk.Size), (int)MathF.Floor(s.CenterZ / Chunk.Size))).ToList();
        var first = picks.Select(p => TerrainGenerator.Compute(p.Item1, p.Item2)).ToList();
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        for (var k = 0; k < picks.Count; k++)
        {
            var again = TerrainGenerator.Compute(picks[k].Item1, picks[k].Item2);
            Assert.Equal(first[k].Heights, again.Heights);
            Assert.Equal(first[k].Funky?.Solid, again.Funky?.Solid);
            Assert.Equal(first[k].Funky?.Cover, again.Funky?.Cover);
        }
        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        var differs = survey.Cells.Any(c => DesertRockSites.SiteAt(c.X, c.Z)?.Kind != survey.SiteAt(c)?.Kind);
        Assert.True(differs, "another seed placed the same formations");
    }

    [Fact]
    public void ReportCostAndPlaces()
    {
        // Not an assertion: prints the Compute cost of the chunk columns a formation touches against plain neighbors,
        // and camera poses framing the nearest formations of each kind, for the scenario and PERF.md
        var survey = Survey.Get();
        var touched = survey.Sites.Take(40).Select(s => ((int)MathF.Floor(s.CenterX / Chunk.Size), (int)MathF.Floor(s.CenterZ / Chunk.Size))).ToList();
        var plain = touched.Select(c => (c.Item1 + 9, c.Item2 + 9)).ToList();
        _output.WriteLine($"formation: {Cost(touched):F3} ms per chunk column, plain: {Cost(plain):F3} ms");
        var columns = new Columns();
        foreach (var kind in Enum.GetValues<DesertRockKind>())
        foreach (var site in survey.Sites.Where(s => s.Kind == kind).OrderBy(s => s.CenterX * s.CenterX + s.CenterZ * s.CenterZ).Take(4))
        {
            var (minX, minZ, maxX, maxZ) = site.Box;
            var span = Math.Max(maxX - minX, maxZ - minZ);
            var top = columns.Top((int)site.CenterX, (int)site.CenterZ);
            var ground = columns.Ground((int)site.CenterX, (int)site.CenterZ);
            _output.WriteLine($"{kind} at ({(int)site.CenterX}, {ground}..{top}, {(int)site.CenterZ}) box {site.Box} span {span}"
                              + (site.Ribs.Length > 0 ? $" axis ({site.Ribs[0].AxisX:F2}, {site.Ribs[0].AxisZ:F2})" : "")
                              + string.Concat(site.Hollows.Select(h => $" bore ({h.StartX:F0},{h.FloorY},{h.StartZ:F0}) dir ({h.DirX:F2},{h.DirZ:F2}) len {h.Length:F0}{(h.Through ? " through" : "")}")));
            foreach (var shot in Shots(columns, site))
                _output.WriteLine($"shot {kind} {shot.X:F1} {shot.Y:F1} {shot.Z:F1} {shot.Yaw} {shot.Pitch}");
        }
    }

    // Camera poses (feet position, yaw 0 = +X, pitch up positive) framing a site: from the side on the ground (an arch
    // side on, across its axis), and for a hollow from outside its mouth and from inside looking out
    private static IEnumerable<(float X, float Y, float Z, int Yaw, int Pitch)> Shots(Columns columns, DesertRockSite site)
    {
        var (minX, minZ, maxX, maxZ) = site.Box;
        var span = Math.Max(maxX - minX, maxZ - minZ);
        var (dx, dz) = site.Ribs.Length > 0 ? (-site.Ribs[0].AxisZ, site.Ribs[0].AxisX) : (-0.6f, -0.8f);
        var distance = span * 0.55f + 10f;
        var top = site.Top;
        var ground = columns.Ground((int)site.CenterX, (int)site.CenterZ);
        yield return Pose(columns, site.CenterX + dx * distance, site.CenterZ + dz * distance, site.CenterX, site.CenterZ,
            (ground + top) * 0.5f, 3);
        yield return Pose(columns, site.CenterX - dz * distance * 1.3f, site.CenterZ + dx * distance * 1.3f, site.CenterX,
            site.CenterZ, (ground + top) * 0.5f, 8);
        foreach (var bore in site.Hollows)
        {
            yield return Pose(columns, bore.StartX - bore.DirX * 8f, bore.StartZ - bore.DirZ * 8f,
                bore.StartX + bore.DirX * bore.Length, bore.StartZ + bore.DirZ * bore.Length, bore.FloorY + bore.Height * 0.6f, 1);
            var deep = bore.Through ? bore.Length * 0.5f : bore.Length - bore.HalfWidth * 1.3f;
            var ix = bore.StartX + bore.DirX * deep;
            var iz = bore.StartZ + bore.DirZ * deep;
            var floor = Math.Max(bore.FloorY, columns.Ground((int)MathF.Floor(ix), (int)MathF.Floor(iz)) + 1);
            yield return (MathF.Floor(ix) + 0.5f, floor + EyeHeight, MathF.Floor(iz) + 0.5f,
                (int)(MathF.Atan2(-bore.DirZ, -bore.DirX) * 180f / MathF.PI), 4);
        }
    }

    // A scenario teleport places the camera's eye, this far over the feet
    private const float EyeHeight = 1.6f;

    private static (float X, float Y, float Z, int Yaw, int Pitch) Pose(Columns columns, float x, float z, float tx, float tz,
        float targetY, int lift)
    {
        var feet = columns.Top((int)MathF.Floor(x), (int)MathF.Floor(z)) + 1 + lift;
        var yaw = (int)(MathF.Atan2(tz - z, tx - x) * 180f / MathF.PI);
        var flat = MathF.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z));
        var pitch = (int)(MathF.Atan2(targetY - (feet + EyeHeight), flat) * 180f / MathF.PI);
        return (MathF.Floor(x) + 0.5f, feet + EyeHeight, MathF.Floor(z) + 0.5f, yaw, pitch);
    }

    // The air steps from (x, y, z) to a cell over its column's top, or -1 past the limit
    private static int StepsToSky(Columns columns, int x, int y, int z, int limit)
    {
        var depth = new Dictionary<(int, int, int), int> { [(x, y, z)] = 0 };
        var queue = new Queue<(int X, int Y, int Z)>();
        queue.Enqueue((x, y, z));
        (int, int, int)[] steps = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];
        while (queue.Count > 0)
        {
            var cell = queue.Dequeue();
            var d = depth[cell];
            if (cell.Y > columns.Top(cell.X, cell.Z)) return d;
            if (d >= limit) continue;
            foreach (var (dx, dy, dz) in steps)
            {
                var next = (cell.X + dx, cell.Y + dy, cell.Z + dz);
                if (depth.ContainsKey(next) || columns.Solid(next.Item1, next.Item2, next.Item3)) continue;
                depth[next] = d + 1;
                queue.Enqueue(next);
            }
        }
        return -1;
    }

    // The blocks of every exposed face of a site's rock: each rock cell with air beside or above it
    private static IEnumerable<(ushort Block, Vector3 At)> SurfaceBlocks(DesertRockSite site)
    {
        var chunks = new Dictionary<(int, int, int), ushort[]>();
        var (minX, minZ, maxX, maxZ) = site.Box;
        for (var x = minX; x <= maxX; x += 1)
        for (var z = minZ; z <= maxZ; z += 1)
        {
            var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
            if (column.Funky is not { } f || f.Solid[i] == UInt128.Zero || !DesertRockStrata.Paints(f.Cover![i])) continue;
            var top = FunkyColumns.TopOf(f.Base[i], f.Solid[i]);
            for (var y = f.Base[i] + 2; y <= top; y++)
            {
                if (!FunkyColumns.IsSolid(f.Base[i], f.Solid[i], y) || FunkyColumns.CoverAbove(f.Base[i], f.Solid[i], y) > 0)
                    continue;
                yield return (BlockAt(chunks, x, y, z), new Vector3(x, y, z));
            }
        }
    }

    private static ushort BlockAt(Dictionary<(int, int, int), ushort[]> chunks, int x, int y, int z)
    {
        var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
        if (!chunks.TryGetValue(key, out var cells))
        {
            var chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            chunks[key] = cells = chunk.Storage.ToDense();
        }
        return cells[Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)];
    }

    private static double Cost(List<(int X, int Z)> chunks)
    {
        foreach (var (x, z) in chunks) TerrainGenerator.Compute(x, z);
        var watch = Stopwatch.StartNew();
        foreach (var (x, z) in chunks) TerrainGenerator.Compute(x, z);
        return watch.Elapsed.TotalMilliseconds / chunks.Count;
    }

    // The solid masses in the box touching neither its floor (the ground) nor its sides, with one cell of each
    private static IEnumerable<(int Size, int X, int Y, int Z)> FloatingMasses(Columns columns, int minX, int minY, int minZ,
        int maxX, int maxY, int maxZ)
    {
        int sx = maxX - minX + 1, sz = maxZ - minZ + 1;
        var seen = new bool[sx * sz * (maxY - minY + 1)];
        int Index(int x, int y, int z) => ((y - minY) * sz + (z - minZ)) * sx + (x - minX);
        (int, int, int)[] steps = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];
        for (var y = minY + 1; y <= maxY; y++)
        for (var x = minX + 1; x < maxX; x++)
        for (var z = minZ + 1; z < maxZ; z++)
        {
            if (seen[Index(x, y, z)] || !columns.Solid(x, y, z)) continue;
            var queue = new Queue<(int, int, int)>();
            queue.Enqueue((x, y, z));
            seen[Index(x, y, z)] = true;
            var size = 0;
            var anchored = false;
            while (queue.Count > 0)
            {
                var (qx, qy, qz) = queue.Dequeue();
                size++;
                if (qy == minY + 1 || qx == minX || qx == maxX || qz == minZ || qz == maxZ) anchored = true;
                foreach (var (dx, dy, dz) in steps)
                {
                    int nx = qx + dx, ny = qy + dy, nz = qz + dz;
                    if (nx < minX || nx > maxX || nz < minZ || nz > maxZ || ny <= minY || ny > maxY) continue;
                    var n = Index(nx, ny, nz);
                    if (seen[n] || !columns.Solid(nx, ny, nz)) continue;
                    seen[n] = true;
                    queue.Enqueue((nx, ny, nz));
                }
            }
            if (!anchored) yield return (size, x, y, z);
        }
    }

    /// <summary>Computed chunk columns of the current seed on demand.</summary>
    private sealed class Columns
    {
        private readonly Dictionary<(int, int), ColumnData> _byChunk = new();

        internal (ColumnData Column, int Index) At(int x, int z)
        {
            var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_byChunk.TryGetValue(key, out var column)) _byChunk[key] = column = TerrainGenerator.Compute(key.Item1, key.Item2);
            return (column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
        }

        internal bool Solid(int x, int y, int z)
        {
            var (column, i) = At(x, z);
            return column.IsFilledSolid(i, y);
        }

        internal int Top(int x, int z)
        {
            var (column, i) = At(x, z);
            return column.Heights[i];
        }

        // The column's own ground under any band (its band's base, or its height)
        internal int Ground(int x, int z)
        {
            var (column, i) = At(x, z);
            return column.Funky is { } f && f.Solid[i] != UInt128.Zero ? f.Base[i] : column.Heights[i];
        }
    }

    /// <summary>The accepted sites of the survey square round the origin; built once per test run (the seed is fixed).</summary>
    private sealed class Survey
    {
        private static Survey? _instance;

        internal readonly List<DesertRockSite> Sites = new();
        internal readonly List<(int X, int Z)> Cells = new();
        internal readonly double VerdictMs;
        private readonly Dictionary<(int, int), DesertRockSite?> _byCell = new();

        private Survey()
        {
            var watch = Stopwatch.StartNew();
            for (var gx = -SurveyCells; gx <= SurveyCells; gx++)
            for (var gz = -SurveyCells; gz <= SurveyCells; gz++)
            {
                var site = DesertRockSites.SiteAt(gx, gz);
                _byCell[(gx, gz)] = site;
                Cells.Add((gx, gz));
                if (site is not null) Sites.Add(site);
            }
            VerdictMs = watch.Elapsed.TotalMilliseconds / Cells.Count;
        }

        internal DesertRockSite? SiteAt((int X, int Z) cell) => _byCell[cell];

        internal static Survey Get()
        {
            if (_instance is { } survey && WorldSeed.Value == Seed) return survey;
            return _instance = new Survey();
        }
    }
}
