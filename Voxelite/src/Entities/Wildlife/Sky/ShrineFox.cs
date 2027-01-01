using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife.Sky;

/// <summary>
/// The shrine fox: a pale, three-tailed fox that watches a player from a distance. Somebody who comes near sends it off,
/// not in flight but along a trail (<see cref="FoxTrail"/>): it trots a stage, looks back, sits until its follower is
/// near again and goes on, and at the end digs up a cache (<see cref="TryTakeUnearthed"/>, written by
/// <see cref="Simulation.SkyFauna.FoxCaches"/>), sits by it for a moment and leaves. A follower who stays behind finds it
/// watching again; one who hurts it sees it bolt and vanish. The whole mood (<see cref="FoxMood"/>) is decided on the
/// authoritative side; a mirror needs only its counted clips and whether it sits (<see cref="Posture"/>). Main thread only.
/// </summary>
public sealed class ShrineFox : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/shrine_fox.json</c>).</summary>
    public const string EntityName = "shrine_fox";

    public const string GallopClip = "run";

    /// <summary>The loop it sits in while it watches, waits and guards.</summary>
    public const string SitClip = "sit";

    public const string LookBackClip = "look_back";
    public const string DigClip = "dig";
    public const string VanishClip = "vanish";

    /// <summary>Timeline event on <see cref="DigClip"/> at which the cache is out of the ground.</summary>
    public const string UnearthEvent = "unearth";

    /// <summary>Timeline event on <see cref="VanishClip"/> after which nothing of it is there.</summary>
    public const string GoneEvent = "gone";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int LookBackAction = 0;
    private const int DigAction = 1;
    private const int VanishAction = 2;

    private const byte SittingBit = 0x01;

    private FoxTrail? _trail;
    private bool _searched;
    private int _step;
    private int _detours;
    private int _stageEnd;
    private float _moodTime;
    private float _stuckFor;
    private float _nearestYet;
    private (int X, int Y, int Z)? _unearthed;
    private bool _spent;
    private bool _hurt;

    // Whoever is nearest this frame, and what running from them means
    private Vector3? _visitor;
    private bool _visitorSneaks;
    private Vector3 _boltFrom;

    private bool _sitting;
    private bool _sitGait;
    private bool _vanishing;
    private bool _gone;

    public ShrineFox(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, ShrineFoxConfig.WalkSpeed, spawnIn)
    {
    }

    /// <summary>What it is about.</summary>
    public FoxMood Mood { get; private set; }

    /// <summary>The trail it leads along, once somebody came near enough to be led; null before, and where there was
    /// nothing to lead to.</summary>
    internal FoxTrail? Trail => _trail;

    /// <summary>Whether it sits.</summary>
    public bool IsSitting => _sitting;

    /// <inheritdoc />
    public override bool HasStrayed => _gone;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.ShrineFox;

    /// <inheritdoc />
    protected override float BaseBodyHeight => ShrineFoxConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => ShrineFoxConfig.HalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => ShrineFoxConfig.ShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => ShrineFoxConfig.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => ShrineFoxConfig.JumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => Mood switch
    {
        FoxMood.Bolting or FoxMood.Vanishing => ShrineFoxConfig.RunSpeed / ShrineFoxConfig.WalkSpeed,
        FoxMood.Leading or FoxMood.Leaving => ShrineFoxConfig.TrotSpeed / ShrineFoxConfig.WalkSpeed,
        _ => 1f,
    };

    /// <inheritdoc />
    protected override string RunClip => GallopClip;

    /// <inheritdoc />
    protected override float RunSpeed => ShrineFoxConfig.RunSpeed;

    // It strolls only while nobody is there to be watched
    /// <inheritdoc />
    protected override bool Wanders => Mood == FoxMood.Watching && _visitor == null;

    /// <inheritdoc />
    public override string AttackClip => LookBackClip;

    /// <inheritdoc />
    protected override int AttackVariants => 3;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        DigAction => DigClip,
        VanishAction => VanishClip,
        _ => LookBackClip,
    };

    // Known to a mirror the moment the clip starts
    /// <inheritdoc />
    protected override void OnAttackStarted(int variant) => _vanishing |= variant == VanishAction;

    /// <summary>Throws, naming the model file, unless the model is a four-legged rig on the humanoid group names with
    /// the clips of a fox's errand and their events.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireParts(type, "ShrineFox", EntityContract.HumanoidParts);
        foreach (var clip in (string[])[EntityAnimator.IdleClip, EntityAnimator.WalkClip, GallopClip, SitClip, LookBackClip])
            EntityContract.RequireClip(type, "ShrineFox", clip);
        EntityContract.RequireEvent(type, "ShrineFox", EntityContract.RequireClip(type, "ShrineFox", DigClip), UnearthEvent);
        EntityContract.RequireEvent(type, "ShrineFox", EntityContract.RequireClip(type, "ShrineFox", VanishClip), GoneEvent);
    }

    /// <summary>The ground cell of the cache it has just dug up, once: the world then puts it there.</summary>
    internal bool TryTakeUnearthed(out (int X, int Y, int Z) cell)
    {
        cell = _unearthed ?? default;
        if (_unearthed == null) return false;
        _unearthed = null;
        return true;
    }

    // It takes in who is nearest itself, a creative player too: it leads and leaves by its own rules, never by the
    // hunters' chase
    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        _visitor = null;
        var nearest = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            if (targets[i].IsDead) continue;
            var squared = Vector3.DistanceSquared(targets[i].Eye, Position);
            if (squared >= nearest) continue;
            nearest = squared;
            _visitor = targets[i].Eye;
            _visitorSneaks = targets[i].IsSneaking;
        }
        var range = Mood == FoxMood.Watching ? ShrineFoxConfig.WatchRangeBlocks : ShrineFoxConfig.LostBlocks;
        if (nearest > range * range) _visitor = null;
        return false;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _hurt = true;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta) => _moodTime += scaledDelta;

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        if (!IsDying)
        {
            if (_hurt && Mood is not (FoxMood.Bolting or FoxMood.Vanishing)) Bolt();
            _hurt = false;
            move = Act(move, deltaTime, chunks);
        }
        base.Locomote(NoseFirst(move, deltaTime), target, wander, deltaTime, chunks);
        KeepNose();
        // Sat down only once it has come to a stop
        SetSitting(!IsDying && move == Vector3.Zero && _visitor != null && !Animation.IsActionPlaying && IsGrounded
                   && Mood is FoxMood.Watching or FoxMood.Waiting or FoxMood.Guarding);
    }

    // One frame of its errand: the move it makes, and the mood that follows
    private Vector3 Act(Vector3 stroll, float deltaTime, ChunkManager chunks)
    {
        switch (Mood)
        {
            case FoxMood.Watching:
                if (_visitor == null) return stroll;
                FaceVisitor(deltaTime);
                if (IsVisitorWithin(ShrineFoxConfig.ApproachBlocks * (_visitorSneaks ? ShrineFoxConfig.SneakApproachFactor : 1f)))
                    SetOff(chunks);
                return Vector3.Zero;

            case FoxMood.Leading:
                return FollowTrail(deltaTime, chunks);

            case FoxMood.Waiting:
                Wait(deltaTime);
                return Vector3.Zero;

            case FoxMood.Digging:
                FaceCache(deltaTime);
                if (Animation.ConsumeEvent(UnearthEvent))
                {
                    _unearthed = _trail!.Cache;
                    _spent = true;
                }
                if (!Animation.IsActionPlaying) Enter(_spent ? FoxMood.Guarding : FoxMood.Leaving);
                return Vector3.Zero;

            case FoxMood.Guarding:
                FaceVisitor(deltaTime);
                if (_moodTime >= ShrineFoxConfig.GuardSeconds) Leave();
                return Vector3.Zero;

            case FoxMood.Leaving:
            case FoxMood.Bolting:
                if (_moodTime >= (Mood == FoxMood.Bolting ? ShrineFoxConfig.BoltSeconds : ShrineFoxConfig.LeaveSeconds)
                    && IsGrounded)
                    Vanish();
                return RunFrom(_boltFrom, deltaTime);

            default:
                if (Animation.ConsumeEvent(GoneEvent) || !Animation.IsActionPlaying) _gone = true;
                return Vector3.Zero;
        }
    }

    private void Enter(FoxMood mood)
    {
        Mood = mood;
        _moodTime = 0f;
        _stuckFor = 0f;
        _nearestYet = float.PositiveInfinity;
    }

    private bool IsVisitorWithin(float blocks) =>
        _visitor is { } eye && Vector3.DistanceSquared(eye, Position) <= blocks * blocks;

    private void FaceVisitor(float deltaTime)
    {
        if (_visitor is { } eye) FaceYaw(YawOf(eye - Position), deltaTime);
    }

    // Somebody is near: off along its trail, found the first time; with nothing to lead to it just slips away
    private void SetOff(ChunkManager chunks)
    {
        if (!_searched)
        {
            _searched = true;
            if (!_spent) _trail = FoxTrail.Find(chunks, FeetCell(), Random.Shared, _visitor);
        }
        if (_trail == null)
        {
            Leave();
            return;
        }
        BeginStage();
    }

    private (int X, int Y, int Z) FeetCell() => (Feet + new Vector3(0f, 0.1f, 0f)).BlockCell();

    private void BeginStage()
    {
        var length = Random.Shared.Next(ShrineFoxConfig.StageMinSteps, ShrineFoxConfig.StageMaxSteps + 1);
        var left = _trail!.Steps.Count - _step;
        // A last stage of a step or two is no stage: it is walked with the one before
        _stageEnd = left - length < ShrineFoxConfig.StageMinSteps / 2 ? _trail.Steps.Count : _step + length;
        Enter(FoxMood.Leading);
    }

    // Toward the next cell of its trail, until the stage is walked
    private Vector3 FollowTrail(float deltaTime, ChunkManager chunks)
    {
        SkipPassedSteps();
        if (_step >= _stageEnd)
        {
            _detours = 0;
            Enter(FoxMood.Waiting);
            // At the very end there is nothing to look back from: it turns to the spot
            if (_step < _trail!.Steps.Count) StartAttack(LookBackAction);
            return Vector3.Zero;
        }

        var to = FoxTrail.FloorOf(_trail!.Steps[_step]) - Position;
        to.Y = 0f;
        var distance = to.Length();
        if (distance <= ShrineFoxConfig.ArriveBlocks)
        {
            _step++;
            _stuckFor = 0f;
            _nearestYet = float.PositiveInfinity;
            return distance > 1e-3f ? to / distance : Vector3.Zero;
        }

        // Getting no nearer (somebody stands in its way, or built a wall across it) it looks for another way from here,
        // and gives the errand up when there is none or it was held up too often
        _stuckFor = distance < _nearestYet - 0.05f ? 0f : _stuckFor + deltaTime;
        _nearestYet = MathF.Min(_nearestYet, distance);
        if (_stuckFor >= ShrineFoxConfig.StuckSeconds && IsGrounded)
        {
            var other = _detours++ < ShrineFoxConfig.MaxDetours
                ? FoxTrail.Find(chunks, FeetCell(), Random.Shared, _visitor)
                : null;
            if (other == null)
            {
                Leave();
                return Vector3.Zero;
            }
            _trail = other;
            _step = 0;
            BeginStage();
            return Vector3.Zero;
        }
        FaceYaw(YawOf(to), deltaTime);
        return to / distance * (IsStraightAhead() ? 1f : ShrineFoxConfig.CornerPace);
    }

    // Whether the trail runs level and without a bend over the next steps
    private bool IsStraightAhead()
    {
        var steps = _trail!.Steps;
        for (var i = Math.Max(1, _step); i < Math.Min(steps.Count - 1, _step + ShrineFoxConfig.CornerLookSteps); i++)
        {
            var (before, at, after) = (steps[i - 1], steps[i], steps[i + 1]);
            if (before.Y != at.Y || at.Y != after.Y || at.X - before.X != after.X - at.X || at.Z - before.Z != after.Z - at.Z)
                return false;
        }
        return true;
    }

    // At a trot it swings wide of the trail's corners: it goes on from the step it is nearest to on its own level, and
    // never turns back for one it has passed
    private void SkipPassedSteps()
    {
        var nearest = _step;
        var nearestSquared = float.PositiveInfinity;
        for (var i = _step; i < Math.Min(_stageEnd, _step + ShrineFoxConfig.TrailLookAhead); i++)
        {
            var to = FoxTrail.FloorOf(_trail!.Steps[i]) - Feet;
            if (i > _step && MathF.Abs(to.Y) > ShrineFoxConfig.SameLevelBlocks) continue;
            var squared = to.X * to.X + to.Z * to.Z;
            if (squared >= nearestSquared) continue;
            nearestSquared = squared;
            nearest = i;
        }
        if (nearest == _step) return;
        _step = nearest;
        _stuckFor = 0f;
        _nearestYet = float.PositiveInfinity;
    }

    private void Wait(float deltaTime)
    {
        // Looking back over its shoulder it stands as it stopped; then it turns round and sits
        if (Animation.IsActionPlaying) return;
        var atEnd = _step >= _trail!.Steps.Count;
        if (atEnd) FaceCache(deltaTime);
        else FaceVisitor(deltaTime);

        if (IsVisitorWithin(atEnd ? ShrineFoxConfig.DigWatchBlocks : ShrineFoxConfig.FollowBlocks))
        {
            if (!atEnd)
            {
                BeginStage();
                return;
            }
            Enter(FoxMood.Digging);
            StartAttack(DigAction);
            return;
        }
        // Left behind, it goes back to watching; whoever comes near again is led on from here
        if (_visitor == null || _moodTime >= ShrineFoxConfig.GiveUpSeconds) Enter(FoxMood.Watching);
    }

    private void FaceCache(float deltaTime)
    {
        var to = FoxTrail.FloorOf(_trail!.Cache) - Position;
        FaceYaw(YawOf(to), deltaTime);
    }

    private void Leave()
    {
        _boltFrom = _visitor ?? Position - Forward;
        Enter(FoxMood.Leaving);
    }

    private void Bolt()
    {
        _boltFrom = _visitor ?? Position + Forward;
        Animation.CutAction();
        Enter(FoxMood.Bolting);
    }

    private void Vanish()
    {
        Enter(FoxMood.Vanishing);
        StartAttack(VanishAction);
    }

    private Vector3 RunFrom(Vector3 from, float deltaTime)
    {
        if (Mood == FoxMood.Vanishing) return Vector3.Zero;
        var away = Position - from;
        away.Y = 0f;
        if (away.LengthSquared() < 1e-4f) away = Forward;
        away = Vector3.Normalize(away);
        FaceYaw(YawOf(away), deltaTime);
        return away;
    }

    private void SetSitting(bool sitting)
    {
        _sitting = sitting;
        RefreshSitGait();
    }

    // The sit takes the place of the gaits once it no longer moves at a run, and hands them back as it gets up
    private void RefreshSitGait()
    {
        var wanted = _sitting && !IsRunning;
        if (wanted == _sitGait) return;
        _sitGait = wanted;
        if (wanted) Animation.SetGait(SitClip, SitClip, WalkSpeed, WildlifeConfig.SleepRiseSeconds);
        else ApplyAwakeGait(0.25f);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        RefreshSitGait();
        if (_vanishing && (Animation.ConsumeEvent(GoneEvent) || !Animation.IsActionPlaying)) _gone = true;
    }

    /// <inheritdoc />
    public override byte Posture => _sitting ? SittingBit : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture) => SetSitting((posture & SittingBit) != 0);

    /// <inheritdoc />
    public override byte PostureShowing(string clip) => clip == SitClip ? SittingBit : (byte)0;

    // A fox whose cache is dug has nothing left to show anybody
    /// <inheritdoc />
    internal override int? SavedHabit => _spent ? 1 : null;

    /// <inheritdoc />
    internal override void RestoreHabit(int saved) => _spent = saved != 0;

    // Once it is gone nothing of it shows, its fade included
    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => _gone
        ? Matrix4x4.CreateTranslation(-feet) * Matrix4x4.CreateScale(HiddenPartScale) * Matrix4x4.CreateTranslation(feet)
        : base.ShapeEffect(feet);
}
