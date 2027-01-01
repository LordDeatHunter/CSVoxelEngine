using System;
using System.Numerics;
using VoxelEngine.Items;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The server's view of one player's glider: its client reports it open with each state, judged once the state's move is.
/// A report needs a glider worn by a living body on foot and out of water, health that has not dropped since the report
/// before (a blow folds the glider), a rest since the last fold (half of <see cref="GlideConfig.ReopenSeconds"/>, for the
/// link's jitter), no height gained, and a drop the glider allows: its steepest sink, plus one catch of a fall
/// (<see cref="GlideConfig.ServerCatchBlocks"/>), so a claim made by a body that just falls runs out. A refused report
/// leaves no glide and is answered with <see cref="NetMessage.GlideRefused"/>. An accepted one holds the fall
/// (<see cref="ServerPlayer.ObserveAcceptedState"/>), keeps the hands busy and is shown to the others. Main thread only.
/// </summary>
public sealed class GlideClaim
{
    private double _foldedAt = double.NegativeInfinity;
    // How much farther the body may drop now
    private float _dropBudget;
    // The lowest the eye has been since it opened: a glide never comes back over it
    private float _lowestY;
    private int _health;

    /// <summary>Whether the glider is open as the server accepted it.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>
    /// Judges a report made at server time <paramref name="now"/>, <paramref name="gap"/> seconds after the one before,
    /// by a body the state moved from the eye <paramref name="from"/> to <paramref name="to"/>, that wears
    /// <paramref name="wing"/> (null for none it may use) and has <paramref name="health"/> left. Returns false when it is
    /// refused.
    /// </summary>
    public bool Judge(bool reported, double now, double gap, Vector3 from, Vector3 to, bool inWater, GlideProfile? wing,
        int health)
    {
        var hurt = health < _health;
        _health = health;
        var accepted = !reported
                       || (wing != null && !hurt && !inWater && (IsOpen ? GoesOn(gap, from, to, wing) : Opens(now, to)));
        var open = reported && accepted;
        if (IsOpen && !open) _foldedAt = now;
        IsOpen = open;
        return accepted;
    }

    /// <summary>Forgets the glide (a teleport): the next report starts afresh.</summary>
    public void Clear() => IsOpen = false;

    private bool Opens(double now, Vector3 at)
    {
        _dropBudget = GlideConfig.ServerCatchBlocks;
        _lowestY = at.Y;
        return now - _foldedAt >= GlideConfig.ReopenSeconds * 0.5;
    }

    private bool GoesOn(double gap, Vector3 from, Vector3 to, GlideProfile wing)
    {
        if (to.Y > _lowestY + GlideConfig.ServerRiseSlackBlocks) return false;
        _lowestY = MathF.Min(_lowestY, to.Y);
        _dropBudget = MathF.Min(_dropBudget, GlideConfig.ServerCatchBlocks)
                      + wing.DiveSink * GlideConfig.ServerSinkSlack * MathF.Max(0f, (float)gap) - (from.Y - to.Y);
        return _dropBudget >= 0f;
    }
}
