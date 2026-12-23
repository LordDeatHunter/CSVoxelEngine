using System;
using System.Numerics;
using VoxelEngine.Rendering.Overlays.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus;

/// <summary>What the full-screen loading overlay is announcing.</summary>
public enum LoadingScreenKind
{
    /// <summary>A world is streaming in: spinner, caption and progress bar.</summary>
    Loading,

    /// <summary>A world is being saved and closed: spinner and caption, no bar.</summary>
    Saving,
}

/// <summary>
/// State of the loading screen shown while a world streams in (and the short "Saving..." frame
/// of a save and quit). Owned by <see cref="Program"/>, which drives <see cref="Update"/> from
/// the world's load progress and readiness; <see cref="LoadingScreenRenderer"/>
/// only reads it. A load that timed out still reports ready, so the bar completes either way.
/// The shown progress eases toward the real one and never moves backwards, so a load whose
/// progress estimate dips never makes the bar jump back. Once complete the picture stays whole for
/// <see cref="HudConfig.LoadingCoveredFrames"/> world frames and then its tiles vanish over
/// <see cref="LoadingMosaicConfig.RevealSeconds"/> (<see cref="LoadingMosaic"/>), showing the game behind it.
/// </summary>
public sealed class LoadingScreenView
{
    private float _revealTimer;
    private int _coveredFrames;
    // A still of the reveal for a scenario's shot: the reveal stops here instead of running
    private float? _heldAt;

    public LoadingScreenKind Kind { get; private set; }

    public string WorldName { get; private set; } = "";

    public string Caption { get; private set; } = "";

    /// <summary>The snapshot drawn behind the card (the world being loaded's <c>backdrop.png</c>); null draws the
    /// plain background: a new world, a server.</summary>
    public string? BackdropPath { get; private set; }

    /// <summary>The bar's fill, 0..1; never decreases between two <see cref="Begin"/> calls.</summary>
    public float ShownProgress { get; private set; }

    /// <summary>True once the world reported itself loaded; the bar is full from then on.</summary>
    public bool Complete { get; private set; }

    /// <summary>True from the first step of the reveal on: the picture's tiles are going and the game shows where they were.</summary>
    public bool IsRevealing { get; private set; }

    /// <summary>How far the reveal is, 0 (the whole picture) to 1 (every tile gone); 0 until <see cref="IsRevealing"/>.</summary>
    public float RevealProgress { get; private set; }

    /// <summary>Opacity of the card (title, spinner, bar): 1 until the reveal, gone early in it.</summary>
    public float CardAlpha => LoadingMosaic.CardAlpha(RevealProgress);

    /// <summary>
    /// True when there is nothing left to draw: before any <see cref="Begin"/> (so a storeless
    /// world never shows the overlay), after <see cref="Finish"/>, and once the reveal has run.
    /// </summary>
    public bool IsFinished { get; private set; } = true;

    /// <summary>Starts a fresh screen over <paramref name="backdropPath"/>: empty bar, whole picture, not finished.</summary>
    public void Begin(LoadingScreenKind kind, string worldName, string caption, string? backdropPath)
    {
        BackdropPath = backdropPath;
        Retitle(worldName, caption);
        Kind = kind;
        ShownProgress = 0f;
        Complete = false;
        IsRevealing = false;
        RevealProgress = 0f;
        IsFinished = false;
        _revealTimer = 0f;
        _coveredFrames = 0;
        _heldAt = null;
    }

    /// <summary>Makes the reveal stop at <paramref name="progress"/> and stay there until the next <see cref="Begin"/> or
    /// <see cref="Finish"/>, for a still of it (a scenario's shot); null lets it run.</summary>
    public void HoldRevealAt(float? progress) => _heldAt = progress is { } p ? MathUtils.Clamp01(p) : null;

    /// <summary>Changes what the running screen says (a server answered with its world's name); the picture and the bar stay.</summary>
    public void Retitle(string worldName, string caption)
    {
        WorldName = worldName;
        Caption = caption;
    }

    /// <summary>
    /// Eases the bar toward <paramref name="targetProgress"/> (monotone, never past the target)
    /// and, once <paramref name="complete"/>, fills it and advances the reveal. The reveal's clock takes at most
    /// <see cref="LoadingMosaicConfig.MaxStepSeconds"/> of a frame, so a slow frame never skips it.
    /// </summary>
    public void Update(float targetProgress, bool complete, float deltaTime)
    {
        var target = MathUtils.Clamp01(targetProgress);
        var eased = MathUtils.Damp(ShownProgress, target, HudConfig.LoadingProgressDampRate, deltaTime);
        ShownProgress = MathF.Max(ShownProgress, MathF.Min(target, eased));

        if (!complete || IsFinished)
            return;

        Complete = true;
        ShownProgress = 1f;
        if (_coveredFrames < HudConfig.LoadingCoveredFrames)
        {
            _coveredFrames++;
            return;
        }

        IsRevealing = true;
        if (_heldAt is { } held)
        {
            RevealProgress = held;
            return;
        }
        _revealTimer += Math.Clamp(deltaTime, 0f, LoadingMosaicConfig.MaxStepSeconds);
        RevealProgress = MathUtils.Clamp01(_revealTimer / LoadingMosaicConfig.RevealSeconds);
        if (RevealProgress >= 1f)
            IsFinished = true;
    }

