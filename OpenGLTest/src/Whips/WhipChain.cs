using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Whips;

/// <summary>What a whip does on one frame that is heard.</summary>
public enum WhipCue : byte
{
    None,

    /// <summary>The leather creaks as the arm goes back.</summary>
    Creak,

    /// <summary>The lash swishes round behind.</summary>
    Swish,

    /// <summary>The lash is out: it cracks, or lands on what it was sent at.</summary>
    Crack,
}

/// <summary>
/// One whip's lash as it is drawn, GL-free: a point per segment end, led along <see cref="WhipGuide"/>'s curves on springs
/// that are stiff at the handle and slack at the tip, so it lags behind a turning body, sways and settles. The lash in
/// flight is held to its curve, so its tip is on its end at the crack. The points lie on top of the ground and stay clear
/// of the holder's head and body. The springs are exact for any step, so a replay in DevStudio lands on the same frame.
/// </summary>
public sealed class WhipChain
{
    // A hand that jumped farther than this in one step was moved, not swung (a teleport, a respawn)
    private const float JumpBlocks = 4f;

    // A segment is never stretched past its led length by more than this share
    private const float MaxStretch = 1.45f;

    // Seconds after the crack over which the lash comes loose from its line
    private const float LetLooseSeconds = 0.12f;

    private Vector3[] _points = [];
    private Vector3[] _speeds = [];
    private WhipPhase _phase;
    private bool _swished;

    /// <summary>The lash, the handle's end first; empty before the first <see cref="Update"/>.</summary>
    public ReadOnlySpan<Vector3> Points => _points;

    /// <summary>Drops the lash: the next update starts it at rest.</summary>
    public void Clear() => _points = [];

    /// <summary>
    /// Moves the lash of <paramref name="whip"/> on by <paramref name="deltaTime"/> seconds in <paramref name="pose"/>, held as
    /// <paramref name="hold"/> says, its flight ending at <paramref name="end"/>. <paramref name="chunks"/> is what it lies
    /// on (null for nothing). Returns what is heard of it.
    /// </summary>
    public WhipCue Update(float deltaTime, WhipPose pose, WhipProfile whip, in WhipHold hold, Vector3 end, ChunkManager? chunks)
    {
        Span<Vector3> led = stackalloc Vector3[whip.Segments + 1];
        WhipGuide.Fill(pose, whip, hold, end, led);
        if (_points.Length != led.Length || Vector3.Distance(_points[0], hold.Root) > JumpBlocks)
        {
            _points = led.ToArray();
            _speeds = new Vector3[led.Length];
        }
        else
        {
            Follow(deltaTime, pose, hold, led);
        }
        if (pose.Phase != WhipPhase.Lashing) KeepOff(hold, chunks, pose);
        return CueOf(pose);
    }

    private void Follow(float deltaTime, WhipPose pose, in WhipHold hold, ReadOnlySpan<Vector3> led)
    {
        var last = led.Length - 1;
        var carried = (hold.Root - _points[0]) * WhipConfig.CarriedShare;
        var grip = pose.Phase switch
        {
            WhipPhase.Lashing => MathUtils.SmoothStep(pose.Seconds / (WhipConfig.LashSeconds * 0.5f)),
            WhipPhase.Returning => 1f - MathUtils.SmoothStep(pose.Seconds / LetLooseSeconds),
            _ => 0f,
        };
        for (var i = 1; i <= last; i++)
        {
            var rate = MathUtils.Lerp(WhipConfig.RootFollowRate, WhipConfig.TipFollowRate, MathF.Sqrt(i / (float)last));
            var fade = MathF.Exp(-rate * deltaTime);
            var before = _points[i];
            var off = before + carried - led[i];
            var pull = (_speeds[i] + rate * off) * deltaTime;
            _speeds[i] = (_speeds[i] - rate * pull) * fade;
            var at = led[i] + (off + pull) * fade;
            var most = Vector3.Distance(led[i], led[i - 1]) * MaxStretch + 0.01f;
            var from = _points[i - 1];
            var gap = Vector3.Distance(at, from);
            if (i > 1 && gap > most) at = from + (at - from) * (most / gap);
            _points[i] = Vector3.Lerp(at, led[i], grip);
            // Held to its line the lash gathers the speed it is carried at, and keeps it once it is let loose
            if (grip > 0f && deltaTime > 0f)
                _speeds[i] = Vector3.Lerp(_speeds[i], Vector3.Zero, grip);
            if (i == 1) _points[0] = hold.Root;
        }
    }

    // Out of the ground, the holder's head and its body
    private void KeepOff(in WhipHold hold, ChunkManager? chunks, WhipPose pose)
    {
        for (var i = 2; i < _points.Length; i++)
        {
            var at = _points[i];
            var fromEye = at - hold.Eye;
            var near = fromEye.Length();
            if (near < WhipConfig.HeadClearance)
                at = hold.Eye + (near > 1e-4f ? fromEye / near : hold.Right) * WhipConfig.HeadClearance;
            // The coil hangs from the fist beside the hip and may touch the clothes
            if (pose.Phase != WhipPhase.Carried && at.Y < hold.Eye.Y)
            {
                var aside = new Vector3(at.X - hold.Eye.X, 0f, at.Z - hold.Eye.Z);
                var off = aside.Length();
                if (off < WhipConfig.BodyClearance)
                    at += (off > 1e-4f ? aside / off : hold.Right) * (WhipConfig.BodyClearance - off);
            }
            _points[i] = chunks == null ? at : OnGround(at, chunks);
        }
    }

    // A point inside a block that is open above lies on top of it; one deep in a wall stays, hidden in it
    private static Vector3 OnGround(Vector3 at, ChunkManager chunks)
    {
        const float lie = 0.04f;
        var (x, y, z) = (MathUtils.FloorToInt(at.X), MathUtils.FloorToInt(at.Y), MathUtils.FloorToInt(at.Z));
        for (var up = 0; up < 2; up++)
        {
            if (!BlockType.IsSolid(chunks.GetBlockGlobal(x, y + up, z)))
                return up == 0 ? at : at with { Y = y + up + lie };
        }
        return at;
    }

    private WhipCue CueOf(WhipPose pose)
    {
        var before = _phase;
        _phase = pose.Phase;
        if (_phase == WhipPhase.Raised)
        {
            if (before != WhipPhase.Raised)
            {
                _swished = false;
                return WhipCue.Creak;
            }
            if (_swished || pose.WindupShare < WhipConfig.SwishAt) return WhipCue.None;
            _swished = true;
            return WhipCue.Swish;
        }
        return _phase == WhipPhase.Returning && before != WhipPhase.Returning ? WhipCue.Crack : WhipCue.None;
    }
}
