using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// A mob of the Lost Garden's rooms (<see cref="Simulation.Garden.GardenMobManager"/>). Owns what the kinds share: hiding as
/// something harmless (<see cref="Hide"/>: the <c>sleep</c> clip, no healthbar and no label) until <see cref="Wake"/>, a
/// blow or a player near wakes it into its <c>wake</c> clip; the two halves of its state a client needs
/// (<see cref="PackNet"/>, <see cref="MirrorNet"/>) and a save keeps (<see cref="State"/>); the cues its clips give the
/// looks (<see cref="TakeCues"/>); and a death its own clip plays out. Thorns never hurt one (its entity file's
/// <c>thornProof</c>). Main thread only.
/// </summary>
public abstract class GardenMob : RealmMob
{
    /// <summary>The clip a hidden mob comes out of its hiding with.</summary>
    public const string WakeClip = "wake";

    /// <summary>Timeline event at which a blow lands.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline event at which a shot leaves the mouth.</summary>
    public const string ReleaseEvent = "release";

    // The item field's bit that says the mob hides; the rest is the kind's own (PackPose)
    private const ushort DormantNetBit = 0x8000;

    private bool _shownDormant;
    private GardenCue _cues;

    /// <inheritdoc cref="RealmMob(EntityType, Vector3, float, bool, FlightTuning?)"/>
    protected GardenMob(EntityType type, Vector3 position, float moveReferenceSpeed, bool spawnIn,
        FlightTuning? flight = null) : base(type, position, moveReferenceSpeed, spawnIn, flight)
    {
    }

    /// <summary>How fast a player walking into it shoves it aside.</summary>
    public abstract float ShoveSpeed { get; }

    /// <summary>How near a player comes before it stops hiding; 0 for a kind that never hides.</summary>
    public virtual float WakeRadius => 0f;

    /// <summary>Whether it wanders about with nobody to hunt.</summary>
    public virtual bool Strolls => !IsDormant;

    /// <summary>What was asked of it when it spawned and what a save keeps.</summary>
    public virtual GardenMobState State => new(IsDormant);

    /// <inheritdoc />
    public override bool IsConcealed => IsDormant;

    /// <inheritdoc />
    public override bool ShowsHealthbar => !IsDormant && base.ShowsHealthbar;

    /// <summary>Puts the mob into hiding at once, with no settling to be seen (a fresh spawn, a restore, a client's first
    /// sight of it). Nothing for a kind with no <c>sleep</c> clip.</summary>
    public void Hide()
    {
        if (IsDormant || !CanDoze || IsDying) return;
        Animation.SetGait(SleepClip, SleepClip, Animation.WalkReferenceSpeed, 0f);
        FinishSpawn();
        Doze();
        StandFacing(Facing);
        _shownDormant = true;
    }

    /// <summary>Faces it along <paramref name="yaw"/> at once (radians, as <see cref="Mob.Facing"/>), and from then on it
    /// turns to whatever it looks at instead of snapping round.</summary>
    public void StandFacing(float yaw)
    {
        Facing = yaw;
        FaceYaw(yaw, 0f);
    }

    /// <summary>Whether it hides until it is called, whoever stands beside it or jumps up near it; a blow still wakes
    /// it.</summary>
    internal bool IsHeld { get; set; }

    /// <summary>Whether it leaves its kind's loot; not one that a puzzle can call up again and again.</summary>
    internal bool DropsLoot { get; set; } = true;

    /// <summary>Calls it out of hiding (its room, a player near): it plays its <c>wake</c> clip and then hunts.</summary>
    public void Wake()
    {
        IsHeld = false;
        Rouse();
    }

    /// <summary>What its body did since the last take; a world that shows nothing (a headless server) never takes.</summary>
    public GardenCue TakeCues()
    {
        var cues = _cues;
        _cues = GardenCue.None;
        return cues;
    }

    /// <summary>Notes a cue for the looks.</summary>
    protected void Note(GardenCue cue) => _cues |= cue;

    /// <summary>The cue a timeline event of its clips gives the looks, <see cref="GardenCue.None"/> for one that gives
    /// none.</summary>
    protected virtual GardenCue CueOf(string eventName) => GardenCue.None;

    /// <summary>The events of its clips that only the looks need: heard on both sides.</summary>
    protected virtual string[] ShownEvents => [];

    /// <summary>The events that do something (a blow, a shot, a leap): the simulating side takes each where it acts on it
    /// (<see cref="TakeEvent"/>), a client's mirror only hears its cue.</summary>
    protected virtual string[] ActedEvents => [];

