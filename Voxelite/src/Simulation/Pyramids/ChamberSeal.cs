using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Simulation.Pyramids;

/// <summary>
/// The slab in a burial chamber's doorway while its pharaoh is fought, on the authoritative side. Shut, all nine cells
/// stand at once and are kept standing; opened, they go row by row from the floor, as fast as the slab is seen to rise
/// (<see cref="Effects.Pyramid.ChamberSealShow"/>). Its blocks carry the <c>fightSeal</c> flag, so no save ever holds one,
/// and what the world remembers of a pyramid says nothing of it. Main thread only.
/// </summary>
internal sealed class ChamberSeal(BurialChamber chamber, TowerBlockWriter writer)
{
    private bool _shut;
    // Seconds since it began to open, and the first cell still to go
    private float _opening;
    private int _next = int.MaxValue;

    /// <summary>Whether the doorway is free: the slab is neither down nor on its way up.</summary>
    internal bool IsOpen => !_shut && _next >= chamber.SlabCells.Count;

    /// <summary>Whether every cell of the doorway is loaded, so the slab can stand.</summary>
    internal bool IsLoaded
    {
        get
        {
            foreach (var cell in chamber.SlabCells)
                if (!writer.TryRead(cell.X, cell.Y, cell.Z, out _)) return false;
            return true;
        }
    }

    internal void Shut()
    {
        _shut = true;
        Stand();
    }

    internal void Open()
    {
        if (!_shut) return;
        _shut = false;
        _opening = 0f;
        _next = 0;
    }

    internal void Update(float deltaTime)
    {
        if (_shut)
        {
            // Again every frame: a chunk that left and came back lost its part of the slab
            Stand();
            return;
        }
        _opening += deltaTime;
        for (; !IsOpen; _next++)
        {
            var cell = chamber.SlabCells[_next];
            // The slab's lower edge has passed the row
            if (_opening < cell.Row * PharaohFightConfig.SlabLiftSeconds / BurialChamber.SlabRows) return;
            // An unloaded cell was saved without its block
            if (writer.TryClear(cell.X, cell.Y, cell.Z, cell.Block) == TowerWriteResult.Capped) return;
        }
    }

    private void Stand()
    {
        foreach (var cell in chamber.SlabCells)
            if (writer.TryRead(cell.X, cell.Y, cell.Z, out var block) && block != cell.Block)
                writer.TryReplace(cell.X, cell.Y, cell.Z, block, cell.Block, 0);
    }
}
