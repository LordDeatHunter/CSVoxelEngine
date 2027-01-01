using System;
using System.Numerics;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>
/// A player in a T-rex's jaws: pulled after them by short shoves of its own body, so it is dragged through the air but never
/// through a block, and shaken until the throw. It ends early when it dodges, when something holds it away from the jaws, or
/// when the T-rex was hurt enough (<see cref="NoteWound"/>). Authoritative side only.
/// </summary>
/// <param name="target">Who is held.</param>
/// <param name="breaksAt">The damage to the T-rex that makes it let go.</param>
public sealed class TRexGrip(IMobTarget target, int breaksAt)
{
    private float _age;
    private float _pullIn;
    private float _shakeIn = TRexConfig.ShakeEverySeconds;
    private float _awayFor;
    private int _wounds;

    /// <summary>Who is held.</summary>
    public IMobTarget Target => target;

    /// <summary>Whether the T-rex was hurt enough meanwhile to let go.</summary>
    public bool IsBeatenOff => _wounds >= breaksAt;

    /// <summary>The T-rex was hurt for <paramref name="amount"/>.</summary>
    public void NoteWound(int amount) => _wounds += amount;

    /// <summary>Where the jaws are, <paramref name="age"/> seconds into the shaking, from the feet: right, up and
    /// ahead.</summary>
    public static Vector3 JawsAt(float age)
    {
        // As the thrash clip swings them: side to side, about twice a second there and back, then still for the throw
        var swing = age < 1.4f ? MathF.Cos((age - 0.24f) / 0.26f * MathF.PI) : 0f;
        return new Vector3(-2.1f * swing, 1.9f, 5.2f);
    }

    /// <summary>
    /// One frame of the hold, the jaws at <paramref name="jaws"/>. <paramref name="pull"/> is the shove (sideways) and lift
    /// (up) due now, or null, and <paramref name="shaken"/> whether a shake hurts now. Returns false once the body is lost.
    /// </summary>
    public bool Tick(float deltaTime, Vector3 jaws, out Vector3? pull, out bool shaken)
    {
        pull = null;
        shaken = false;
        _age += deltaTime;
        if (target.IsDead || target.IsImmune || target.InScene || _age > TRexConfig.GripSeconds) return false;

        // The middle of the body belongs between the jaws
        var to = jaws - (target.Eye - new Vector3(0f, 0.7f, 0f));
        _awayFor = to.Length() > TRexConfig.GripSlackBlocks ? _awayFor + deltaTime : 0f;
        if (_awayFor > TRexConfig.GripSlackSeconds) return false;

        _shakeIn -= deltaTime;
        if (_shakeIn <= 0f)
        {
            _shakeIn += TRexConfig.ShakeEverySeconds;
            shaken = true;
        }
        _pullIn -= deltaTime;
        if (_pullIn > 0f) return true;
        _pullIn = TRexConfig.GripPullSeconds;
        var across = to with { Y = 0f };
        var speed = MathF.Min(across.Length() * TRexConfig.GripPullPerBlock, TRexConfig.GripPullMaxSpeed);
        var lift = Math.Clamp(to.Y * TRexConfig.GripLiftPerBlock, 0f, TRexConfig.GripLiftMaxSpeed);
        pull = (speed > 1e-3f ? Vector3.Normalize(across) * speed : Vector3.Zero) with { Y = lift };
        return true;
    }

    /// <summary>Seconds since the jaws closed.</summary>
    public float Age => _age;
}
