using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Electricity;

/// <summary>
/// The low loops of the machines at work, heard close by only: a dynamo its shaft turns, a motor that gets power, an
/// electric furnace that heats, a water wheel, a windmill or a steam engine turning, and every machine a shaft drives while
/// it has work (<see cref="Simulation.Power.MachineManager.WorkCycle"/>), quicker with the speed of its shaft. Read from the speeds, readings and kilns every side has, so a client hears its
/// server's machines with nothing sent; all machines of a kind share one loop (<see cref="HeldLoops"/>). Never built on a
/// headless server. Main thread only.
/// </summary>
internal sealed class MachineHums(World world)
{
    // The machines are looked through this often; the ones found are held every tick between
    private const float SearchSeconds = 0.25f;

    private readonly List<(string Group, Vector3 At, float Range, float Pitch)> _running = [];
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
        foreach (var (group, at, range, pitch) in _running)
            world.Sounds.Hold(group, at, range: range, pitch: pitch);
    }

    private void Search(Vector3 listener)
    {
        _running.Clear();
        foreach (var network in world.Stations.Power.Networks)
        {
            if (network.Speed <= 0f) continue;
            foreach (var cell in network.Cells)
            {
                if (HumOf(cell.Id, cell.Cell) is { } hum) Add(hum, cell.Cell, listener, AudioConfig.MachineHumRangeBlocks);
                else if (LoopOf(cell) is { } loop)
                    Add(loop, cell.Cell, listener,
                        cell.Profile.Kind == PowerKind.Windmill ? AudioConfig.SailsRangeBlocks : AudioConfig.ShaftMachineRangeBlocks,
                        Math.Clamp(network.SpeedOf(cell.Cell), AudioConfig.MachineMinPitch, AudioConfig.MachineMaxPitch));
            }
        }
        foreach (var (anchor, _, state) in world.Stations.Kilns.KilnView())
            if (state.Lit && state.Profile.Electric)
                Add(SfxLibrary.ElectricFurnaceHumGroup, ((int)anchor.X, (int)anchor.Y, (int)anchor.Z), listener, AudioConfig.MachineHumRangeBlocks);
    }

    // A motor something else turns, with no power of its own, does not hum
    private string? HumOf(ushort id, (int X, int Y, int Z) cell) => BlockType.ById[id]?.Electric?.Kind switch
    {
        ElectricKind.Dynamo => SfxLibrary.DynamoHumGroup,
        ElectricKind.Motor when world.Electricity.Networks.ReadingAt(cell) is { Satisfaction: > 0f } => SfxLibrary.MotorHumGroup,
        _ => null,
    };

    // A source's own turning, or a machine's work while it has any; shafts, gearboxes and cranks are silent
    private string? LoopOf(PowerCell cell) => cell.Profile.Kind switch
    {
        PowerKind.WaterWheel => SfxLibrary.MachineWashGroup,
        PowerKind.Windmill => SfxLibrary.MachineSailsGroup,
        PowerKind.SteamEngine => SfxLibrary.MachineSteamGroup,
        PowerKind.Machine when cell.Works && HasWork(cell) => cell.Profile.Machine switch
        {
            MachineKind.Saw => SfxLibrary.MachineSawGroup,
            MachineKind.Crush => SfxLibrary.MachineStampGroup,
            MachineKind.Wash => SfxLibrary.MachineWashGroup,
            _ => SfxLibrary.MachineGearsGroup,
        },
        _ => null,
    };

    private bool HasWork(PowerCell cell) => cell.Profile.Machine == MachineKind.Drive
        || world.Stations.Machines.WorkCycle(cell.Cell, cell.Profile, world.GetChunkManager()) != null;

    private void Add(string group, (int X, int Y, int Z) cell, Vector3 listener, float range, float pitch = 1f)
    {
        var at = new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
        // One more block than the hum carries, so a walk up to it between two searches is no jump
        var reach = range + 1f;
        if (Vector3.DistanceSquared(at, listener) <= reach * reach) _running.Add((group, at, range, pitch));
    }
}
