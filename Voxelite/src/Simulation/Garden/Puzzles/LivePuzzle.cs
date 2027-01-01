using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The living part of one puzzle room (<see cref="IGardenPuzzle.Wake"/>), kept by <see cref="GardenPuzzles"/>. The
/// authoritative side runs it: a player's right-click on a piece is a <see cref="Use"/>, a body coming onto one a
/// <see cref="Step"/>, and <see cref="Tick"/> comes every frame somebody is near. What it remembers is a few bytes
/// (<see cref="Capture"/>), the same ones in a save and on the wire; whatever only lasts a moment, like a wrong flower's
/// sulk, stays out of them, so a reload never lands in the middle of it. A client's copy is only ever set by
/// <see cref="Restore"/>. What the pieces look like is said, not done (<see cref="Looks"/>): the manager writes the blocks,
/// also in a chunk that was away when the puzzle changed.
/// </summary>
public abstract class LivePuzzle(GardenPuzzleRoom room)
{
    /// <summary>The puzzle as it was laid out.</summary>
    public GardenPuzzleRoom Room { get; } = room;

    /// <summary>Whether it is solved. A solved puzzle takes no more uses or steps and never goes back.</summary>
    public bool IsSolved { get; private set; }

    /// <summary>Raised whenever what <see cref="Capture"/> gives changed.</summary>
    internal event Action? Changed;

    /// <summary>Whether a right-click on the piece is the puzzle's. Asked on a client too, whose server then decides.</summary>
    public virtual bool TakesUse(int piece) => false;

    /// <summary>A player right-clicked the piece, <paramref name="sneaking"/> or not. A piece that is a statue is used
    /// whenever its hands were, whatever <see cref="TakesUse"/> says.</summary>
    public virtual void Use(int piece, bool sneaking, IPuzzleStage stage) { }

    /// <summary>A player's body came onto the piece: into one of its cells or on top of one.</summary>
    public virtual void Step(int piece, IPuzzleStage stage) { }

    /// <summary>Whether a petrified key in restoring water on the piece would turn back into the room's small key. Asked on
    /// a client too, for the show.</summary>
    public virtual bool WantsKey(int piece) => false;

    /// <summary>A petrified key turned back on a piece that wanted one.</summary>
    public virtual void TakeKey() { }

    /// <summary>Time passes with a player near.</summary>
    public virtual void Tick(float deltaTime, IPuzzleStage stage) { }

    /// <summary>Time passes near a client's player, whose copy only plays on what it was told. Never changes what
    /// <see cref="Capture"/> gives.</summary>
    public virtual void Mirror(float deltaTime) { }

    /// <summary>Adds what its cells should show: each is written wherever the cell holds something else that
    /// <see cref="MayReplace"/> allows, the block with another state for one.</summary>
    public virtual void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks) { }

    /// <summary>Whether a look may take the place of the block standing in its cell. By itself a puzzle only ever changes a
    /// block's state, and leaves a cell alone whose block somebody took.</summary>
    public virtual bool MayReplace(ushort standing, ushort look) => standing == look;

    /// <summary>What a panel of the piece shows now (<see cref="GardenPanel.Piece"/>).</summary>
    public virtual GardenIcon FaceOf(int piece) => GardenIcon.Digit0;

    /// <summary>What it remembers beyond being solved; empty at its start.</summary>
    protected virtual byte[] CaptureOwn() => [];

    /// <summary>Takes back what <see cref="CaptureOwn"/> gave, or anything else a file or a frame may hold; false, with
    /// nothing changed, for what this puzzle can never remember.</summary>
    protected virtual bool RestoreOwn(ReadOnlySpan<byte> own) => own.IsEmpty;

    /// <summary>The puzzle's state: one byte for solved, then the kind's own.</summary>
    internal byte[] Capture() => [(byte)(IsSolved ? 1 : 0), .. CaptureOwn()];

    /// <summary>Takes back a <see cref="Capture"/>; false, with nothing changed, when it is none of this puzzle's.</summary>
    internal bool Restore(ReadOnlySpan<byte> state)
    {
        if (state.IsEmpty || state[0] > 1 || !RestoreOwn(state[1..])) return false;
        IsSolved = state[0] == 1;
        return true;
    }

    /// <summary>Whether it is as it was laid out, so there is nothing to save or send.</summary>
    internal bool IsUntouched => !IsSolved && CaptureOwn().Length == 0;

    /// <summary>The puzzle is solved, for good.</summary>
    protected void Solve()
    {
        if (IsSolved) return;
        IsSolved = true;
        NoteChange();
    }

    /// <summary>What it remembers moved on: it is saved and sent again.</summary>
    protected void NoteChange() => Changed?.Invoke();
}
