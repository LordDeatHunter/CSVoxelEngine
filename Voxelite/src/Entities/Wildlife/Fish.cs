using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// A fish: the sea's cod, salmon and tuna and fresh water's trout and catfish are one class over one model contract
/// (<c>Body</c> &gt; <c>Head</c> &gt; <c>Jaw</c>, the fins and a tail; the clips idle, swim, dart, flop, hurt and death)
/// with their own proportions and speeds (<see cref="WildlifeConfig"/>, <see cref="FreshwaterFishConfig"/>). Neutral:
/// it wanders, in a school that follows its first fish (<see cref="Follow"/>, <see cref="SchoolSizeOf"/>: a catfish
/// keeps to itself); a threat within <see cref="WildlifeConfig.FishDartRangeBlocks"/> (further for
/// <see cref="WildlifeConfig.FishAlarmSeconds"/> after a blow) sends it fleeing on its <c>dart</c> clip.
/// Out of water it flops (<see cref="AquaticAnimal"/>). A floating fishing lure can draw a calm fish
/// (<see cref="DrawTo"/>), which then noses toward it until it bites (<see cref="Hook"/>: it thrashes about the lure and
/// heeds no threat), loses interest (<see cref="ReleaseLure"/>) or is spooked (<see cref="Spook"/>: it darts off and
/// shuns lures for <see cref="FishingConfig.SpookSeconds"/>); a landed fish leaves the water at once (<see cref="Land"/>).
/// Main thread only.
/// </summary>
public sealed class Fish : AquaticAnimal
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string CodName = "cod";
    public const string SalmonName = "salmon";
    public const string TunaName = "tuna";
    public const string TroutName = "trout";
    public const string CatfishName = "catfish";

    public const string DartClipName = "dart";
    public const string FlopClipName = "flop";

    private static readonly string[] Parts = ["Body", "Head", "Jaw", "Tail"];

    private readonly WildlifeKind _kind;
    private Fish? _leader;
    private Vector3 _schoolOffset;
    private float _alarmSeconds;
    private Vector3? _lure;
    private bool _hooked;
    private bool _landed;
    private float _lureCooldown;
    private float _spookSeconds;
    private Vector3 _spookFrom;

    public Fish(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
        : base(type, position, TuningOf(kind), spawnIn)
    {
        _kind = kind;
    }

    /// <summary>How the fish of <paramref name="kind"/> swims.</summary>
    public static FlightTuning TuningOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Cod => Tuning(WildlifeConfig.CodCruiseSpeed, WildlifeConfig.CodHoverMinBlocks, WildlifeConfig.CodHoverMaxBlocks),
        WildlifeKind.Salmon => Tuning(WildlifeConfig.SalmonCruiseSpeed, WildlifeConfig.SalmonHoverMinBlocks, WildlifeConfig.SalmonHoverMaxBlocks),
        WildlifeKind.Tuna => Tuning(WildlifeConfig.TunaCruiseSpeed, WildlifeConfig.TunaHoverMinBlocks, WildlifeConfig.TunaHoverMaxBlocks),
        WildlifeKind.Trout => Tuning(FreshwaterFishConfig.TroutCruiseSpeed, FreshwaterFishConfig.TroutHoverMinBlocks,
            FreshwaterFishConfig.TroutHoverMaxBlocks),
        WildlifeKind.Catfish => Tuning(FreshwaterFishConfig.CatfishCruiseSpeed, FreshwaterFishConfig.CatfishHoverMinBlocks,
            FreshwaterFishConfig.CatfishHoverMaxBlocks),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a fish"),
    };

    private static FlightTuning Tuning(float cruise, float hoverMin, float hoverMax) => new(
        cruise, WildlifeConfig.FishVerticalSpeed, WildlifeConfig.FishAcceleration, hoverMin, hoverMax,
        WildlifeConfig.FishMinClearanceBlocks, WildlifeConfig.FishBobBlocks, WildlifeConfig.FishBobHz);

    /// <inheritdoc />
    public override WildlifeKind Kind => _kind;

    /// <inheritdoc />
    protected override float BaseBodyHeight => HeightOf(_kind);

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => HalfExtentOf(_kind);

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.FishShoveSpeed;

    /// <summary>The body height of the fish of <paramref name="kind"/>.</summary>
    public static float HeightOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Cod => WildlifeConfig.CodHeight,
        WildlifeKind.Salmon => WildlifeConfig.SalmonHeight,
        WildlifeKind.Trout => FreshwaterFishConfig.TroutHeight,
        WildlifeKind.Catfish => FreshwaterFishConfig.CatfishHeight,
        _ => WildlifeConfig.TunaHeight,
    };

    /// <summary>Half the horizontal body edge of the fish of <paramref name="kind"/>.</summary>
    public static float HalfExtentOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Cod => WildlifeConfig.CodHalfExtent,
        WildlifeKind.Salmon => WildlifeConfig.SalmonHalfExtent,
        WildlifeKind.Trout => FreshwaterFishConfig.TroutHalfExtent,
        WildlifeKind.Catfish => FreshwaterFishConfig.CatfishHalfExtent,
        _ => WildlifeConfig.TunaHalfExtent,
    };

    /// <summary>How many fish of <paramref name="kind"/> one spawn brings, smallest and largest, the first leading the
    /// rest (<see cref="Follow"/>): a trout's quick school, a catfish alone, the sea's fish in a school of the shared
    /// size.</summary>
    public static (int Min, int Max) SchoolSizeOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Trout => (FreshwaterFishConfig.TroutSchoolMin, FreshwaterFishConfig.TroutSchoolMax),
        WildlifeKind.Catfish => (1, 1),
        _ => (WildlifeConfig.SchoolMinSize, WildlifeConfig.SchoolMaxSize),
    };

    // A fish never attacks; its one counted action slot only fills the realm mob's contract
    /// <inheritdoc />
    public override string AttackClip => EntityAnimator.IdleClip;

    /// <inheritdoc />
    protected override string? BeachedClip => FlopClipName;

    /// <inheritdoc />
    protected override string? DartClip => DartClipName;

    /// <inheritdoc />
    protected override float DartSpeed => Flight!.Value.CruiseSpeed * WildlifeConfig.FishDartSpeedFactor;

    // Fleeing, it faces the way it swims
    /// <inheritdoc />
    protected override bool FacesTarget => false;

    /// <summary>Throws, naming the model file, unless the model has the fish rig and its idle, swim, dart and
    /// flop clips.</summary>
    public static void ValidateContent(EntityType type)
    {
        RequireSwimmer(type, "Fish", Parts);
        EntityContract.RequireClip(type, "Fish", DartClipName);
        EntityContract.RequireClip(type, "Fish", FlopClipName);
    }

    /// <summary>Joins the school of <paramref name="leader"/>: while it lives, a calm fish swims to its place
    /// beside it (a fixed offset within <see cref="WildlifeConfig.SchoolSpreadBlocks"/>) instead of wandering.</summary>
    public void Follow(Fish leader)
    {
        _leader = leader;
        var spread = WildlifeConfig.SchoolSpreadBlocks;
        _schoolOffset = new Vector3(Roll(-spread, spread), Roll(-spread * 0.4f, spread * 0.4f), Roll(-spread, spread));
    }

    /// <summary>The range inside which a threat sends a fish fleeing, <paramref name="alarmed"/> after a blow, from a
    /// <paramref name="swimmer"/> in the water further.</summary>
    public static float AlertRange(bool alarmed, bool swimmer) =>
        WildlifeConfig.FishDartRangeBlocks * (alarmed ? WildlifeConfig.FishAlarmFactor : 1f)
        * (swimmer ? WildlifeConfig.FishSwimmerAlertFactor : 1f);

    /// <summary>Whether it is on a lure's hook.</summary>
    public bool IsHooked => _hooked;

    /// <summary>Whether a lure draws it (or has it hooked).</summary>
    public bool IsLured => _lure != null;

    /// <summary>Whether a lure can draw it now: alive in the water, calm, drawn by no lure, and not shunning lures after
    /// losing interest or a scare.</summary>
    public bool TakesLure => !IsDying && !IsDead && !IsBeached && !Darting && _lure == null && !_hooked
                             && _lureCooldown <= 0f && _spookSeconds <= 0f;

    /// <summary>Draws it toward the lure floating at <paramref name="lure"/> (called again as the lure drifts).</summary>
    public void DrawTo(Vector3 lure) => _lure = lure;

    /// <summary>It bites: it stays on the lure, thrashing, until the line is landed or lost.</summary>
    public void Hook() => _hooked = true;

    /// <summary>The lure lets it go calmly (reeled in, or it lost interest): it shuns lures for
    /// <paramref name="shunSeconds"/>.</summary>
    public void ReleaseLure(float shunSeconds)
    {
        _lure = null;
        _hooked = false;
        _lureCooldown = shunSeconds;
    }

    /// <summary>A lost fight scares it: off the lure, it darts away from <paramref name="from"/> and stays wary for
    /// <see cref="FishingConfig.SpookSeconds"/>, shunning lures twice as long.</summary>
    public void Spook(Vector3 from)
    {
        _lure = null;
        _hooked = false;
        _spookFrom = from;
        _spookSeconds = FishingConfig.SpookSeconds;
        _alarmSeconds = MathF.Max(_alarmSeconds, WildlifeConfig.FishAlarmSeconds);
        _lureCooldown = FishingConfig.SpookSeconds * 2f;
    }

    /// <summary>It is landed: it leaves the world at once, dropping nothing of its own (the catch rolls its loot).</summary>
    public void Land()
    {
        _landed = true;
        _lure = null;
        _hooked = false;
        BeginDying();
    }

    /// <inheritdoc />
    public override float DeathSeconds => _landed ? 0f : base.DeathSeconds;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        // On the hook it fights the line, whoever comes near
        if (_hooked) return false;
        var alarmed = _alarmSeconds > 0f;
        foreach (var target in targets)
        {
            if (target.IsImmune) continue;
            var range = AlertRange(alarmed, target.IsInWater);
            var across = new Vector2(target.Eye.X - Position.X, target.Eye.Z - Position.Z);
            if (across.LengthSquared() <= range * range) return true;
        }
        return false;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _alarmSeconds = WildlifeConfig.FishAlarmSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _alarmSeconds = MathF.Max(0f, _alarmSeconds - scaledDelta);
        _lureCooldown = MathF.Max(0f, _lureCooldown - scaledDelta);
        _spookSeconds = MathF.Max(0f, _spookSeconds - scaledDelta);
    }

    // The move it flees along; it only sets the facing, the swim goal is picked in SwimToward
    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => -toward;

    /// <inheritdoc />
    protected override void SwimToward(IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        if (target != null)
        {
            // A threat scares it off a lure that was drawing it
            if (_lure != null)
            {
                _lure = null;
                _lureCooldown = MathF.Max(_lureCooldown, WildlifeConfig.FishScaredOffLureSeconds);
            }
            Flee(target.Eye, deltaTime, chunks);
            return;
        }

        if (_spookSeconds > 0f)
        {
            Flee(_spookFrom, deltaTime, chunks);
            return;
        }

        if (_lure is { } lure)
        {
            SwimToLure(lure, deltaTime, chunks);
            return;
        }

        Darting = false;
        if (_leader is { IsDying: false } leader)
        {
            Swim(leader.Position + _schoolOffset, chasing: false, MobConfig.MobWanderSpeedFactor * 1.5f, deltaTime, chunks);
            return;
        }

        Swim(wander, chasing: false, wander == null ? 1f : MobConfig.MobWanderSpeedFactor, deltaTime, chunks);
    }

    // Straight away from the threat at its dart, a little less steeply than it came
    private void Flee(Vector3 from, float deltaTime, ChunkManager chunks)
    {
        Darting = true;
        var away = DirectionTo(from, Position);
        away.Y *= 0.5f;
        Swim(Position + away * WildlifeConfig.FishFleeBlocks, chasing: true, WildlifeConfig.FishDartSpeedFactor,
            deltaTime, chunks);
    }

    // Drawn, it leaves its cruising height over the bed (chasing) and noses up under the lure; hooked, it thrashes in a loop about it, tugging the line
    private void SwimToLure(Vector3 lure, float deltaTime, ChunkManager chunks)
    {
        Darting = _hooked;
        var goal = lure - new Vector3(0f, FishingConfig.LureNoseDepthBlocks, 0f);
        if (_hooked)
        {
            var t = AgeSeconds * FishingConfig.HookedThrashHz * MathF.Tau;
            goal += new Vector3(MathF.Sin(t), 0f, MathF.Cos(t * 0.7f)) * FishingConfig.HookedThrashBlocks;
        }
        Swim(goal, chasing: true, _hooked ? 1f : FishingConfig.LureApproachSpeedFactor, deltaTime, chunks);
    }
}
