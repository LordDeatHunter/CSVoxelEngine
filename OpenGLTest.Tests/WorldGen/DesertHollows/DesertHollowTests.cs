using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.Funky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.DesertHollows;

/// <summary>The desert hollows' rules (<see cref="DesertHollowSites"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DesertHollowTests : IDisposable
{
    public DesertHollowTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    // The first hollow with a raised rim and the first with a level one
    private static List<DesertHollow> Hollows()
    {
        var hollows = new List<DesertHollow>();
        for (var gx = -8; gx < 8 && hollows.Count < 2; gx++)
        for (var gz = -8; gz < 8 && hollows.Count < 2; gz++)
            if (DesertHollowSites.SiteAt(gx, gz) is { } hollow && !hollows.Exists(h => h.IsRaised == hollow.IsRaised))
                hollows.Add(hollow);
        Assert.Equal(2, hollows.Count);
        return hollows;
    }

    [Fact]
    public void AHollowHangsTogetherAcrossItsChunksAndCanBeWalkedOutOf()
    {
        foreach (var hollow in Hollows())
        {
            var rock = new HollowRock(hollow);
            rock.AssertGrounded();
            foreach (var room in hollow.Rooms) rock.AssertWalksOut((int)MathF.Round(room.X), (int)MathF.Round(room.Z));
        }
    }

    [Fact]
    public void AHollowLiesInDryRedDesertAndALonePointAnswersWhatItsColumnHolds()
    {
        var points = new List<(int X, int Z)>();
        foreach (var hollow in Hollows())
        {
            Assert.True(DesertZones.RedGroundAt(hollow.X, hollow.Z), $"the hollow at ({hollow.X}, {hollow.Z}) is not on red ground");
            foreach (var room in hollow.Rooms)
                Assert.Equal(Biome.Desert, TerrainGenerator.BiomeAt(hollow.X + room.X, hollow.Z + room.Z));
            Assert.False(DryTowerSites.IsNear(hollow.X, hollow.Z, hollow.Reach / 2f), "a dry tower's slope lies in the hollow");
            for (var step = -hollow.Reach; step <= hollow.Reach; step += 13)
            {
                Assert.False(TerrainGenerator.IsWaterColumn(hollow.X + step, hollow.Z, GroundPoints.HeightAt(hollow.X + step, hollow.Z)));
                points.Add((hollow.X + step, hollow.Z + step / 2));
            }
        }
        // With nothing known yet, so the answer is the point's own
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var heights = points.ConvertAll(p => GroundPoints.HeightAt(p.X, p.Z));
        for (var i = 0; i < points.Count; i++)
        {
            var (x, z) = points[i];
            Assert.Equal(TreeGenerator.HeightAt(x, z), heights[i]);
        }
    }

    // The rock of a hollow as its chunk columns hold it, the untouched land round it included
    private sealed class HollowRock
    {
        private const int Rows = 128;
        private readonly DesertHollow _hollow;
        private readonly int _side;
        private readonly bool[,,] _solid;

        internal HollowRock(DesertHollow hollow)
        {
            _hollow = hollow;
            _side = 2 * hollow.Reach + 1;
            _solid = new bool[_side, Rows, _side];
            for (var x = 0; x < _side; x++)
            for (var z = 0; z < _side; z++)
            {
                var (worldX, worldZ) = (hollow.X - hollow.Reach + x, hollow.Z - hollow.Reach + z);
                var column = ColumnCache.Get(worldX >> Chunk.SizeShift, worldZ >> Chunk.SizeShift);
                var i = ((worldX & Chunk.SizeMask) << Chunk.SizeShift) | (worldZ & Chunk.SizeMask);
                var banded = column.Funky is { } bands && bands.Solid[i] != UInt128.Zero;
                for (var y = 0; y < Rows; y++)
                    _solid[x, y, z] = banded
                        ? FunkyColumns.IsSolid(column.Funky!.Base[i], column.Funky.Solid[i], hollow.BandBase + y)
                        : hollow.BandBase + y <= column.Heights[i];
            }
        }

        // Every solid cell joins the ground by its faces
        internal void AssertGrounded()
        {
            var reached = new bool[_side, Rows, _side];
            var queue = new Queue<(int X, int Y, int Z)>();
            void Visit(int x, int y, int z)
            {
                if (x < 0 || y < 0 || z < 0 || x >= _side || y >= Rows || z >= _side || !_solid[x, y, z] || reached[x, y, z]) return;
                reached[x, y, z] = true;
                queue.Enqueue((x, y, z));
            }
            for (var x = 0; x < _side; x++)
            for (var z = 0; z < _side; z++)
                Visit(x, 0, z);
            while (queue.TryDequeue(out var c))
            {
                Visit(c.X - 1, c.Y, c.Z);
                Visit(c.X + 1, c.Y, c.Z);
                Visit(c.X, c.Y - 1, c.Z);
                Visit(c.X, c.Y + 1, c.Z);
                Visit(c.X, c.Y, c.Z - 1);
                Visit(c.X, c.Y, c.Z + 1);
            }
            var floating = new List<(int X, int Row, int Z)>();
            for (var x = 0; x < _side; x++)
            for (var y = 0; y < Rows; y++)
            for (var z = 0; z < _side; z++)
                if (_solid[x, y, z] && !reached[x, y, z]) floating.Add((x - _hollow.Reach, y, z - _hollow.Reach));
            Assert.True(floating.Count == 0,
                $"rock floats in the hollow at ({_hollow.X}, {_hollow.Z}): {string.Join(' ', floating)}");
        }

        // From the floor at an offset from the middle, one-block steps up lead to the edge of the hollow's box
        internal void AssertWalksOut(int offsetX, int offsetZ)
        {
            var start = (X: offsetX + _hollow.Reach, Y: _hollow.DatumRow - (int)MathF.Round(_hollow.CleftFloor) + 1,
                Z: offsetZ + _hollow.Reach);
            // A room at the ramp's foot may lie on its lowest step
            if (!Stands(start.X, start.Y, start.Z)) start.Y++;
            Assert.True(Stands(start.X, start.Y, start.Z), $"no floor in the room at {offsetX}, {offsetZ} of the hollow at ({_hollow.X}, {_hollow.Z})");
            var seen = new HashSet<(int, int, int)> { start };
            var queue = new Queue<(int X, int Y, int Z)>();
            queue.Enqueue(start);
            var highest = start.Y;
            while (queue.TryDequeue(out var at))
            {
                highest = Math.Max(highest, at.Y);
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    var (x, z) = (at.X + dx, at.Z + dz);
                    if (x < 0 || z < 0 || x >= _side || z >= _side) return;
                    // A step up needs room over the head to jump
                    var y = at.Y + 1 < Rows - 2 && !_solid[at.X, at.Y + 2, at.Z] && Stands(x, at.Y + 1, z) ? at.Y + 1
                        : _solid[x, at.Y, z] || _solid[x, at.Y + 1, z] ? -1 : at.Y;
                    while (y > 0 && !_solid[x, y - 1, z]) y--;
                    if (y > 0 && seen.Add((x, y, z))) queue.Enqueue((x, y, z));
                }
            }
            Assert.Fail($"no way out of the room at {offsetX}, {offsetZ} of the hollow at ({_hollow.X}, {_hollow.Z}):"
                        + $" row {highest} of {_hollow.DatumRow} is the highest reached");
        }

        private bool Stands(int x, int y, int z) => _solid[x, y - 1, z] && !_solid[x, y, z] && !_solid[x, y + 1, z];
    }
}
