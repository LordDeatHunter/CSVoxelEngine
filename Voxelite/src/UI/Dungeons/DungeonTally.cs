using System;
using VoxelEngine.Simulation.Dungeons.Readouts;

namespace VoxelEngine.UI.Dungeons;

/// <summary>One row of the dungeon strip as it is shown: it follows its <see cref="DungeonRow"/> one piece after another,
/// so several that fell at once crack in turn. GL-free.</summary>
public sealed class DungeonTally
{
    private float _done;

    /// <summary>The row it follows.</summary>
    public DungeonRow Row { get; private set; }

    /// <summary>How far piece <paramref name="index"/> is broken, 0 whole to 1 done with.</summary>
    public float BreakOf(int index) => MathUtils.Clamp01(_done - index);

    /// <summary>How many pieces are done with so far.</summary>
    public int Done => (int)_done;

    /// <summary>The break of the piece that is breaking now, 0 while none is.</summary>
    public float Breaking => _done - Done;

    /// <summary>Shows <paramref name="row"/> as it stands.</summary>
    internal void Reset(DungeonRow row)
    {
        Row = row;
        _done = row.Done;
    }

    /// <summary>Moves on toward <paramref name="row"/>; a piece made whole again (a yeti moved in, a mummy found) is whole
    /// at once.</summary>
    internal void Follow(DungeonRow row, float deltaTime)
    {
        if (row.Piece != Row.Piece || !Row.IsShown)
        {
            Reset(row);
            return;
        }
        Row = row;
        _done = MathF.Min(row.Done, _done + HudConfig.DungeonPiecesPerSecond * deltaTime);
    }
}
