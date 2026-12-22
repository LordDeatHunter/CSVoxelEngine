using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Structures;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Anomalies;

/// <summary>
/// The worldgen anomalies (<see cref="AnomalySites"/>, <see cref="AnomalyForms"/>, <see cref="AnomalyColumns"/>): every
/// kind turns up on its own land and never on the Charred, wetland or spawn land, each kind's real columns have its
/// shape (an island over air, a ledge over air, skinny posts, a needle far over its ground, a deep shaft, a slot through a
/// hill, a cap over its stem, a lit hall in a hill), the forms meet across chunk sides without a seam, no small mass
/// floats and no hollow is far from the sky, structures keep clear, and all of it is a function of the seed.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class AnomalyTests : IDisposable
{
    private const int Seed = 1337;
    // The square of anomaly cells the survey reads, round the origin
    private const int SurveyCells = 26;

    private readonly ITestOutputHelper _output;
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public AnomalyTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void EveryKindTurnsUpOnlyOnItsOwnLand()
    {
        var survey = Survey.Get();
        var byKind = survey.Sites.GroupBy(s => s.Kind).ToDictionary(g => g.Key, g => g.Count());
        var cells = (2 * SurveyCells + 1) * (2 * SurveyCells + 1);
        var area = cells * (double)AnomalyConfig.CellBlocks * AnomalyConfig.CellBlocks / 1e6;
        _output.WriteLine($"{survey.Sites.Count} sites in {cells} cells ({area:F0} km2): one per "
                          + $"{area * 1e6 / survey.Sites.Count:F0} blocks2, verdicts {survey.VerdictMs:F1} ms per cell");
        foreach (var kind in Enum.GetValues<AnomalyKind>())
            _output.WriteLine($"  {kind}: {byKind.GetValueOrDefault(kind)}");
        foreach (var kind in Enum.GetValues<AnomalyKind>())
            Assert.True(byKind.GetValueOrDefault(kind) > 0, $"no {kind} in the survey");

        foreach (var site in survey.Sites)
        {
            var biome = TerrainGenerator.BiomeWeights(site.CenterX, site.CenterZ, out _, out _);
            Assert.False(biome is Biome.Charred or Biome.Swamp or Biome.Mangrove,
                $"a {site.Kind} stands on {biome} land at ({site.CenterX}, {site.CenterZ})");
            // A desert site is bare rock, and only the desert's kinds stand there
            if (biome == Biome.Desert && site.Kind != AnomalyKind.Needle)
                Assert.True(site.Bare && site.Kind is AnomalyKind.MushroomRock or AnomalyKind.SlotCanyon or AnomalyKind.Sinkhole,
                    $"a {site.Kind} in the desert at ({site.CenterX}, {site.CenterZ})");
            // Needles are bare stone wherever they stand
            if (site.Kind == AnomalyKind.Needle) Assert.True(site.Bare);
        }

        // A Legacy world has none
        WorldSeed.Apply(Seed, WorldGenProfile.Legacy);
        Assert.False(AnomalySites.Active);
        var first = survey.Sites[0];
        Assert.Null(AnomalyColumns.Gather((int)MathF.Floor(first.CenterX / Chunk.Size), (int)MathF.Floor(first.CenterZ / Chunk.Size)));
    }

    [Fact]
    public void TheSpawnAndTheStructuresStayClear()
    {
        var survey = Survey.Get();
        foreach (var site in survey.Sites)
        {
            var (minX, minZ, maxX, maxZ) = site.Box;
            long nx = Math.Clamp(0, minX, maxX), nz = Math.Clamp(0, minZ, maxZ);
            Assert.True(nx * nx + nz * nz >= (long)AnomalyConfig.SpawnClearRadius * AnomalyConfig.SpawnClearRadius,
                $"a {site.Kind} reaches into the spawn clearing");
            Assert.False(FeatureExclusion.Intersects(minX, minZ, maxX, maxZ), $"a {site.Kind} meets a volcano or the erg");
        }
        // No battle tower stands on or in one
        var half = SurveyCells * AnomalyConfig.CellBlocks;
        var towers = 0;
        for (var cx = TowerPlacement.CellOf(-half); cx <= TowerPlacement.CellOf(half); cx++)
        for (var cz = TowerPlacement.CellOf(-half); cz <= TowerPlacement.CellOf(half); cz++)
        {
            if (!TowerPlacement.TryGetSite(cx, cz, out var tower)) continue;
            towers++;
            var r = TowerPlacement.Reach;
            Assert.False(AnomalySites.Meets(tower.CenterX - r, tower.CenterZ - r, tower.CenterX + r, tower.CenterZ + r),
                $"a tower stands in an anomaly at ({tower.CenterX}, {tower.CenterZ})");
        }
        _output.WriteLine($"towers checked: {towers}");
    }

    [Fact]
    public void EachKindHasItsShape()
    {
        var survey = Survey.Get();
        var columns = new Columns();
        foreach (var kind in Enum.GetValues<AnomalyKind>())
        {
            var checkedSites = 0;
            foreach (var site in survey.Sites.Where(s => s.Kind == kind).Take(6))
            {
                checkedSites++;
                switch (kind)
                {
                    case AnomalyKind.FloatingIsland:
                        foreach (var rock in site.Rocks)
                            AssertAirUnderSolid(columns, rock.CenterX, rock.CenterZ, rock.CenterY, "an island");
                        break;
                    case AnomalyKind.Overhang:
                        AssertOverhangs(columns, site.Slabs[0]);
                        break;
                    case AnomalyKind.Pillars:
                        foreach (var stem in site.Stems) AssertSkinnyAndTall(columns, stem, AnomalyConfig.PillarMinHeight);
                        break;
                    case AnomalyKind.Needle:
                        AssertSkinnyAndTall(columns, site.Stems[0], (int)(AnomalyConfig.NeedleMinHeight * 0.75f));
                        break;
                    case AnomalyKind.Sinkhole:
                        AssertShaft(columns, site.Sinkhole!.Value);
                        break;
                    case AnomalyKind.SlotCanyon:
                        AssertSlot(columns, site.Slot!.Value, site.Slabs);
                        break;
                    case AnomalyKind.MushroomRock:
                        for (var k = 0; k < site.Stems.Length; k++) AssertCapOverhangs(columns, site.Stems[k], site.Rocks[k]);
                        break;
                    case AnomalyKind.HollowHill:
                        AssertHall(columns, site.Dome!.Value);
                        break;
                }
            }
            _output.WriteLine($"{kind}: {checkedSites} sites checked");
        }
    }

    [Fact]
    public void FormsMeetAcrossChunkSidesWithoutASeam()
    {
        // The cleanup never drops a mass touching a chunk column's side, so on a side every cell of every form over its
        // column's band base is solid, whichever chunk column holds it
        var survey = Survey.Get();
        var columns = new Columns();
        var checkedCells = 0;
        foreach (var site in survey.Sites.Where(s => s.HasForms).Take(40))
        foreach (var shape in Shapes(site))
        {
            var b = shape.Bounds;
            for (var x = b.MinX; x <= b.MaxX; x++)
            for (var z = b.MinZ; z <= b.MaxZ; z++)
            {
                if ((x & Chunk.SizeMask) is not (0 or Chunk.SizeMask) && (z & Chunk.SizeMask) is not (0 or Chunk.SizeMask))
                    continue;
                var (column, i) = columns.At(x, z);
                var bandBase = column.Funky is { } f && f.Solid[i] != UInt128.Zero ? f.Base[i] : column.Heights[i];
                for (var y = Math.Max(b.MinY, bandBase + 1); y <= Math.Min(b.MaxY, bandBase + 127); y++)
                {
                    if (!shape.Contains(x, y, z)) continue;
                    checkedCells++;
                    Assert.True(column.IsFilledSolid(i, y), $"{site.Kind} cell ({x},{y},{z}) is missing at a chunk side");
                }
            }
        }
        Assert.True(checkedCells > 0, "no form crosses a chunk side in the survey");
    }

    [Fact]
    public void NoSmallMassFloatsAndNoHollowIsFarFromTheSky()
    {
        // Round each form, every solid mass not joined to the ground holds at least the cleanup's floating minimum, and
        // every air cell under its column's top (a hollow) reaches the open sky within the cleanup's open-air depth
        // twice over (a hollow the chunk side split is judged from both sides)
        var survey = Survey.Get();
        var columns = new Columns();
        int masses = 0, hollows = 0;
        foreach (var kind in Enum.GetValues<AnomalyKind>())
        foreach (var site in survey.Sites.Where(s => s.Kind == kind && s.HasForms).Take(3))
        {
            var (minX, minZ, maxX, maxZ) = site.Box;
            minX -= 2; minZ -= 2; maxX += 2; maxZ += 2;
            int minY = int.MaxValue, maxY = int.MinValue;
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                var (column, i) = columns.At(x, z);
                minY = Math.Min(minY, column.UndergroundTop(i));
                maxY = Math.Max(maxY, column.Heights[i] + 1);
            }
            var box = new Box(columns, minX, minY, minZ, maxX, maxY, maxZ);
            foreach (var size in box.FloatingMassSizes())
            {
                masses++;
                Assert.True(size >= FunkyTerrainConfig.MinFloatingCells, $"a {size}-cell mass floats by a {kind}");
            }
            foreach (var (steps, x, y, z) in box.HollowDepths())
            {
                hollows++;
                Assert.True(steps <= 2 * AnomalyConfig.OpenAirDepth,
                    $"a hollow of a {kind} at ({x}, {y}, {z}) is {steps} steps from the sky");
            }
        }
        _output.WriteLine($"floating masses {masses}, hollow cells {hollows}");
        Assert.True(masses > 0 && hollows > 0, "no island or hollow in the sample");
    }

    [Fact]
    public void TheSameSeedGivesTheSameAnomaliesAndAnotherSeedOthers()
    {
        var survey = Survey.Get();
        var picks = survey.Sites.Take(8).Select(s => ((int)MathF.Floor(s.CenterX / Chunk.Size), (int)MathF.Floor(s.CenterZ / Chunk.Size)))
            .ToList();
        var first = picks.Select(p => TerrainGenerator.Compute(p.Item1, p.Item2)).ToList();
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        for (var k = 0; k < picks.Count; k++)
        {
            var again = TerrainGenerator.Compute(picks[k].Item1, picks[k].Item2);
            Assert.Equal(first[k].Heights, again.Heights);
            Assert.Equal(first[k].Funky?.Solid, again.Funky?.Solid);
            Assert.Equal(first[k].Funky?.Cover, again.Funky?.Cover);
        }
        var siteCells = survey.Cells;
        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        var differs = siteCells.Any(c => AnomalySites.SiteAt(c.X, c.Z)?.Kind != survey.SiteAt(c)?.Kind);
        Assert.True(differs, "another seed placed the same anomalies");
    }

    [Fact]
    public void ReportCostAndPlaces()
    {
        // Not a timing assertion: prints the per-chunk-column Compute cost of the chunk columns an anomaly touches
        // against their plain neighbors, and where each kind stands, for the scenario and PERF.md
        var survey = Survey.Get();
        var touched = new List<(int, int)>();
        var plain = new List<(int, int)>();
        foreach (var site in survey.Sites.Take(60))
        {
            var cx = (int)MathF.Floor(site.CenterX / Chunk.Size);
            var cz = (int)MathF.Floor(site.CenterZ / Chunk.Size);
            touched.Add((cx, cz));
            plain.Add((cx + 9, cz + 9));
        }
        _output.WriteLine($"anomaly: {Cost(touched):F3} ms per chunk column, plain: {Cost(plain):F3} ms");
        var columns = new Columns();
        foreach (var kind in Enum.GetValues<AnomalyKind>())
        foreach (var site in survey.Sites.Where(s => s.Kind == kind).OrderBy(s => s.CenterX * s.CenterX + s.CenterZ * s.CenterZ).Take(3))
        {
            var (column, i) = columns.At((int)site.CenterX, (int)site.CenterZ);
            _output.WriteLine($"{kind} at ({(int)site.CenterX}, {column.Heights[i]}, {(int)site.CenterZ}) box {site.Box} "
                              + $"{TerrainGenerator.BiomeAt(site.CenterX, site.CenterZ)}");
            var (x, y, z, yaw, pitch) = Shot(columns, site);
            _output.WriteLine($"shot {kind} {x} {y} {z} {yaw} {pitch}");
        }
    }

    // A camera pose framing the site from its west side, high enough to clear everything between
    private static (float X, int Y, float Z, int Yaw, int Pitch) Shot(Columns columns, AnomalySite site)
    {
        if (site.Slot is { } slot)
        {
            // From inside the slot near one end, looking down its length toward the split hill
            var (sx, sz) = slot.CenterAt(0.12f);
            var (ax, az) = slot.CenterAt(0.3f);
            var yaw = (int)(MathF.Atan2(az - sz, ax - sx) * 180f / MathF.PI);
            return (MathF.Floor(sx) + 0.5f, columns.Top((int)MathF.Floor(sx), (int)MathF.Floor(sz)) + 3, MathF.Floor(sz) + 0.5f, yaw, 5);
        }
        var (minX, minZ, maxX, maxZ) = site.Box;
        var span = Math.Max(maxX - minX, maxZ - minZ);
        float cx = (minX + maxX) * 0.5f, cz = (minZ + maxZ) * 0.5f;
        var top = int.MinValue;
        var low = int.MaxValue;
        for (var x = minX; x <= maxX; x += 2)
        for (var z = minZ; z <= maxZ; z += 2)
        {
            top = Math.Max(top, columns.Top(x, z));
            low = Math.Min(low, columns.Top(x, z));
        }
        var distance = span * 0.8f + 18f;
        var camX = MathF.Floor(cx - distance) + 0.5f;
        var groundAtCamera = columns.Top((int)camX, (int)cz);
        var y = Math.Max(groundAtCamera + 4, (top + low) / 2 + 4);
        var pitch = (int)(-MathF.Atan2(y - (top + low) * 0.5f, distance) * 180f / MathF.PI);
        return (camX, y, MathF.Floor(cz) + 0.5f, 0, pitch);
    }

    private static double Cost(List<(int X, int Z)> chunks)
    {
        foreach (var (x, z) in chunks) TerrainGenerator.Compute(x, z);
        var watch = Stopwatch.StartNew();
        foreach (var (x, z) in chunks) TerrainGenerator.Compute(x, z);
        return watch.Elapsed.TotalMilliseconds / chunks.Count;
    }

    private static IEnumerable<ISolidShape> Shapes(AnomalySite site) =>
        site.Stems.Cast<ISolidShape>().Concat(site.Rocks.Cast<ISolidShape>()).Concat(site.Slabs.Cast<ISolidShape>())
            .Concat(site.Dome is { } dome ? [dome] : []);

    // Column (x, z) is solid at y and has open air somewhere between its ground and y
    private static void AssertAirUnderSolid(Columns columns, float x, float z, int y, string what)
    {
        var (column, i) = columns.At((int)MathF.Floor(x), (int)MathF.Floor(z));
        Assert.True(column.IsFilledSolid(i, y), $"{what} at ({x}, {y}, {z}) is not solid");
        var ground = column.Funky?.Base[i] ?? column.Heights[i];
        var air = Enumerable.Range(ground + 1, Math.Max(0, y - ground - 1)).Any(v => !column.IsFilledSolid(i, v));
        Assert.True(air, $"{what} at ({x}, {y}, {z}) has no air under it");
    }

    private static void AssertOverhangs(Columns columns, TiltedSlab slab)
    {
        // Some column of the slab holds a solid cell over open air over its ground: the ledge juts out
        var b = slab.Bounds;
        for (var x = b.MinX; x <= b.MaxX; x++)
        for (var z = b.MinZ; z <= b.MaxZ; z++)
        {
            var (column, i) = columns.At(x, z);
            if (column.Funky is not { } f || f.Solid[i] == UInt128.Zero) continue;
            for (var y = f.Base[i] + 1; y < column.Heights[i]; y++)
                if (!column.IsFilledSolid(i, y) && slab.Contains(x, y + 1, z) && column.IsFilledSolid(i, y + 1)) return;
        }
        Assert.Fail($"the ledge at ({slab.CenterX}, {slab.CenterZ}) overhangs nothing");
    }

    private static void AssertSkinnyAndTall(Columns columns, VoxelEngine.WorldGen.Spires.SweptForm stem, int minRise)
    {
        // Its top (wherever its lean carries it) rises at least minRise over its base, and the ground a few radii out
        // round its foot does not
        var (minX, minZ, maxX, maxZ) = stem.Box;
        var top = int.MinValue;
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
            top = Math.Max(top, columns.Top(x, z));
        Assert.True(top - stem.BaseY >= minRise, $"the post at ({stem.BaseX}, {stem.BaseZ}) rises only {top - stem.BaseY}");
        var lowAround = 0;
        for (var k = 0; k < 8; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.Tau / 8f);
            var r = stem.BaseRadius * (1f + stem.Skirt) * 1.4f + 3f;
            var (around, j) = columns.At((int)MathF.Floor(stem.BaseX + c * r), (int)MathF.Floor(stem.BaseZ + s * r));
            if (around.Heights[j] < top - minRise / 2) lowAround++;
        }
        Assert.True(lowAround >= 4, $"the post at ({stem.BaseX}, {stem.BaseZ}) is not free standing");
    }

    private static void AssertShaft(Columns columns, SinkholeCut hole)
    {
        var (column, i) = columns.At((int)MathF.Floor(hole.CenterX), (int)MathF.Floor(hole.CenterZ));
        Assert.True(column.Heights[i] <= hole.Floor + SinkholeCut.MaxFloorRise,
            $"the shaft at ({hole.CenterX}, {hole.CenterZ}) has no floor");
        Assert.True(hole.Ground - column.Heights[i] >= AnomalyConfig.SinkholeMinDepth * 0.75f,
            $"the shaft at ({hole.CenterX}, {hole.CenterZ}) is shallow");
    }

    private static void AssertSlot(Columns columns, SlotCut slot, TiltedSlab[] bridges)
    {
        // Somewhere along it (through the hill) the slot's floor lies far under both its walls, a few blocks to each
        // side, and nowhere is it filled over its cut floor
        var deepest = int.MinValue;
        for (var t = 0.1f; t <= 0.9f; t += 0.05f)
        {
            var (x, z) = slot.CenterAt(t);
            var (column, i) = columns.At((int)MathF.Floor(x), (int)MathF.Floor(z));
            var floor = column.Funky is { } f && f.Solid[i] != UInt128.Zero ? f.Base[i] : column.Heights[i];
            Assert.True(floor <= slot.FloorAt(t), $"the slot at ({x}, {z}) is not cut");
            var side = slot.HalfWidth * 1.3f + 3f;
            var wall = int.MaxValue;
            foreach (var sign in new[] { -1f, 1f })
            {
                var (w, j) = columns.At((int)MathF.Floor(x - slot.DirZ * side * sign), (int)MathF.Floor(z + slot.DirX * side * sign));
                wall = Math.Min(wall, w.Heights[j]);
            }
            deepest = Math.Max(deepest, wall - floor);
        }
        Assert.True(deepest >= AnomalyConfig.SlotMinHill / 2,
            $"the slot at ({slot.StartX}, {slot.StartZ}) splits no hill (deepest {deepest})");
        foreach (var bridge in bridges)
            AssertAirUnderSolid(columns, bridge.CenterX, bridge.CenterZ, (int)MathF.Floor(bridge.CenterY), "a bridge");
    }

    private static void AssertCapOverhangs(Columns columns, VoxelEngine.WorldGen.Spires.SweptForm stem, FloatingRock cap)
    {
        // Out past the stem but under the cap, a column holds the cap over air
        for (var k = 0; k < 8; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.Tau / 8f);
            var r = cap.Radius * 0.8f;
            int x = (int)MathF.Floor(cap.CenterX + c * r), z = (int)MathF.Floor(cap.CenterZ + s * r);
            var (column, i) = columns.At(x, z);
            if (!column.IsFilledSolid(i, cap.CenterY)) continue;
            var ground = column.Funky?.Base[i] ?? column.Heights[i];
            if (Enumerable.Range(ground + 1, Math.Max(0, cap.CenterY - ground - 1)).Any(y => !column.IsFilledSolid(i, y))) return;
        }
        Assert.Fail($"the cap at ({cap.CenterX}, {cap.CenterZ}) does not overhang its stem");
    }

    private static void AssertHall(Columns columns, HollowDome dome)
    {
        // The oculus is open from the sky to the floor, a point in the hall has a roof over air, and the door is open
        var (center, i) = columns.At((int)MathF.Floor(dome.CenterX), (int)MathF.Floor(dome.CenterZ));
        Assert.True(center.Heights[i] < dome.FloorY, $"the oculus at ({dome.CenterX}, {dome.CenterZ}) is shut");
        var inner = dome.Radius - dome.Shell;
        var reach = (dome.SkylightRadius + inner) * 0.5f;
        var (hall, j) = columns.At((int)MathF.Floor(dome.CenterX + reach), (int)MathF.Floor(dome.CenterZ));
        Assert.False(hall.IsFilledSolid(j, dome.FloorY + 1), "the hall is filled");
        Assert.True(hall.Heights[j] > dome.FloorY + 2, "the hall has no roof");
        var (sin, cos) = MathF.SinCos(dome.DoorYaw);
        var (door, k) = columns.At((int)MathF.Floor(dome.CenterX + cos * (dome.Radius - 1f)),
            (int)MathF.Floor(dome.CenterZ + sin * (dome.Radius - 1f)));
        Assert.False(door.IsFilledSolid(k, dome.FloorY + 1), "the doorway is shut");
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
    }

    /// <summary>A box of filled cells read from <see cref="Columns"/>, flooded for floating masses and hollow depths.</summary>
    private sealed class Box(Columns columns, int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        private int Sx => maxX - minX + 1;
        private int Sz => maxZ - minZ + 1;
        private int Index(int x, int y, int z) => ((y - minY) * Sz + (z - minZ)) * Sx + (x - minX);
        private bool Inside(int x, int y, int z) => x >= minX && x <= maxX && z >= minZ && z <= maxZ && y > minY && y <= maxY;

        private static readonly (int, int, int)[] Steps = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];

        // The sizes of the solid masses touching neither the box's floor (the ground) nor its sides
        internal IEnumerable<int> FloatingMassSizes()
        {
            var seen = new bool[Sx * (maxY - minY + 1) * Sz];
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
                    foreach (var (dx, dy, dz) in Steps)
                    {
                        int nx = qx + dx, ny = qy + dy, nz = qz + dz;
                        if (!Inside(nx, ny, nz)) continue;
                        var n = Index(nx, ny, nz);
                        if (seen[n] || !columns.Solid(nx, ny, nz)) continue;
                        seen[n] = true;
                        queue.Enqueue((nx, ny, nz));
                    }
                }
                if (!anchored) yield return size;
            }
        }

        // For every air cell under its column's top inside the box, its air steps from the open sky (a cell above its
        // column's top, or the box's side)
        internal IEnumerable<(int Steps, int X, int Y, int Z)> HollowDepths()
        {
            var depth = new int[Sx * (maxY - minY + 1) * Sz];
            Array.Fill(depth, -1);
            var queue = new Queue<(int, int, int)>();
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                var top = columns.Top(x, z);
                var side = x == minX || x == maxX || z == minZ || z == maxZ;
                for (var y = minY + 1; y <= maxY; y++)
                {
                    if (columns.Solid(x, y, z) || (!side && y <= top)) continue;
                    depth[Index(x, y, z)] = 0;
                    queue.Enqueue((x, y, z));
                }
            }
            while (queue.Count > 0)
            {
                var (qx, qy, qz) = queue.Dequeue();
                var d = depth[Index(qx, qy, qz)];
                foreach (var (dx, dy, dz) in Steps)
                {
                    int nx = qx + dx, ny = qy + dy, nz = qz + dz;
                    if (!Inside(nx, ny, nz) || depth[Index(nx, ny, nz)] >= 0 || columns.Solid(nx, ny, nz)) continue;
                    depth[Index(nx, ny, nz)] = d + 1;
                    queue.Enqueue((nx, ny, nz));
                }
            }
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                var top = columns.Top(x, z);
                for (var y = minY + 1; y <= Math.Min(top, maxY); y++)
                {
                    if (columns.Solid(x, y, z)) continue;
                    var d = depth[Index(x, y, z)];
                    // An air cell no path reaches is a sealed pocket: report it as unreachable
                    yield return (d < 0 ? int.MaxValue : d, x, y, z);
                }
            }
        }
    }

    /// <summary>The accepted sites of the survey square round the origin; built once per test run (the seed is fixed).</summary>
    private sealed class Survey
    {
        private static Survey? _instance;

        internal readonly List<AnomalySite> Sites = new();
        internal readonly List<(int X, int Z)> Cells = new();
        internal readonly double VerdictMs;
        private readonly Dictionary<(int, int), AnomalySite?> _byCell = new();

        private Survey()
        {
            var watch = Stopwatch.StartNew();
            for (var gx = -SurveyCells; gx <= SurveyCells; gx++)
            for (var gz = -SurveyCells; gz <= SurveyCells; gz++)
            {
                var site = AnomalySites.SiteAt(gx, gz);
                _byCell[(gx, gz)] = site;
                Cells.Add((gx, gz));
                if (site is not null) Sites.Add(site);
            }
            VerdictMs = watch.Elapsed.TotalMilliseconds / Cells.Count;
        }

        internal AnomalySite? SiteAt((int X, int Z) cell) => _byCell[cell];

        internal static Survey Get()
        {
            if (_instance is { } survey && WorldSeed.Value == Seed) return survey;
            return _instance = new Survey();
        }
    }
}