    /// <summary>Ends the screen at once, with no reveal (an aborted open, or a save that has finished).</summary>
    public void Finish()
    {
        IsRevealing = false;
        RevealProgress = 1f;
        IsFinished = true;
    }
}

/// <summary>
/// Pure screen layout of the loading screen in canvas units (origin top-left, Y down), plus the
/// spinner's animation as a pure function of the window clock. Wall time goes in rather than a
/// per-frame step, so a hitching frame never stalls the spinner. No GL and no time source.
/// </summary>
public static class LoadingScreenLayout
{
    public const float SpinnerRadius = 28f;
    /// <summary>Stroke width of the spinner's ring and arc.</summary>
    public const float SpinnerThickness = 4f;

    /// <summary>Brightness of the faint full ring the arc runs along.</summary>
    public const float SpinnerTrackBrightness = 0.15f;

    public static Vector2 BarSize => new(640f, 22f);

    /// <summary>The card behind the title, the spinner, the caption, the bar and the percentage.</summary>
    public static UiRect Card(Vector2 screenSize)
    {
        var top = TitleTop(screenSize) - 40f;
        var bottom = PercentTop(screenSize) + 56f;
        var width = BarSize.X + 96f;
        return UiRect.FromTopLeft(new Vector2(screenSize.X * 0.5f - width * 0.5f, top), new Vector2(width, bottom - top));
    }

    public static Vector2 BarCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f, screenSize.Y * 0.5f + 60f);

    public static Vector2 SpinnerCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f, screenSize.Y * 0.5f - 40f);

    /// <summary>The world-name title's box above the spinner: the bar's width, room for two lines.</summary>
    public static UiRect TitleRect(Vector2 screenSize)
    {
        var bottom = SpinnerCenter(screenSize).Y - SpinnerRadius - 16f;
        var top = TitleTop(screenSize) - 12f;
        return UiRect.FromTopLeft(new Vector2(screenSize.X * 0.5f - BarSize.X * 0.5f, top),
            new Vector2(BarSize.X, bottom - top));
    }

    /// <summary>Top edge of the world-name title, above the spinner.</summary>
    public static float TitleTop(Vector2 screenSize) =>
        SpinnerCenter(screenSize).Y - SpinnerRadius - 90f;

    /// <summary>Top edge of the caption, between the spinner and the bar.</summary>
    public static float CaptionTop(Vector2 screenSize) =>
        BarCenter(screenSize).Y - BarSize.Y * 0.5f - 44f;

    /// <summary>Top edge of the percentage text under the bar.</summary>
    public static float PercentTop(Vector2 screenSize) =>
        BarCenter(screenSize).Y + BarSize.Y * 0.5f + 14f;

    /// <summary>
    /// Where the spinner is in its revolution, in [0, 1): the fractional part of
    /// <paramref name="time"/> over <see cref="HudConfig.LoadingSpinnerPeriodSeconds"/>.
    /// </summary>
    public static float SpinnerPhase(double time)
    {
        var turns = time / HudConfig.LoadingSpinnerPeriodSeconds;
        var phase = (float)(turns - Math.Floor(turns));
        // A fraction just under 1 can round up to exactly 1 as a float; that is the next turn's 0.
        return phase >= 1f ? 0f : phase;
    }

    /// <summary>The point <paramref name="turns"/> of a revolution around the spinner ring, starting at the top and
    /// running clockwise (Y is down); any real number, so a point behind the head may go below zero.</summary>
    public static Vector2 SpinnerPoint(Vector2 screenSize, float turns)
    {
        var angle = turns * MathF.Tau;
        return SpinnerCenter(screenSize) + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * SpinnerRadius;
    }

    /// <summary>
    /// Brightness of the spinner's arc <paramref name="behindTurns"/> of a revolution behind its head: 1 at the head,
    /// a smoothstep down to 0 at <see cref="HudConfig.LoadingSpinnerTailTurns"/> and 0 past it, so the arc holds a bright
    /// head and its tail dissolves into the track rather than ending on an edge.
    /// </summary>
    public static float ArcBrightness(float behindTurns)
    {
        if (behindTurns <= 0f) return 1f;
        var t = behindTurns / HudConfig.LoadingSpinnerTailTurns;
        if (t >= 1f) return 0f;
        return 1f - t * t * (3f - 2f * t);
    }
}
