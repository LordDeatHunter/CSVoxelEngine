using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// Where each machine's working parts stand in their cycle, for the looks only (the part pass poses a model's
/// <c>work</c>-driven parts by it): a share 0..1 of one stroke of a trip hammer, a bellows or an assembler, or of one
/// unit of a stamp mill. It follows the machine's real cycle (<see cref="MachineManager.WorkCycle"/>: the stroke clock
/// or the unit's progress, which a client mirrors) at the machine's own pace, so the hammer's head comes down as the
/// real hit lands, and it never jumps: a still network leaves the parts where they stopped, a machine with no work
/// lets the stroke under way run out and rests, and a shown cycle that is off the real one (a client that just
/// arrived, a late snapshot) runs a little faster or slower until they agree. Runs on both sides, every frame. Main
/// thread only.
/// </summary>
public sealed class MachineMotion
{
    // Rebuilt every frame into the spare map, so a machine that is gone drops out without a sweep or an allocation
    private Dictionary<(int X, int Y, int Z), float> _cycles = new();
    private Dictionary<(int X, int Y, int Z), float> _spare = new();

    /// <summary>How far through its work cycle the machine at <paramref name="cell"/> (a structure's anchor) is shown,
    /// 0..1; 0 for a machine at rest and for a cell without one.</summary>
    public float CycleAt((int X, int Y, int Z) cell) => _cycles.GetValueOrDefault(cell);

    /// <summary>One frame: steps every machine of <paramref name="power"/>'s networks (<see cref="Step"/>).</summary>
    internal void Update(float deltaTime, MachineManager machines, ChunkManager chunks, PowerManager power)
    {
        _spare.Clear();
        var networks = power.Networks;
        for (var n = 0; n < networks.Count; n++)
        {
            var network = networks[n];
            foreach (var cell in network.Cells)
            {
                if (!cell.Works) continue;
                var seconds = MachineManager.CycleSeconds(cell.Profile);
                if (seconds <= 0f) continue;
                var cycle = Step(_cycles.GetValueOrDefault(cell.Cell), network.SpeedOf(cell.Cell) / seconds,
                    machines.WorkCycle(cell.Cell, cell.Profile, chunks), deltaTime);
                if (cycle > 0f) _spare[cell.Cell] = cycle;
            }
        }
        (_cycles, _spare) = (_spare, _cycles);
    }

    /// <summary>
    /// The shown cycle one frame on. <paramref name="rate"/> is the machine's pace in cycles a second (0 while its
    /// network stands still) and <paramref name="real"/> its real cycle, 0..1, or null while it has no work. A still
    /// machine keeps its place. A working one runs at its pace, sped up or slowed down within
    /// <see cref="MachineMotionConfig.MaxCatchUpRate"/> and <see cref="MachineMotionConfig.MinCatchUpRate"/> toward the
    /// real cycle by the shorter way round, so it never runs backward. One with no work runs the stroke under way out
    /// and rests at 0; a stroke barely begun (<see cref="BarelyBegun"/>) is let back down instead.
    /// </summary>
    public static float Step(float cycle, float rate, float? real, float deltaTime)
    {
        if (rate <= 0f || deltaTime <= 0f) return cycle;
        var step = rate * deltaTime;
        if (real is not { } target)
        {
            if (cycle < BarelyBegun) return MathF.Max(0f, cycle - step);
            var run = cycle + step;
            return run >= 1f ? 0f : run;
        }

        var error = target - (cycle + step);
        error -= MathF.Round(error);
        var moved = cycle + step + Math.Clamp(error, step * (MachineMotionConfig.MinCatchUpRate - 1f),
            step * (MachineMotionConfig.MaxCatchUpRate - 1f));
        return moved - MathF.Floor(moved);
    }

    /// <summary>The share of a cycle under which a stroke that lost its work is let back down instead of run out: a
    /// shown cycle a frame ahead of the real one must not play a whole stroke after the last unit.</summary>
    public const float BarelyBegun = 0.05f;
}
