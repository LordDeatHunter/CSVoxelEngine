using System;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The server's own clock of a player's raised blade, which decides how charged a heavy blow may be: it starts when the
/// client raises the blade (<see cref="NetIntentKind.HeavyCharge"/>) and ends when it lowers it or any attack lands. The
/// client's claim counts only as far as this clock had time for it, so a blow never raised is an uncharged one. GL-free.
/// </summary>
public sealed class BladeCharge
{
    // From the top of the wind-up, where a charging blade holds, down to the blow: time that charges nothing
    private static readonly float StrikeSeconds =
        (PlayerModel.SwordImpactProgress(SwordSwing.Heavy) - PlayerModel.SwordChargeHoldProgress)
        * PlayerModel.SwordDuration(SwordSwing.Heavy);

    private double _raisedAt;
    // The raised blade's item, 0 with none up
    private ushort _bladeId;

    /// <summary>The player raised <paramref name="blade"/> at <paramref name="now"/>; raising it again starts over.</summary>
    public void Raise(Item blade, double now)
    {
        _bladeId = blade.Id;
        _raisedAt = now;
    }

    /// <summary>The blade came down, struck or not.</summary>
    public void Lower() => _bladeId = 0;

    /// <summary>
    /// The share of a full charge a heavy blow of <paramref name="blade"/> landing at <paramref name="now"/> has: the
    /// <paramref name="claimed"/> one, at most what the time since the blade went up allows, with
    /// <paramref name="slackSeconds"/> of network jitter forgiven.
    /// </summary>
    public float ShareAt(Item blade, float claimed, double now, double slackSeconds)
    {
        if (blade.Heavy == null || blade.Id != _bladeId) return 0f;
        var charged = (float)(now - _raisedAt + slackSeconds) - StrikeSeconds * Combat.SwordPace(blade);
        return Math.Clamp(claimed, 0f, blade.Heavy.ShareOf(charged));
    }
}
