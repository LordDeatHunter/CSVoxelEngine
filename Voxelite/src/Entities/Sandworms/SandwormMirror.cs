using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// What a client's copy of the worm knows instead of running the brain: the phase, the head velocity it dead-reckons
/// along and the point and yaw of the set piece the server sent, and the sand points it works out from them. A ridge, a
/// ring, a tail slam and a call's mounds are laid out from that point and yaw alone, so the copy marks and erupts the very points the
/// server bills. GL-free.
/// </summary>
internal sealed class SandwormMirror
{
    private readonly List<Vector3> _marks = [];
    private readonly List<Vector3> _bursts = [];
    private SandRidge? _ridge;
    private SandRing? _ring;
    private bool _entered;
    private bool _slamLanded;
    // A call's mounds have yet to break open; only a call that is telegraphed has any
    private bool _mounds;

    /// <summary>The server's phase.</summary>
    public SandwormPhase Phase { get; private set; } = SandwormPhase.Thump;

    /// <summary>Seconds since this copy heard of the phase.</summary>
    public float PhaseSeconds { get; private set; }

    /// <summary>The head's velocity.</summary>
    public Vector3 Velocity { get; set; }

    /// <summary>The server's <see cref="SandwormBrain.SurfacePoint"/>.</summary>
    public Vector3 SurfacePoint { get; private set; }

    /// <summary>The server's <see cref="SandwormBrain.SurfaceYaw"/>.</summary>
    public float SurfaceYaw { get; private set; }

    /// <summary>The server's <see cref="SandwormBrain.AimPoint"/>.</summary>
    public Vector3 AimPoint { get; private set; }

    /// <summary>The server's <see cref="SandwormBrain.Telegraph"/>.</summary>
    public float Telegraph { get; private set; }

    /// <summary>The sand points marked this frame.</summary>
    public IReadOnlyList<Vector3> Marks => _marks;

    /// <summary>The sand points that erupted this frame.</summary>
    public IReadOnlyList<Vector3> Bursts => _bursts;

    /// <summary>Takes the server's phase; a change restarts the phase clock.</summary>
    public void TakePhase(SandwormPhase phase)
    {
        if (phase == Phase) return;
        Phase = phase;
        PhaseSeconds = 0f;
        _entered = true;
    }

    /// <summary>Takes the point and yaw the server sent, how near the blow is (0..1) and the far point it aims at.</summary>
    public void TakeTarget(Vector3 point, float yaw, float telegraph, Vector3 aim)
    {
        AimPoint = aim;
        SurfacePoint = point;
        SurfaceYaw = yaw;
        Telegraph = telegraph;
    }

    /// <summary>The server sent no point this snapshot.</summary>
    public void ClearTarget() => Telegraph = 0f;

    /// <summary>One frame of the clock and of whatever is running. A ridge or a ring that started plays to its end, though
    /// the server's phase moves on a moment sooner than this copy's.</summary>
    public void Step(float deltaTime)
    {
        PhaseSeconds += deltaTime;
        _marks.Clear();
        _bursts.Clear();
        if (_entered) Start();
        _entered = false;
        _ridge?.Tick(deltaTime, _marks, _bursts);
        if (_ridge is { Done: true }) _ridge = null;
        _ring?.Tick(deltaTime, _marks, _bursts);
        if (_ring is { Done: true }) _ring = null;
        BreakMounds();
        if (Phase != SandwormPhase.TailSlam || _slamLanded || PhaseSeconds < SandwormConfig.TailSlamWindupSeconds) return;
        _slamLanded = true;
        _bursts.Add(SurfacePoint);
    }

    private void BreakMounds()
    {
        if (Phase != SandwormPhase.Call)
        {
            _mounds = false;
            return;
        }
        _mounds |= Telegraph > 0f && PhaseSeconds < SandwormConfig.CallEmergeSeconds;
        if (!_mounds || PhaseSeconds < SandwormConfig.CallEmergeSeconds) return;
        _mounds = false;
        ScarabMounds.Collect(SurfacePoint, SurfaceYaw, _bursts);
    }

    private void Start()
    {
        switch (Phase)
        {
            case SandwormPhase.Ridge:
                _ridge = new SandRidge(SurfacePoint, new Vector3(MathF.Sin(SurfaceYaw), 0f, MathF.Cos(SurfaceYaw)));
                break;
            case SandwormPhase.Ring:
                _ring = new SandRing(SurfacePoint, SurfaceYaw);
                break;
            case SandwormPhase.TailSlam:
                _slamLanded = false;
                _marks.Add(SurfacePoint);
                break;
        }
    }
}
