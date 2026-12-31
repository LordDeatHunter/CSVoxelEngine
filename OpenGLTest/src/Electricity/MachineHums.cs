using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Electricity;

/// <summary>
/// The low hum of the electric machines at work, heard close by only: a dynamo its shaft turns, a motor that gets power
/// and an electric furnace that heats. Read from the speeds, readings and kilns every side has, so a client hears its
/// server's machines with nothing sent; all machines of a kind share one loop (<see cref="HeldLoops"/>). Never built on a
/// headless server. Main thread only.
/// </summary>
internal sealed class MachineHums(World world)
{
    // The machines are looked through this often; the ones found are held every tick between
    private const float SearchSeconds = 0.25f;

    private readonly List<(string Group, Vector3 At)> _running = [];
    private float _searchIn;

    /// <summary>One frame of the hums near <paramref name="listener"/>.</summary>
    internal void Tick(float deltaTime, Vector3 listener)
    {
        _searchIn -= deltaTime;
        if (_searchIn <= 0f)
        {
            _searchIn = SearchSeconds;
            Search(listener);
        }
        foreach (var (group, at) in _running)
            world.Sounds.Hold(group, at, range: AudioConfig.MachineHumRangeBlocks);
    }

    private void Search(Vector3 listener)
    {
        _running.Clear();
        foreach (var network in world.Stations.Power.Networks)
        {
            if (network.Speed <= 0f) continue;
            foreach (var cell in network.Cells)
                if (HumOf(cell.Id, cell.Cell) is { } group) Add(group, cell.Cell, listener);
        }
        foreach (var (anchor, _, state) in world.Stations.Kilns.KilnView())
            if (state.Lit && state.Profile.Electric)
                Add(SfxLibrary.ElectricFurnaceHumGroup, ((int)anchor.X, (int)anchor.Y, (int)anchor.Z), listener);
    }

    // A motor something else turns, with no power of its own, does not hum
    private string? HumOf(ushort id, (int X, int Y, int Z) cell) => BlockType.ById[id]?.Electric?.Kind switch
    {
        ElectricKind.Dynamo => SfxLibrary.DynamoHumGroup,
        ElectricKind.Motor when world.Electricity.Networks.ReadingAt(cell) is { Satisfaction: > 0f } => SfxLibrary.MotorHumGroup,
        _ => null,
    };

    private void Add(string group, (int X, int Y, int Z) cell, Vector3 listener)
    {
        var at = new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
        // One more block than the hum carries, so a walk up to it between two searches is no jump
        const float reach = AudioConfig.MachineHumRangeBlocks + 1f;
        if (Vector3.DistanceSquared(at, listener) <= reach * reach) _running.Add((group, at));
    }
}