    /// <summary>True once per fired event of that name, which also gives its cue.</summary>
    protected bool TakeEvent(string eventName)
    {
        if (!Animation.ConsumeEvent(eventName)) return false;
        Note(CueOf(eventName));
        return true;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        // Struck out of its hiding: it wakes, and the blow bites no harder for it (the sleepers' ambush is a dungeon's own)
        if (amount > 0) Wake();
        base.TakeDamage(amount);
    }

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        ShowWaking();
        Hear(ShownEvents);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        ShowWaking();
        base.AnimateMirror(deltaTime);
        Hear(ShownEvents);
        Hear(ActedEvents);
    }

    // The frame after it was roused, on either side, it comes out of its hiding
    private void ShowWaking()
    {
        if (_shownDormant && !IsDormant && !IsDying) Animation.Play(WakeClip);
        _shownDormant = IsDormant;
    }

    private void Hear(string[] events)
    {
        foreach (var name in events) TakeEvent(name);
    }

    /// <summary>The kind's own 15 bits of the item field a server sends (<see cref="PackNet"/>).</summary>
    protected virtual ushort PackPose() => 0;

    /// <summary>A client's mirror takes the bits <see cref="PackPose"/> packed.</summary>
    protected virtual void MirrorPose(ushort pose) { }

    /// <summary>The item field a server sends: whether it hides, and the kind's own pose.</summary>
    public ushort PackNet() => (ushort)((IsDormant ? DormantNetBit : 0) | (PackPose() & ~DormantNetBit));

    /// <summary>Whether a packed item field (<see cref="PackNet"/>) says the mob hides.</summary>
    public static bool IsHiddenIn(ushort packed) => (packed & DormantNetBit) != 0;

    /// <summary>A client's mirror takes a packed item field (<see cref="PackNet"/>): it hides, comes out, and takes the
    /// kind's pose.</summary>
    public void MirrorNet(ushort packed)
    {
        if (IsHiddenIn(packed)) Hide();
        else MirrorDormant(false);
        MirrorPose((ushort)(packed & ~DormantNetBit));
    }

    /// <summary>True once per blow, at its clip's <see cref="ImpactEvent"/>; the manager decides whom it lands on.</summary>
    public bool TakeImpact() => TakeEvent(ImpactEvent);

    /// <inheritdoc />
    public override void Shove(Vector3 direction, float speed)
    {
        // A statue or a bush that slides aside gives itself away
        if (!IsDormant) base.Shove(direction, speed);
    }

    /// <inheritdoc />
    internal override void Nudge(Vector3 delta, ChunkManager chunks)
    {
        if (!IsDormant) base.Nudge(delta, chunks);
    }

    /// <inheritdoc />
    /// <remarks>The death clip topples, crumbles or bursts the body itself; what it leaves shrinks away at the
    /// end.</remarks>
    protected override Matrix4x4 ShapeEffect(Vector3 feet)
    {
        if (!IsDying) return base.ShapeEffect(feet);
        var left = 1f - MathUtils.EaseInCubic(MathUtils.InverseLerp(1f - GardenMobConfig.DeathFadeShare, 1f, DeathProgress));
        var pivot = DeathPivot(feet);
        return Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateScale(MathF.Max(left, 0.001f))
               * Matrix4x4.CreateTranslation(pivot);
    }

    /// <summary>The point what is left of a dead body shrinks to: its feet, or a flyer's middle.</summary>
    protected virtual Vector3 DeathPivot(Vector3 feet) => Flies ? feet + new Vector3(0f, BodyHeight * 0.5f, 0f) : feet;

    /// <summary>Throws, naming the model file, unless the model has the <paramref name="parts"/> and every clip of
    /// <paramref name="clips"/>, each with the timeline events named beside it, and the idle and death clips.</summary>
    protected static void RequireModel(EntityType type, string kind, string[] parts,
        params (string Clip, string[] Events)[] clips)
    {
        EntityContract.RequireParts(type, kind, parts);
        EntityContract.RequireClip(type, kind, EntityAnimator.IdleClip);
        EntityContract.RequireClip(type, kind, DeathClip);
        foreach (var (name, events) in clips)
        {
            var clip = EntityContract.RequireClip(type, kind, name);
            foreach (var e in events) EntityContract.RequireEvent(type, kind, clip, e);
        }
    }
}
