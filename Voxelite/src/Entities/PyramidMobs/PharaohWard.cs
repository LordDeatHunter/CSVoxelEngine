using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// The pharaoh's answer to being shot from afar, on the authoritative side: enough far damage within a few seconds makes the
/// ward due (<see cref="IsDue"/>). While it is up his body swallows every far shot (<see cref="Pharaoh.ScaleDamage"/>) and a
/// moment later a curse flies back at whoever sent it. It falls as soon as a fighter comes near, and by itself after
/// <see cref="PharaohMovesConfig.WardSeconds"/>; it is not raised again for a while, nor with somebody at his feet.
/// </summary>
internal sealed class PharaohWard(Pharaoh body)
{
    private readonly List<(IMobTarget Shooter, float In)> _owed = [];
    private float _left;
    private float _cooldown;

    /// <summary>Whether he should raise it now.</summary>
    public bool IsDue(IReadOnlyList<FighterTrack> fighters) =>
        !body.Warded && _cooldown <= 0f && body.FarDamage >= PharaohMovesConfig.WardDamage && !AnyoneNear(fighters);

    /// <summary>One frame: lets it fall when it must, and sends back what is due into <paramref name="shots"/>.</summary>
    public void Update(float deltaTime, IReadOnlyList<FighterTrack> fighters, List<PharaohShot> shots)
    {
        _cooldown = MathF.Max(0f, _cooldown - deltaTime);
        body.ForgetFarDamage(PharaohMovesConfig.WardForgetPerSecond * deltaTime);
        if (body.Warded)
        {
            if (_left <= 0f)
            {
                _left = PharaohMovesConfig.WardSeconds;
                _cooldown = PharaohMovesConfig.WardSeconds + PharaohMovesConfig.WardCooldownSeconds;
            }
            _left -= deltaTime;
            if (_left <= 0f || AnyoneNear(fighters))
            {
                _left = 0f;
                body.DropWard();
            }
        }

        foreach (var from in body.TakeSwallowed())
            if (_owed.Count < PharaohMovesConfig.WardMostReturns && ShooterAt(from, fighters) is { } shooter)
                _owed.Add((shooter, PharaohMovesConfig.WardReturnSeconds));
        for (var i = _owed.Count - 1; i >= 0; i--)
        {
            var (shooter, left) = _owed[i];
            _owed[i] = (shooter, left - deltaTime);
            if (left > deltaTime) continue;
            _owed.RemoveAt(i);
            var origin = body.Position + new Vector3(0f, body.BodyHalfHeight + 0.3f, 0f);
            var to = RealmMob.ChestOf(shooter.Eye) - origin;
            if (to.LengthSquared() < 1e-4f) continue;
            shots.Add(new PharaohShot(origin, Vector3.Normalize(to) * PharaohMovesConfig.CurseSpeed, body.CurseDamage, 4f, null));
        }
    }

    private bool AnyoneNear(IReadOnlyList<FighterTrack> fighters)
    {
        for (var i = 0; i < fighters.Count; i++)
            if (Vector3.Distance(fighters[i].Feet, body.Feet) <= PharaohMovesConfig.WardDropBlocks) return true;
        return false;
    }

    // Who stands nearest to where the shot came from
    private static IMobTarget? ShooterAt(Vector3 from, IReadOnlyList<FighterTrack> fighters)
    {
        IMobTarget? shooter = null;
        var nearest = float.MaxValue;
        for (var i = 0; i < fighters.Count; i++)
        {
            var distance = Vector3.DistanceSquared(fighters[i].Target.Eye, from);
            if (distance >= nearest) continue;
            nearest = distance;
            shooter = fighters[i].Target;
        }
        return shooter;
    }
}
