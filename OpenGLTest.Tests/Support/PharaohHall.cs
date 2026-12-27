using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Status;

namespace VoxelEngine.Tests.Support;

/// <summary>A hall the size of a burial chamber, walls, pillars and all, with a risen pharaoh before its far wall, its fight
/// run through the cave manager the way the world ticks it, on dice of its own.</summary>
internal sealed class PharaohHall
{
    /// <summary>The seconds of one tick.</summary>
    public const float Step = 0.05f;
    private const int Half = 10;

    public PharaohHall(int seed = 7, bool wake = true, int players = 1)
    {
        TestContent.EnsureLoaded();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Chunks = MobTestWorld.WideFloor(stone);
        for (var a = -1; a <= Half * 2 + 1; a++)
        for (var c = -Half - 1; c <= Half + 1; c++)
        {
            var wall = a is -1 or Half * 2 + 1 || Math.Abs(c) == Half + 1;
            var pillar = Math.Abs(c) == 6 && a is 3 or 7 or 11 or 15;
            if (wall || pillar)
                for (var y = 1; y <= 9; y++) Set(a, y, c, stone);
        }
        Mobs = new CaveMobManager(null, null, null, mummyType: EntityRegistry.Require(Mummy.EntityName),
            pharaohType: EntityRegistry.Require(Pharaoh.EntityName));
        // The door in the wall at x = -4, the throne far down the hall
        Arena = new PharaohArena(new Vector3(-4f, 1f, 8.5f), Vector3.UnitX, Half * 2 + 1, Half + 0.5f, 9f);
        Pharaoh = Mobs.SpawnPharaoh(Arena.PointAt(17f, 0f) + new Vector3(0f, PyramidMobConfig.PharaohHeight * 0.5f, 0f), 0f)!;
        Pharaoh.Enter(Arena);
        Pharaoh.Combat!.Random = new Random(seed);
        if (wake) Pharaoh.Wake(players);
    }

    public ChunkManager Chunks { get; }
    public CaveMobManager Mobs { get; }
    public Pharaoh Pharaoh { get; }
    public PharaohArena Arena { get; }
    public DropManager Drops { get; } = new();

    /// <summary>Everybody the manager is told of.</summary>
    public List<IMobTarget> Targets { get; } = [];

    /// <summary>Puts a block at a cell of the hall: so far in from the door's wall, up from the floor's own layer and across
    /// from the middle.</summary>
    public void Set(int along, int up, int across, ushort id)
    {
        var (x, z) = (along - 4, across + 8);
        Chunks.Chunks[new Vector3(x >> 4, 0, z >> 4)].SetBlockRaw(x & 15, up, z & 15, id, 0);
    }

    /// <summary>Somebody new standing in the hall, <paramref name="up"/> blocks over its floor.</summary>
    public StubTarget Join(float along, float across, float up = 0f, bool effects = false)
    {
        var target = new StubTarget(EyeAt(along, across, up)) { Effects = effects ? new StatusEffectSet() : null };
        Targets.Add(target);
        return target;
    }

    /// <summary>The eye of somebody standing there.</summary>
    public Vector3 EyeAt(float along, float across, float up = 0f) =>
        Arena.PointAt(along, across) + new Vector3(0f, Camera.EyeHeight + up, 0f);

    /// <summary>One tick.</summary>
    public void Tick() => Mobs.Update(Step, Chunks, Drops, Targets);

    /// <summary>Runs for so long, calling <paramref name="each"/> after every tick; stops when it returns true, and says
    /// whether it did.</summary>
    public bool Run(float seconds, Func<bool>? each = null)
    {
        for (var t = 0f; t < seconds; t += Step)
        {
            Tick();
            if (each?.Invoke() == true) return true;
        }
        return false;
    }

    /// <summary>A blow of <paramref name="damage"/> from a point, billed as the world bills one; what it did.</summary>
    public int Shoot(int damage, Vector3 from)
    {
        var before = Pharaoh.Health;
        Pharaoh.TakeDamage(Pharaoh.ScaleDamage(damage, from));
        return before - Pharaoh.Health;
    }
}
