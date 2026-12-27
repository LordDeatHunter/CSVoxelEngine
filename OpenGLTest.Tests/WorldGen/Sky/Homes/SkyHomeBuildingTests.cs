using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Content.Structures;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky.Homes;

/// <summary>
/// The sky people's buildings as built: from the path outside its way in a visitor's body walks, hops and climbs to every
/// chest, hearth, bed and drying rack of a home whose doors stand open, the sky dries what hangs on a rack, and the miller's windmill turns the quern whichever way the home
/// is turned.
/// </summary>
public sealed class SkyHomeBuildingTests
{
    // Where the template's north-west bottom corner stands, clear of the flat ground's own cells
    private const int At = 4;
    private static readonly Vector3 Body = new(0.3f, 0.9f, 0.3f);
    private const float Hop = 1.2f;
    private const float Fine = 1f / 16f;

    public SkyHomeBuildingTests() => TestContent.EnsureLoaded();

    public static TheoryData<string> Homes() => new(StructureRegistry.Of(StructureKind.SkyHome)
        .Where(t => Furniture(t).Any()).Select(t => t.Name));

    static SkyHomeBuildingTests() => TestContent.EnsureLoaded();

    // The template's chests, hearths, beds and drying racks
    private static IEnumerable<(int X, int Y, int Z)> Furniture(StructureTemplate t)
    {
        for (var y = 0; y < t.Height; y++)
        for (var x = 0; x < t.Size; x++)
        for (var z = 0; z < t.Size; z++)
        {
            var cell = t.CellAt(0, x, y, z);
            if (cell <= 0 || BlockType.ById[StructureCell.BlockOf(cell)] is not { } type) continue;
            if (type.Chest != null || type.Drying != null || type.Name is "kettle_hearth" or "sky_quilt") yield return (x, y, z);
        }
    }

    private static ChunkManager Built(StructureTemplate t, int turns, int groundY)
    {
        using var layout = JsonDocument.Parse($$"""
            { "floor": { "top": {{groundY}}, "thickness": 40 },
              "structures": [ { "name": "{{t.Name}}", "pos": [{{At}}, {{groundY + 1 - t.GroundLayer}}, {{At}}], "turns": {{turns}} } ] }
            """);
        var manager = new ChunkManager(null!) { WorldSource = new TestWorldSource(TestWorldLayout.Parse(layout.RootElement)) };
        for (var cx = -1; cx <= 2; cx++)
        for (var cy = -2; cy <= 3; cy++)
        for (var cz = -1; cz <= 2; cz++)
            manager.QueueChunk(new Vector3(cx, cy, cz));
        return manager;
    }

    /// <summary>A rack found at a home works: nothing of the building stands over it, and it stands on something.</summary>
    [Theory]
    [MemberData(nameof(Homes))]
    public void AHomesDryingRacksStandInTheOpen(string name)
    {
        var t = StructureRegistry.Of(StructureKind.SkyHome).Single(s => s.Name == name);
        const int ground = 20;
        var manager = Built(t, 0, ground);
        var originY = ground + 1 - t.GroundLayer;
        foreach (var (x, y, z) in Furniture(t))
        {
            if (BlockType.ById[StructureCell.BlockOf(t.CellAt(0, x, y, z))]!.Drying == null) continue;
            Assert.Equal(DryingAir.Dry, DryingRules.AirAt(manager, WeatherState.Clear, At + x, originY + y, At + z));
            Assert.True(y > 0 && BlockType.IsSolid(StructureCell.BlockOf(t.CellAt(0, x, y - 1, z))), $"{name}: a rack stands on nothing");
        }
    }

    [Theory]
    [MemberData(nameof(Homes))]
    public void AVisitorReachesEverythingInAHome(string name)
    {
        var t = StructureRegistry.Of(StructureKind.SkyHome).Single(s => s.Name == name);
        const int ground = 20;
        var manager = Built(t, 0, ground);
        // The doors stand open
        for (var x = At; x < At + t.Size; x++)
        for (var z = At; z < At + t.Size; z++)
        for (var y = 0; y < 48; y++)
            if (BlockType.OpenableById[manager.GetBlockGlobal(x, y, z)])
                manager.ChunkAt(x, y, z)!.SetBlockRaw(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask, BlockType.Air, 0);

        var from = t.Home!.Entrance(0) is { } way ? (X: At + way.X, Z: At + way.Z) : (X: At + t.Half, Z: At - 1);
        var reached = Walk(manager, from.X, ground + 1f, from.Z);
        var hidden = 0;
        foreach (var (x, y, z) in Furniture(t))
        {
            var at = new Vector3(At + x + 0.5f, ground + 1 - t.GroundLayer + y + 0.5f, At + z + 0.5f);
            if (reached.Any(p => Vector3.Distance(p + new Vector3(0f, 1.6f, 0f), at) < 2.7f)) continue;
            // Only a chest under the floor may be out of sight: somebody hid it
            Assert.True(BlockType.ById[StructureCell.BlockOf(t.CellAt(0, x, y, z))]!.Chest != null
                        && t.CellAt(0, x, y + 1, z) is > 0 and var lid && BlockType.IsSolid(StructureCell.BlockOf(lid)), $"{name}: nobody gets to ({x}, {y}, {z})");
            hidden++;
        }
        Assert.InRange(hidden, 0, 1);
    }

