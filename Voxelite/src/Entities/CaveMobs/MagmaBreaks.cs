using System;
using System.Collections.Generic;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// Which breakable pieces of the Magma Elemental's arena are cracked or gone (GL-free, authoritative side): the rules,
/// not the cells. A heavy blow cracks the piece it lands on (<see cref="TryCrack"/>); the piece shows its cracks for
/// <see cref="MagmaElementalConfig.BreakCrackSeconds"/>, glowing at the end, and only then falls, so nobody drops
/// without warning; at most <see cref="MagmaElementalConfig.BreakCap"/> of them are cracked or gone at once in a phase,
/// so the fight stays winnable alone; and when the fight resets every one is to be mended (<see cref="MendAll"/>).
/// Each change of a piece's stage is listed in <see cref="Changed"/> for the frame, for whoever writes the cells. A
/// piece is a number here; which cells it is and which blow lands on which piece is the arena's to say.
/// </summary>
public sealed class MagmaBreaks(int pieces)
{
    private readonly MagmaBreakStage[] _stages = new MagmaBreakStage[pieces];
    private readonly float[] _left = new float[pieces];

    /// <summary>The pieces whose stage changed this frame, each with its new stage.</summary>
    public List<(int Piece, MagmaBreakStage Stage)> Changed { get; } = [];

    /// <summary>How many pieces there are.</summary>
    public int Count => _stages.Length;

    /// <summary>The stage of <paramref name="piece"/>.</summary>
    public MagmaBreakStage StageOf(int piece) => _stages[piece];

    /// <summary>How many pieces are cracked, glowing or gone.</summary>
    public int Broken
    {
        get
        {
            var broken = 0;
            foreach (var stage in _stages)
                if (stage != MagmaBreakStage.Whole) broken++;
            return broken;
        }
    }

    /// <summary>
    /// Cracks <paramref name="piece"/> in <paramref name="phase"/>: refused (false) when it is not whole or the
    /// phase's cap of broken pieces is reached.
    /// </summary>
    public bool TryCrack(int piece, int phase)
    {
        if (piece < 0 || piece >= _stages.Length || _stages[piece] != MagmaBreakStage.Whole) return false;
        if (Broken >= MagmaElementalConfig.BreakCap[MagmaElementalConfig.PhaseIndex(phase)]) return false;
        _left[piece] = MagmaElementalConfig.BreakCrackSeconds;
        Set(piece, MagmaBreakStage.Cracked);
        return true;
    }

    /// <summary>One frame: the cracked pieces' clocks run, a piece glows near its end and falls when it is out.</summary>
    public void Update(float deltaTime)
    {
        Changed.Clear();
        for (var piece = 0; piece < _stages.Length; piece++)
        {
            if (_stages[piece] is not (MagmaBreakStage.Cracked or MagmaBreakStage.Glowing)) continue;
            _left[piece] -= deltaTime;
            if (_left[piece] <= 0f) Set(piece, MagmaBreakStage.Gone);
            else if (_left[piece] <= MagmaElementalConfig.BreakGlowSeconds && _stages[piece] == MagmaBreakStage.Cracked)
                Set(piece, MagmaBreakStage.Glowing);
        }
    }

    /// <summary>Whether the pieces have been taken as the world holds them (<see cref="Adopt"/>) since the fight last
    /// began: a fight that starts over, or one a save brought back, finds the deck as it was left.</summary>
    public bool Surveyed { get; set; }

    /// <summary>The fight is over or starts over: every piece that is not whole is whole again (listed in
    /// <see cref="Changed"/>, to be grown back), and the deck is to be surveyed anew when it next begins.</summary>
    public void MendAll()
    {
        Surveyed = false;
        for (var piece = 0; piece < _stages.Length; piece++)
            if (_stages[piece] != MagmaBreakStage.Whole) Set(piece, MagmaBreakStage.Whole);
    }

    /// <summary>Takes <paramref name="piece"/> as found in a loaded world (its cells missing: gone; else whole),
    /// without listing a change: nothing is to be written for it.</summary>
    public void Adopt(int piece, bool gone) => _stages[piece] = gone ? MagmaBreakStage.Gone : MagmaBreakStage.Whole;

    private void Set(int piece, MagmaBreakStage stage)
    {
        _stages[piece] = stage;
        Changed.Add((piece, stage));
    }
}
