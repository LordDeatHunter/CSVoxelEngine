using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Simulation.Dungeons.Readouts;

namespace VoxelEngine.UI.Dungeons;

/// <summary>
/// The HUD strip of a player inside a dungeon, GL-free: it slides in with a <see cref="DungeonReadout"/> and out without
/// one, its pieces crack one after another as they fall, its door, boss and keys jump when they change, and a key the
/// player took flies to it before the count goes up. Laid out by <see cref="DungeonStripLayout"/>, drawn by
/// <c>DungeonStripRenderer</c>. Main thread only.
/// </summary>
public sealed class DungeonStrip
{
    private const float GonePast = 0.01f;

    private readonly List<(Vector3 From, float Elapsed)> _flights = [];
    private float _placeAge = HudConfig.DungeonPopSeconds;
    private float _doorAge = HudConfig.DungeonPopSeconds;
    private float _bossAge = HudConfig.DungeonPopSeconds;
    private float _keyAge = HudConfig.DungeonPopSeconds;

    /// <summary>What it shows; while it slides out, what it last showed.</summary>
    public DungeonReadout Shown { get; private set; }

    /// <summary>How far it is in: 0 not there, 1 fully.</summary>
    public float Visibility { get; private set; }

    /// <summary>Seconds it has run, for what moves all the time.</summary>
    public float Time { get; private set; }

    /// <summary>The rows <see cref="DungeonReadout.Main"/> and <see cref="DungeonReadout.Extra"/> as shown.</summary>
    public DungeonTally Main { get; } = new();

    /// <inheritdoc cref="Main"/>
    public DungeonTally Extra { get; } = new();

    /// <summary>The size of the door, the boss and the key against their own: each jumps when it changes.</summary>
    public float DoorScale => Jump(_doorAge);

    /// <inheritdoc cref="DoorScale"/>
    public float BossScale => Jump(_bossAge);

    /// <inheritdoc cref="DoorScale"/>
    public float KeyScale => Jump(_keyAge);

    /// <summary>How brightly the place is lit: 1 just reached, 0 at rest.</summary>
    public float PlaceGlow => 1f - MathUtils.Clamp01(_placeAge / HudConfig.DungeonPopSeconds);

    /// <summary>The keys flying to it: where each floated and how far it is on its way, 0 to 1.</summary>
    public IEnumerable<(Vector3 From, float Progress)> Flights
    {
        get
        {
            foreach (var (from, elapsed) in _flights) yield return (from, elapsed / GardenPlayConfig.KeyFlySeconds);
        }
    }

    /// <summary>Starts a key flying from <paramref name="worldPosition"/> to the strip.</summary>
    public void FlyKey(Vector3 worldPosition) => _flights.Add((worldPosition, 0f));

    /// <summary>Runs the strip on toward <paramref name="readout"/>, or out of sight without one.</summary>
    public void Update(float deltaTime, DungeonReadout? readout)
    {
        Time += deltaTime;
        _placeAge += deltaTime;
        _doorAge += deltaTime;
        _bossAge += deltaTime;
        _keyAge += deltaTime;
        for (var i = _flights.Count - 1; i >= 0; i--)
        {
            var elapsed = _flights[i].Elapsed + deltaTime;
            if (elapsed >= GardenPlayConfig.KeyFlySeconds) _flights.RemoveAt(i);
            else _flights[i] = (_flights[i].From, elapsed);
        }

        if (readout is not { } next)
        {
            Visibility = MathUtils.Clamp01(MathUtils.Damp(Visibility, 0f, HudConfig.DungeonStripSlideRate, deltaTime));
            if (Visibility < GonePast) Visibility = 0f;
            return;
        }

        // Another place starts as it stands instead of cracking up to it
        if (Visibility <= 0f || next.Theme != Shown.Theme || next.Place != Shown.Place)
        {
            if (Visibility > 0f) _placeAge = 0f;
            Main.Reset(next.Main);
            Extra.Reset(next.Extra);
            Shown = next;
        }
        Visibility = MathUtils.Damp(Visibility, 1f, HudConfig.DungeonStripSlideRate, deltaTime);
        Main.Follow(next.Main, deltaTime);
        Extra.Follow(next.Extra, deltaTime);
        if (next.Door != Shown.Door) _doorAge = 0f;
        if (next.Boss != Shown.Boss) _bossAge = 0f;
        // The count waits for a key in flight to land
        var keys = _flights.Count > 0 && next.Keys > Shown.Keys ? Shown.Keys : next.Keys;
        if (keys != Shown.Keys) _keyAge = 0f;
        Shown = next with { Keys = keys };
    }

    private static float Jump(float age) =>
        1f + 0.35f * MathF.Sin(MathF.PI * MathUtils.Clamp01(age / HudConfig.DungeonPopSeconds));
}
