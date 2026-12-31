using System;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// The local player's use of the held book, GL-free: one right button, read every frame. Held on a thing the study
/// does not have yet (what the look rests on, else the moment on offer), the hold fills over
/// <see cref="BookConfig.ScanSeconds"/> and then scans it; letting go or looking away drains the fill
/// <see cref="BookConfig.UndoFactor"/> times faster. A thing already studied, or carrying nothing, is shown whole at
/// once and never fills. A press on nothing, or a press let go within <see cref="BookConfig.ShortClickSeconds"/>,
/// asks for the book's menu instead (<see cref="TakeMenuRequest"/>). Every begun, completed and dropped hold goes
/// through the world's <see cref="BookScans"/> (the judgement in singleplayer, the prediction on a client, which also
/// raises the scan intents for its server). It writes the holder's <see cref="BookPage"/> and drives the book's page
/// turn and flourish. Owned by <see cref="World"/>'s input side; main thread only.
/// </summary>
internal sealed class BookHold(World world)
{
    // The forgiveness the holder's own clock gets: the fill and the clock sum the same frames in different precision
    private const float LocalSlack = 0.05f;

    // How often the moment on offer is looked for again
    private const float MomentEverySeconds = 0.3f;

    private double _clock;
    private ScanTarget? _target;
    private float _fill;
    private bool _down;
    private bool _spent;
    private bool _begun;
    private bool _menuRequested;
    private float _pressSeconds;
    private float _resultSeconds;
    private bool _turnPending;
    private float _momentAge = MomentEverySeconds;
    private ScanTarget? _moment;
    private string? _judged;
    private ArcanaStudy? _judgedStudy;
    private int _judgedVersion;
    private ScanVerdict _verdict;

    /// <summary>The thing the book is pointed at now (the look's, else the moment on offer), or null.</summary>
    internal ScanTarget? Candidate { get; private set; }

    /// <summary>What the study says of <see cref="Candidate"/>.</summary>
    internal ScanVerdict CandidateVerdict { get; private set; }

    /// <summary>The moment on offer (present, not studied yet), or null.</summary>
    internal ScanTarget? OfferedMoment => _moment;

    /// <summary>The hold's fill, 0..1.</summary>
    internal float Fill => _fill;
    /// <summary>Whether the fill is <see cref="Candidate"/>'s own (not another thing's draining away).</summary>
    internal bool Filling => _fill > 0f && _target?.Thing == Candidate?.Thing;

    /// <summary>The right button, set by the input every frame (false while a screen owns the mouse).</summary>
    internal bool ButtonDown { get; set; }

    /// <summary>Whether a press asked for the menu since the last call; asking clears it.</summary>
    internal bool TakeMenuRequest()
    {
        var requested = _menuRequested;
        _menuRequested = false;
        return requested;
    }

    /// <summary>One frame of the local player's book.</summary>
    internal void Update(float deltaTime)
    {
        var buttonDown = ButtonDown;
        _clock += deltaTime;
        world.Scans.Learned.Update(deltaTime);
        var book = world.Player.Book;
        if (!world.IsPlaying || !HeldBook.IsHeld(world.Inventory))
        {
            Drop();
            _down = false;
            _resultSeconds = 0f;
            _turnPending = false;
            Candidate = null;
            book.Scanning = false;
            book.Page.Clear();
            return;
        }

        var player = world.LocalPlayer.LocalContext();
        var study = world.Inventory.Arcana;
        RefreshMoment(deltaTime, player);
        var aimed = world.Scans.Aimed(player);
        Candidate = aimed is { } seen && VerdictOf(study, seen.Thing) == ScanVerdict.New ? aimed : _moment ?? aimed;
        CandidateVerdict = Candidate is { } candidate ? VerdictOf(study, candidate.Thing) : ScanVerdict.CarriesNothing;

        var pressed = buttonDown && !_down;
        var released = !buttonDown && _down;
        _down = buttonDown;
        if (pressed)
        {
            _pressSeconds = 0f;
            _spent = Candidate == null;
            _menuRequested |= Candidate == null;
        }
        if (buttonDown) _pressSeconds += deltaTime;
        // A short click scans nothing: it opens the menu
        if (released && !_spent && _pressSeconds < BookConfig.ShortClickSeconds) _menuRequested = true;

        var wanted = buttonDown && !_spent && CandidateVerdict == ScanVerdict.New ? Candidate : null;
        StepFill(deltaTime, player, wanted);
        // A scan that just stood changes what the prompt says of the thing this very frame
        if (Candidate is { } judged) CandidateVerdict = VerdictOf(study, judged.Thing);
        book.Scanning = _begun && wanted != null;
        StepPage(deltaTime, book);
    }

