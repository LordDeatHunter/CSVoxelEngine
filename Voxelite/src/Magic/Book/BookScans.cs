using VoxelEngine.Magic.Arcana;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Discovery;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// The world's book scans: one way in for a begun hold, its completion and an item studied from the menu, for the
/// local player or a server's player. On the authoritative side this is the judgement (<see cref="BookScanRules"/>,
/// the hold's length on the world's own clock through the scanner's <see cref="ScanProgress"/>) and the study it
/// changes; a client runs the same code on its mirror, which is its prediction until the server's study snapshot
/// replaces it. Nothing is ever taken from the scanner. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class BookScans(World world)
{
    /// <summary>The local player's hold, as the judge times it.</summary>
    internal ScanProgress Local { get; } = new();

    /// <summary>The local player's use of the held book (never run on a server).</summary>
    internal BookHold Hold { get; } = new(world);

    /// <summary>The aspects the local player just learned, for the HUD's cards.</summary>
    internal LearnedToasts Learned { get; } = new();

    /// <summary>Raised when a scan of the local player's stood (a hold or an item from the menu).</summary>
    internal event System.Action<ScanTarget, ScanOutcome>? LocalScanned;

    /// <summary>A scan of the local player's stood: its learned aspects get their cards.</summary>
    internal void NoteLocal(in ScanTarget target, ScanOutcome outcome)
    {
        foreach (var orb in outcome.Learned) Learned.Push(orb);
        LocalScanned?.Invoke(target, outcome);
    }

    /// <summary>
    /// The local player studies inventory item <paramref name="itemId"/> through the book's menu: judged here (and
    /// predicted, on a client, which also sends it for its server to judge). The item is kept. Null when refused.
    /// </summary>
    internal ScanOutcome? StudyItem(ushort itemId)
    {
        if (ScanTarget.Item(itemId) is not { } target) return null;
        var player = world.LocalPlayer.LocalContext();
        if (Complete(player, Local, target, 0, out var outcome) != BookScanVerdict.Scanned || outcome == null) return null;
        if (world.IsClientMode)
            world.Intents.RaiseIntent(Networking.WorldIntent.Scan(player.Eye, player.Forward, target, complete: true));
        NoteLocal(target, outcome);
        return outcome;
    }

    /// <summary>What a moment is read from in this world, now.</summary>
    internal MomentScene Scene => new(world.GetChunkManager(), world.Clock.LightingTime, world.WeatherNow);

    /// <summary>The moment to offer <paramref name="player"/> (present and not yet studied), or null.</summary>
    internal ScanTarget? OfferedMoment(PlayerContext player) =>
        Moments.Offered(Scene, player.Eye, player.Forward, player.Inventory.Arcana) is { } id ? ScanTarget.Moment(id) : null;

    /// <summary>What <paramref name="player"/>'s own ray rests on, grown by <paramref name="mobSlack"/> for a mob.</summary>
    internal ScanTarget? Aimed(PlayerContext player, float mobSlack = 0f) =>
        BookScanRules.Aimed(player.Eye, player.Forward, world.GetChunkManager(), world.Mobs, BookConfig.MobMargin + mobSlack);

    /// <summary>
    /// <paramref name="player"/> begins holding the book on <paramref name="target"/> at <paramref name="now"/>:
    /// judged like the completion will be, and the hold's clock started when it stands. <paramref name="mobSlack"/>
    /// is the growth a server allows a remote player's pick.
    /// </summary>
    internal BookScanVerdict Begin(PlayerContext player, ScanProgress progress, in ScanTarget target, double now,
        float mobSlack = 0f)
    {
        var verdict = BookScanRules.Judge(player, target, Scene, world.Mobs, BookConfig.MobMargin + mobSlack);
        if (verdict == BookScanVerdict.Scanned) progress.Start(target.Thing, now);
        else progress.Reset();
        return verdict;
    }

    /// <summary>
    /// <paramref name="player"/>'s hold on <paramref name="target"/> ends as a scan at <paramref name="now"/>: it
    /// stands when the thing is still theirs to scan and the hold begun on it lasted long enough
    /// (<paramref name="slack"/> seconds forgiven), and then their study answers (<see cref="ArcanaStudy.Scan"/>:
    /// new, already studied, or carrying nothing) and the thing is in their Field Guide (<see cref="ScanDiscovery"/>). An
    /// item of the inventory needs no hold. A refusal changes nothing.
    /// </summary>
    internal BookScanVerdict Complete(PlayerContext player, ScanProgress progress, in ScanTarget target, double now,
        out ScanOutcome? outcome, float slack = 0f, float mobSlack = 0f)
    {
        outcome = null;
        var held = target.Kind == ScanTargetKind.Item || progress.Complete(target.Thing, now, slack);
        var verdict = BookScanRules.Judge(player, target, Scene, world.Mobs, BookConfig.MobMargin + mobSlack);
        if (verdict != BookScanVerdict.Scanned) return verdict;
        if (!held) return BookScanVerdict.TooFast;
        outcome = player.Inventory.Arcana.Scan(target.Thing);
        if (outcome.Learned.Count > 0) SizeMana(player);
        // Whatever the study says of it, studied before included: the guide has its page now
        if (ScanDiscovery.Note(player.Inventory, target.Thing)) world.Accounts.FlagInventoryChanged(player);
        return BookScanVerdict.Scanned;
    }

    /// <summary>Sizes <paramref name="player"/>'s mana pool for the aspects they have learned. A client does nothing: its
    /// pool is mirrored from the server's status.</summary>
    internal void SizeMana(PlayerContext player)
    {
        if (world.IsClientMode) return;
        player.Health?.Mana.SetLearnedAspects(player.Inventory.Arcana.LearnedCount);
    }
}
