using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Interaction;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// The trust one wild animal of a kind that can be tamed gives a player who holds out its food (<see cref="FoodMood"/>).
/// Seeing the food it is <see cref="FoodMood.Wary"/> for <see cref="TamingConfig.WarySeconds"/>, then
/// <see cref="FoodMood.Hungry"/>. Somebody closing in faster than <see cref="TamingConfig.SpookClosingSpeed"/> within
/// <see cref="TamingConfig.SpookRangeBlocks"/> while it is wary leaves it <see cref="FoodMood.Spooked"/> until they have
/// been <see cref="TamingConfig.SpookSafeBlocks"/> off for <see cref="TamingConfig.SpookCalmSeconds"/>. The food put away or
/// out of range is forgotten after <see cref="TamingConfig.FoodGraceSeconds"/>. One fed a moment ago skips the wary stage.
/// The species only ask the mood (<see cref="Animal.FoodMood"/>). Decided on the authoritative side; a client's mirror is
/// told <see cref="IsPleading"/> alone. Main thread only.
/// </summary>
public sealed class FoodTrust(TameSpec spec)
{
    // Seconds of the stage that counts: calm ones while wary, ones with whoever scared it far off while spooked
    private float _clock;
    private float _foodGone;
    private float _rushed;
    private float _spookedFor;
    private float _pleaIn;

    /// <summary>The stage it is in.</summary>
    public FoodMood Mood { get; private set; }

    /// <summary>Whoever holds the food it sees, or who scared it while it is spooked; null in <see cref="FoodMood.None"/>.</summary>
    public IMobTarget? Focus { get; private set; }

    /// <summary>Whether whoever scared it is far enough off for it to stop running and watch.</summary>
    public bool IsFarOff { get; private set; }

    /// <summary>Whether it stands before the food and waits for it.</summary>
    public bool IsPleading { get; private set; }

    /// <summary>Where <see cref="Focus"/> stands among <paramref name="targets"/>, or -1.</summary>
    public int FocusIn(IReadOnlyList<IMobTarget> targets)
    {
        if (Focus == null) return -1;
        for (var i = 0; i < targets.Count; i++)
            if (ReferenceEquals(targets[i], Focus))
                return i;
        return -1;
    }

    /// <summary>Back to plainly wild.</summary>
    public void Reset()
    {
        Focus = null;
        Enter(FoodMood.None);
    }

    /// <summary>One frame of <paramref name="animal"/>'s trust in <paramref name="targets"/>.</summary>
    public void Tick(Animal animal, IReadOnlyList<IMobTarget> targets, float deltaTime, ChunkManager chunks)
    {
        // Whoever it minded left the game, or the scare is forgotten over a meal
        if ((Focus != null && FocusIn(targets) < 0) || (Mood == FoodMood.Spooked && animal.IsFedCalm)) Reset();
        if (Mood == FoodMood.Spooked)
        {
            TickSpooked(animal, deltaTime);
            return;
        }

        if (Focus == null)
        {
            Focus = NearestHolder(animal, targets, chunks);
            if (Focus == null) return;
            Enter(FoodMood.Wary);
        }

        _foodGone = Shows(animal, Focus) ? 0f : _foodGone + deltaTime;
        if (_foodGone >= TamingConfig.FoodGraceSeconds)
        {
            Reset();
            return;
        }

        if (Mood == FoodMood.Wary) TickWary(animal, targets, deltaTime);
        TickPleading(animal, deltaTime);
    }

    /// <summary>True each time a pleading animal is due another plea (<see cref="Animal.Plead"/>), the first as it arrives.</summary>
    public bool TakePlea()
    {
        if (!IsPleading || _pleaIn > 0f) return false;
        _pleaIn = MathUtils.Lerp(TamingConfig.PleadMinSeconds, TamingConfig.PleadMaxSeconds, Random.Shared.NextSingle());
        return true;
    }

    /// <summary>A client's mirror takes the server's word that it pleads.</summary>
    public void MirrorPleading(bool pleading) => IsPleading = pleading;

    private void TickWary(Animal animal, IReadOnlyList<IMobTarget> targets, float deltaTime)
    {
        if (animal.IsFedCalm)
        {
            Enter(FoodMood.Hungry);
            return;
        }

        var rusher = RusherAt(animal.Position, targets);
        _rushed = rusher != null ? _rushed + deltaTime : MathF.Max(0f, _rushed - deltaTime);
        if (rusher != null && _rushed >= TamingConfig.SpookReactSeconds)
        {
            Focus = rusher;
            Enter(FoodMood.Spooked);
            return;
        }

        if (_foodGone > 0f) return;
        _clock += deltaTime;
        if (_clock >= TamingConfig.WarySeconds) Enter(FoodMood.Hungry);
    }

    private void TickSpooked(Animal animal, float deltaTime)
    {
        IsFarOff = Across(Focus!.Eye - animal.Position).Length() >= TamingConfig.SpookSafeBlocks;
        _clock = IsFarOff ? _clock + deltaTime : 0f;
        _spookedFor += deltaTime;
        // One that cannot get away (a pen) calms down in the end
        if (_clock >= TamingConfig.SpookCalmSeconds || _spookedFor >= TamingConfig.SpookMostSeconds) Reset();
    }

    private void TickPleading(Animal animal, float deltaTime)
    {
        var rise = TamingConfig.StayRiseSpeed;
        IsPleading = Mood == FoodMood.Hungry && animal.IsGrounded
                     && Across(animal.Velocity).LengthSquared() <= rise * rise
                     && Across(Focus!.Eye - animal.Position).Length() <= animal.LureStop;
        _pleaIn = MathF.Max(0f, _pleaIn - deltaTime);
    }

    private void Enter(FoodMood mood)
    {
        Mood = mood;
        IsFarOff = false;
        IsPleading = false;
        _clock = 0f;
        _foodGone = 0f;
        _rushed = 0f;
        _spookedFor = 0f;
        _pleaIn = 0f;
    }

    // Whether it can see one of its foods in the target's hand from here, walls aside
    private bool Shows(Animal animal, IMobTarget target) =>
        spec.Accepts(target.HeldItem)
        && MobTargets.Notices(target, animal.Position, MathF.Max(MobConfig.MobNoticeRadiusBlocks, animal.LureRange))
        && Vector3.DistanceSquared(target.Eye, animal.Position) <= animal.LureRange * animal.LureRange;

    private IMobTarget? NearestHolder(Animal animal, IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        IMobTarget? nearest = null;
        var nearestSquared = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (!Shows(animal, target)) continue;
            var squared = Vector3.DistanceSquared(target.Eye, animal.Position);
            if (squared >= nearestSquared
                || BlockRaycaster.SegmentHitsBlock(animal.SightOrigin, RealmMob.ChestOf(target.Eye), chunks)) continue;
            nearestSquared = squared;
            nearest = target;
        }
        return nearest;
    }

    // Somebody coming at it too fast from too near: whoever holds the food, or anybody else a hit could hurt
    private IMobTarget? RusherAt(Vector3 position, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsDead || target.InScene || (target.IsImmune && !ReferenceEquals(target, Focus))) continue;
            var to = Across(position - target.Eye);
            var distance = to.Length();
            if (distance is < 1e-3f or > TamingConfig.SpookRangeBlocks) continue;
            if (Vector3.Dot(target.Velocity, to) / distance > TamingConfig.SpookClosingSpeed) return target;
        }
        return null;
    }

    private static Vector3 Across(Vector3 v) => v with { Y = 0f };
}