    // What the study says of a thing, kept until the thing or the study changes (asked every frame)
    private ScanVerdict VerdictOf(ArcanaStudy study, string thing)
    {
        if (_judged == thing && _judgedVersion == study.Version && ReferenceEquals(_judgedStudy, study)) return _verdict;
        _judged = thing;
        _judgedStudy = study;
        _judgedVersion = study.Version;
        return _verdict = study.Judge(thing).Verdict;
    }

    // The fill rises on the thing the hold was begun on, drains on anything else, and a drained hold begins anew
    private void StepFill(float deltaTime, PlayerContext player, ScanTarget? wanted)
    {
        var step = deltaTime / BookConfig.ScanSeconds;
        if (wanted is { } target && _begun && _target?.Thing == target.Thing)
        {
            _target = target;
            _fill += step;
            if (_fill >= 1f) Complete(player, target);
            return;
        }
        if (_fill > 0f || _begun)
        {
            _fill = MathF.Max(0f, _fill - step * BookConfig.UndoFactor);
            if (_fill <= 0f) Drop();
            return;
        }
        if (wanted is { } next) Begin(player, next);
    }

    private void Begin(PlayerContext player, in ScanTarget target)
    {
        if (world.Scans.Begin(player, world.Scans.Local, target, _clock) != BookScanVerdict.Scanned) return;
        _target = target;
        _begun = true;
        _resultSeconds = 0f;
        _turnPending = false;
        if (world.IsClientMode) world.Intents.RaiseIntent(WorldIntent.Scan(player.Eye, player.Forward, target, complete: false));
    }

    private void Complete(PlayerContext player, in ScanTarget target)
    {
        var verdict = world.Scans.Complete(player, world.Scans.Local, target, _clock, out var outcome, LocalSlack);
        if (world.IsClientMode) world.Intents.RaiseIntent(WorldIntent.Scan(player.Eye, player.Forward, target, complete: true));
        _begun = false;
        _fill = 0f;
        _spent = true;
        if (verdict != BookScanVerdict.Scanned || outcome == null) return;
        _resultSeconds = BookConfig.ResultSeconds;
        _turnPending = outcome.Verdict == ScanVerdict.New;
        if (outcome.Learned.Count > 0) world.Player.Book.Flourish(outcome.Learned[0].Aspect.ColorSrgb);
        world.Scans.NoteLocal(target, outcome);
    }

    // A hold given up: the clock is dropped here and, connected, on the server
    private void Drop()
    {
        _fill = 0f;
        if (!_begun) return;
        _begun = false;
        world.Scans.Local.Reset();
        if (!world.IsClientMode) return;
        var player = world.LocalPlayer.LocalContext();
        world.Intents.RaiseIntent(WorldIntent.ScanCancel(player.Eye, player.Forward));
    }

    // What the left page shows: a finished scan until its page turns, else the hold, else the thing looked at
    private void StepPage(float deltaTime, Player.Posing.BookPose book)
    {
        var page = book.Page;
        if (_resultSeconds > 0f && _target is { } written)
        {
            _resultSeconds -= deltaTime;
            page.Show(written, 1f, BookPageNote.Written);
            if (_turnPending && _resultSeconds <= BookConfig.PageTurnSeconds)
            {
                _turnPending = false;
                book.TurnPage();
            }
            if (_resultSeconds <= 0f) page.Clear();
            return;
        }
        if (_begun && _target is { } held)
        {
            page.Show(held, _fill, BookPageNote.Scanning);
            return;
        }
        if (Candidate is not { } candidate || CandidateVerdict == ScanVerdict.New)
        {
            page.Clear();
            return;
        }
        page.Show(candidate, 1f, CandidateVerdict == ScanVerdict.AlreadyScanned ? BookPageNote.Studied : BookPageNote.Nothing);
    }

    private void RefreshMoment(float deltaTime, PlayerContext player)
    {
        _momentAge += deltaTime;
        if (_momentAge < MomentEverySeconds) return;
        _momentAge = 0f;
        _moment = world.Scans.OfferedMoment(player);
    }
}
