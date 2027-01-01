using VoxelEngine.Interaction;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Book;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// A player's book scans on the server: the three scan intents replayed through the world's own
/// <see cref="BookScans"/> for that player, with the hold timed on the server's clock
/// (<see cref="ServerPlayer.Scanning"/>, <see cref="BookConfig.ServerSlackSeconds"/> forgiven) and a mob picked along
/// the player's own ray (grown by <see cref="BookConfig.ServerMobSlack"/>, since a mob moves between a mirror and the
/// world). The others see the gesture; the scanner's study goes back to it after every completion. Main thread only.
/// </summary>
internal static class BookScanReplay
{
    /// <summary>A hold begun: judged, the clock started, the scanning pose shown.</summary>
    internal static bool Start(World world, ServerPlayer player, in WorldIntent intent, double now)
    {
        if (TargetOf(world, player, intent) is not { } target
            || world.Scans.Begin(player.Context, player.Scanning, target, now, BookConfig.ServerMobSlack) != BookScanVerdict.Scanned)
        {
            player.Scanning.Reset();
            return false;
        }
        player.NoteAction(NetPlayerAction.BookScan);
        return true;
    }

    /// <summary>A hold completed (or an item studied): judged, the study changed when it stands, and the study sent
    /// back either way (with the inventory when it is refused, for the guide page the client opened too soon). The others
    /// see the page turn for something new, the flourish for an aspect learned.</summary>
    internal static bool Complete(World world, ServerPlayer player, in WorldIntent intent, double now)
    {
        player.StudyDirty = true;
        ScanOutcome? outcome = null;
        var scanned = TargetOf(world, player, intent) is { } target
                      && world.Scans.Complete(player.Context, player.Scanning, target, now, out outcome,
                          BookConfig.ServerSlackSeconds, BookConfig.ServerMobSlack) == BookScanVerdict.Scanned;
        player.InventoryChanged |= !scanned;
        player.Scanning.Reset();
        player.NoteAction(outcome switch
        {
            { Verdict: ScanVerdict.New, Learned.Count: > 0 } => NetPlayerAction.BookLearned,
            { Verdict: ScanVerdict.New } => NetPlayerAction.BookPage,
            _ => NetPlayerAction.BookLower,
        });
        return scanned;
    }

    /// <summary>A hold let go.</summary>
    internal static bool Cancel(ServerPlayer player)
    {
        player.Scanning.Reset();
        player.NoteAction(NetPlayerAction.BookLower);
        return true;
    }

    // The thing the intent names, read from the server's own world: the block in the named cell, the mob on the
    // player's own ray, the moment or item by its number
    private static ScanTarget? TargetOf(World world, ServerPlayer player, in WorldIntent intent)
    {
        switch ((ScanTargetKind)intent.Slot)
        {
            case ScanTargetKind.Block:
                return ScanTarget.Block(WholeBlock.IdAt(world.GetChunkManager(), intent.X, intent.Y, intent.Z, out _),
                    intent.X, intent.Y, intent.Z);
            case ScanTargetKind.Mob:
                return world.Scans.Aimed(player.Context, BookConfig.ServerMobSlack) is { Kind: ScanTargetKind.Mob } mob ? mob : null;
            case ScanTargetKind.Moment:
                return Moments.At(intent.Recipe) is { } id ? ScanTarget.Moment(id) : null;
            default:
                return ScanTarget.Item(intent.Recipe);
        }
    }
}
