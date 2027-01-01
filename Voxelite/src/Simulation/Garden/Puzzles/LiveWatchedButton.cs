using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The watched buttons at play. Each goes in with the same click. The one the statues look at solves the room and stays in.
/// Any other, a decoy, stirs the ground round it (<see cref="GardenConfig.DecoyTellSeconds"/>), out of which a few
/// thornlings jump, and comes up again. It calls no more while one of its last still lives, and those leave no loot, so
/// pressing it over and over is worth nothing; nor does it keep anybody from the right one. Once the room is solved the decoys
/// are dead. None of that is remembered: a load has every decoy up. In a garden saved before there were decoys the button
/// under its tuft is laid bare and the decoys are set round it as soon as somebody is near.
/// </summary>
internal sealed class LiveWatchedButton(GardenPuzzleRoom room) : LivePuzzle(room)
{
    private const byte Up = 0;

    /// <summary>The state of a button that is down.</summary>
    internal const byte Pressed = 1;

    // The cells round a button, those beside it first, each step of a ring far from the one before
    private static readonly (int DU, int DV)[] Round =
    [
        (1, 0), (-1, 1), (0, -1), (1, 1), (-1, 0), (1, -1), (0, 1), (-1, -1),
        (2, 0), (-2, 1), (0, -2), (1, 2), (-2, -1), (2, -1), (0, 2), (-1, -2),
    ];
    private const int Beside = 8;

    // What a button that is down still has to do; the right one's is never used
    private sealed class Decoy
    {
        internal float Down;
        internal float Tell;
        internal List<GardenCell> Called { get; } = [];
    }

    private readonly Decoy[] _decoys = Array.ConvertAll(new Decoy[room.Pieces.Count], _ => new Decoy());

    private int Right => Room.Answer[0];

    public override bool TakesUse(int piece) => true;

    public override void Use(int piece, bool sneaking, IPuzzleStage stage)
    {
        var cell = Room.Pieces[piece][0];
        var decoy = _decoys[piece];
        if (piece == Right)
        {
            stage.Sound("garden_pull_stone", cell);
            Solve();
            return;
        }
        // Something else may stand there in an old garden: a torch somebody left
        if (decoy.Down > 0f || !stage.TryGetBlock(cell, out var block) || block != GardenPuzzleBlocks.Button) return;
        stage.Sound("garden_pull_stone", cell);
        decoy.Down = GardenConfig.DecoyDownSeconds;
        if (decoy.Called.Exists(stage.HasThornling)) return;
        Call(cell, decoy, stage);
    }

    public override void Tick(float deltaTime, IPuzzleStage stage)
    {
        foreach (var decoy in _decoys)
        {
            decoy.Down = MathF.Max(0f, decoy.Down - deltaTime);
            if (decoy.Tell <= 0f) continue;
            decoy.Tell -= deltaTime;
            if (IsSolved)
            {
                decoy.Tell = 0f;
                foreach (var at in decoy.Called) stage.ReleaseThornling(at);
            }
            else if (decoy.Tell <= 0f)
                foreach (var at in decoy.Called) stage.WakeThornling(at);
        }
    }

    public override void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks)
    {
        for (var i = 0; i < _decoys.Length; i++)
            looks.Add((Room.Pieces[i][0], GardenPuzzleBlocks.Button, _decoys[i].Down > 0f || (IsSolved && i == Right) ? Pressed : Up));
    }

    // What an old garden has there: the tuft over its one button, another tuft, a few crumbs or nothing
    public override bool MayReplace(ushort standing, ushort look) =>
        standing == look || standing == GardenPuzzleBlocks.ButtonHidden || standing == GardenPuzzleBlocks.Tuft
        || standing == GardenPuzzleBlocks.Crumbs || standing == BlockType.Air;

    // Hides them in the free ground round the button, never under somebody's feet
    private void Call(GardenCell button, Decoy decoy, IPuzzleStage stage)
    {
        decoy.Called.Clear();
        var wanted = Random.Shared.Next(GardenConfig.LeastDecoyThornlings, GardenConfig.MostDecoyThornlings + 1);
        var first = Random.Shared.Next(Beside);
        for (var i = 0; i < Round.Length && decoy.Called.Count < wanted; i++)
        {
            var (du, dv) = Round[i < Beside ? (first + i) % Beside : i];
            var at = button with { U = button.U + du, V = button.V + dv };
            if (!Room.Room.FreeArea.Holds(at.U, at.V) || !stage.TryGetBlock(at, out var block) || block != BlockType.Air
                || stage.IsBodyIn(at) || stage.HasThornling(at)) continue;
            stage.HideThornling(at, dropsLoot: false);
            decoy.Called.Add(at);
        }
        if (decoy.Called.Count == 0) return;
        decoy.Tell = GardenConfig.DecoyTellSeconds;
        stage.Sound("garden_rustle", decoy.Called[0]);
    }
}