    // Every spot (feet, column middles) a body gets to from one: level, up a hop, down a drop, up a ladder
    private static List<Vector3> Walk(ChunkManager manager, int x, float y, int z)
    {
        bool Fits(Vector3 feet) => !BoxSweep.IsColliding(feet + new Vector3(0f, Body.Y + 0.01f, 0f), Body, manager);
        bool Climbs(Vector3 feet) => BlockType.IsClimbable(manager.GetBlockGlobal((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Y + 0.1f), (int)MathF.Floor(feet.Z)));
        Vector3 Settled(Vector3 feet)
        {
            for (var fell = 0f; fell < 6f && !Climbs(feet) && Fits(feet - new Vector3(0f, Fine, 0f)); fell += Fine) feet.Y -= Fine;
            return feet;
        }

        var start = Settled(new Vector3(x + 0.5f, y, z + 0.5f));
        Assert.True(Fits(start), "the path begins in a wall");
        var open = new Queue<Vector3>([start]);
        var seen = new HashSet<(int, int, int)>();
        var reached = new List<Vector3>();
        while (open.TryDequeue(out var feet))
        {
            if (feet.X < 0 || feet.Z < 0 || feet.X > 40 || feet.Z > 40) continue;
            if (!seen.Add(((int)MathF.Floor(feet.X), (int)MathF.Round(feet.Y / Fine), (int)MathF.Floor(feet.Z)))) continue;
            reached.Add(feet);
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                for (var up = 0f; up <= Hop; up += Fine)
                {
                    var over = feet + new Vector3(0f, up, 0f);
                    if (!Fits(over)) break;
                    // Halfway first, so nobody slips between two posts
                    if (!Fits(over + new Vector3(dx * 0.5f, 0f, dz * 0.5f)) || !Fits(over + new Vector3(dx, 0f, dz))) continue;
                    open.Enqueue(Settled(over + new Vector3(dx, 0f, dz)));
                    break;
                }
            if (!Climbs(feet)) continue;
            for (var up = Fine; up <= 1f && Fits(feet + new Vector3(0f, up, 0f)); up += Fine)
                if (up > 0.9f || !Climbs(feet + new Vector3(0f, up, 0f))) open.Enqueue(feet + new Vector3(0f, up, 0f));
            for (var down = Fine; down <= 1f && Fits(feet - new Vector3(0f, down, 0f)); down += Fine)
                if (down > 0.9f) open.Enqueue(feet - new Vector3(0f, down, 0f));
        }

        return reached;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheMillersWindmillTurnsTheQuernWhicheverWayTheHomeFaces(int turns)
    {
        var mill = StructureRegistry.Of(StructureKind.SkyHome).Single(s => s.Name == "sky_home_mill");
        var manager = Built(mill, turns, 20);
        var power = new PowerManager();
        // Nothing but the sweep finds a network the world made
        for (var t = 0f; t < 2f * PowerConfig.SweepSeconds; t += 0.25f) power.Update(0.25f, manager, authoritative: true);

        var quern = ContentRegistry.RequireBlock("quern").Id;
        var found = 0;
        for (var x = At; x < At + mill.Size; x++)
        for (var z = At; z < At + mill.Size; z++)
        for (var y = 18; y < 48; y++)
        {
            if (manager.GetBlockGlobal(x, y, z) != quern) continue;
            found++;
            Assert.True(new[] { (x + 1, y, z), (x - 1, y, z), (x, y, z + 1), (x, y, z - 1) }.Any(n => power.SpeedAt(n) > 0f),
                $"nothing turns the quern after {turns} turns");
        }
        Assert.Equal(1, found);
    }
}
