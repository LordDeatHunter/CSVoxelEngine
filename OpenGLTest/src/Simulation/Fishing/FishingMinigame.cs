using System;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// The reel minigame a bite starts, GL-free and deterministic for its random source: a marker on a bar from -1 (the
/// left end) to +1 (the right end), starting at 0 in the middle of the highlighted zone
/// (±<see cref="FishingConfig.ZoneHalfWidth"/>). The fish pulls the marker toward one end with <see cref="Pull"/> (which
/// grows with its size, <see cref="PullOf"/>), turning to a fresh random side now and then; holding left pushes it left
/// and holding right pushes it right. Inside the zone the catch fills (<see cref="Progress"/>, full after
/// <see cref="FishingConfig.CatchSeconds"/>); outside it the outside timer runs (<see cref="OutsideSeconds"/>, draining
/// back while inside). The marker leaving the bar snaps the line (<see cref="FishingOutcome.Snapped"/>), the timer
/// reaching <see cref="FishingConfig.OutsideLimitSeconds"/> lets the fish go (<see cref="FishingOutcome.Escaped"/>), and a
/// full catch lands it (<see cref="FishingOutcome.Caught"/>). Only the authoritative side steps it; a client draws the
/// server's numbers (<see cref="FishingBarState"/>).
/// </summary>
public sealed class FishingMinigame
{
    private readonly Random _random;
    private float _turnIn;

    /// <summary>A minigame against a fish pulling at <paramref name="pull"/> (bar units per second squared), its pull's side
    /// and turns rolled from <paramref name="random"/>.</summary>
    public FishingMinigame(float pull, Random random)
    {
        Pull = pull;
        _random = random;
        PullSide = random.Next(2) == 0 ? -1 : 1;
        _turnIn = NextTurn();
    }

    /// <summary>How hard the fish pulls, bar units per second squared.</summary>
    public float Pull { get; }

    /// <summary>Which end the fish pulls toward now: -1 left, +1 right.</summary>
    public int PullSide { get; private set; }

    /// <summary>The marker's place on the bar, -1..1 while playing (past an end once the line snapped).</summary>
    public float Marker { get; private set; }

    /// <summary>The marker's speed along the bar, bar units per second.</summary>
    public float Velocity { get; private set; }

    /// <summary>How long the marker has been out of the zone, net of what it drained back inside, in seconds.</summary>
    public float OutsideSeconds { get; private set; }

    /// <summary>How far the catch has filled, 0..1.</summary>
    public float Progress { get; private set; }

    /// <summary>Whether the game is still on, or how it ended.</summary>
    public FishingOutcome Outcome { get; private set; } = FishingOutcome.Playing;

    /// <summary>Whether the marker is inside the highlighted zone.</summary>
    public bool InZone => MathF.Abs(Marker) <= FishingConfig.ZoneHalfWidth;

    /// <summary>The pull of a fish whose body is <paramref name="bodyHeight"/> blocks tall: a bigger fish pulls harder.</summary>
    public static float PullOf(float bodyHeight) =>
        FishingConfig.PullBase + FishingConfig.PullPerBlock * MathF.Max(0f, bodyHeight);

    /// <summary>Steps the game <paramref name="deltaTime"/> seconds with the buttons held as given; nothing once it ended.</summary>
    public void Step(float deltaTime, bool left, bool right)
    {
        if (Outcome != FishingOutcome.Playing || deltaTime <= 0f) return;

        _turnIn -= deltaTime;
        if (_turnIn <= 0f)
        {
            PullSide = _random.Next(2) == 0 ? -1 : 1;
            _turnIn = NextTurn();
        }

        var push = (right ? 1f : 0f) - (left ? 1f : 0f);
        Velocity += (Pull * PullSide + FishingConfig.PlayerPush * push) * deltaTime;
        Velocity *= MathF.Exp(-FishingConfig.MarkerDamping * deltaTime);
        Marker += Velocity * deltaTime;

        if (MathF.Abs(Marker) > 1f)
        {
            Outcome = FishingOutcome.Snapped;
            return;
        }

        if (InZone)
        {
            OutsideSeconds = MathF.Max(0f, OutsideSeconds - FishingConfig.OutsideRecoverRate * deltaTime);
            Progress = MathF.Min(1f, Progress + deltaTime / FishingConfig.CatchSeconds);
            if (Progress >= 1f) Outcome = FishingOutcome.Caught;
            return;
        }

        OutsideSeconds += deltaTime;
        if (OutsideSeconds >= FishingConfig.OutsideLimitSeconds) Outcome = FishingOutcome.Escaped;
    }

    /// <summary>What a client draws of the game now.</summary>
    public FishingBarState State => new(Marker, OutsideSeconds / FishingConfig.OutsideLimitSeconds, Progress, PullSide,
        Outcome);

    private float NextTurn() => FishingConfig.PullTurnMinSeconds
        + (float)_random.NextDouble() * (FishingConfig.PullTurnMaxSeconds - FishingConfig.PullTurnMinSeconds);
}
