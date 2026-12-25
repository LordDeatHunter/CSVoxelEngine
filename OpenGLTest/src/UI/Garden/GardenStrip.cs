using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.UI.Garden;

/// <summary>
/// The small HUD strip of a player inside a Lost Garden, GL-free: it slides in with a <see cref="GardenReadout"/> and out
/// without one, its leaves fill one after another as rooms are finished, and a key the player took flies to it before the
/// count goes up. Drawn by <c>GardenStripRenderer</c>. Main thread only.
/// </summary>
public sealed class GardenStrip
{
    private const float SlideRate = 7f;
    private const float PipsPerSecond = 2.2f;
    private const float PopSeconds = 0.35f;

    private readonly List<(Vector3 From, float Elapsed)> _flights = [];
    private float _filled;
    private float _pop = PopSeconds;

    /// <summary>What it shows; while it slides out, what it last showed.</summary>
    public GardenReadout Shown { get; private set; }

    /// <summary>How far it is in: 0 not there, 1 fully.</summary>
    public float Visibility { get; private set; }

    /// <summary>The keys flying to it: where each floated and how far it is on its way, 0 to 1.</summary>
    public IEnumerable<(Vector3 From, float Progress)> Flights
    {
        get
        {
            foreach (var (from, elapsed) in _flights) yield return (from, elapsed / GardenPlayConfig.KeyFlySeconds);
        }
    }

    /// <summary>The size of the key icon against its own: it jumps when a key lands or is spent.</summary>
    public float KeyScale => 1f + 0.35f * MathF.Sin(MathF.PI * MathUtils.Clamp01(_pop / PopSeconds));

    /// <summary>How full the leaf of the <paramref name="index"/>th room is, 0 to 1.</summary>
    public float FillAt(int index) => MathUtils.Clamp01(_filled - index);

    /// <summary>Starts a key flying from <paramref name="worldPosition"/> to the strip.</summary>
    public void FlyKey(Vector3 worldPosition) => _flights.Add((worldPosition, 0f));

    /// <summary>Runs the strip on toward <paramref name="readout"/>, or out of sight without one.</summary>
    public void Update(float deltaTime, GardenReadout? readout)
    {
        for (var i = _flights.Count - 1; i >= 0; i--)
        {
            var elapsed = _flights[i].Elapsed + deltaTime;
            if (elapsed >= GardenPlayConfig.KeyFlySeconds) _flights.RemoveAt(i);
            else _flights[i] = (_flights[i].From, elapsed);
        }
        _pop = MathF.Min(PopSeconds, _pop + deltaTime);

        if (readout is not { } next)
        {
            Visibility = MathUtils.Clamp01(MathUtils.Damp(Visibility, 0f, SlideRate, deltaTime));
            if (Visibility < 0.01f) Visibility = 0f;
            return;
        }
        // Another floor starts at its own count instead of filling up to it
        if (Visibility <= 0f || next.Floor != Shown.Floor || next.Total != Shown.Total)
        {
            _filled = next.Finished;
            Shown = next;
        }
        Visibility = MathUtils.Damp(Visibility, 1f, SlideRate, deltaTime);
        _filled = MathF.Min(next.Finished, _filled + PipsPerSecond * deltaTime);
        // The count waits for a key in flight to land
        var keys = _flights.Count > 0 ? Shown.Keys : next.Keys;
        if (keys != Shown.Keys) _pop = 0f;
        Shown = next with { Keys = keys };
    }
}
