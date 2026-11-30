using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The critters that dart away, four species of one habit: the <b>mouse</b> of the grasslands and woods, the
/// <b>lizard</b> of the desert and savanna days, the <b>grasshopper</b> of the steppe (its walk is a run of hops) and
/// the <b>jerboa</b> of the desert nights (a hopper too). One strolls about until somebody a hit could hurt comes
/// within its <see cref="SkittishTuning.RangeBlocks"/>; then it bolts straight away from them, veering a little, at
/// <see cref="SkittishTuning.DartFactor"/> times its walk for <see cref="WildlifeConfig.SkittishFleeSeconds"/>, and
/// keeps bolting while they keep near. Still a critter of one hit point (<see cref="Critter"/>). A client reads the
/// dash from the mirrored velocity. Main thread only.
/// </summary>
public sealed class SkittishCritter(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : Critter(type, position, TuningOf(kind).WalkSpeed, spawnIn)
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string MouseName = "mouse";

    /// <inheritdoc cref="MouseName" />
    public const string LizardName = "lizard";

    /// <inheritdoc cref="MouseName" />
    public const string GrasshopperName = "grasshopper";

    /// <inheritdoc cref="MouseName" />
    public const string JerboaName = "jerboa";

    private readonly SkittishTuning _tuning = TuningOf(kind);
    private float _fleeSeconds;
    private float _veer;

    /// <summary>The numbers of <paramref name="kind"/> (<see cref="WildlifeConfig"/>).</summary>
    public static SkittishTuning TuningOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Mouse => WildlifeConfig.MouseTuning,
        WildlifeKind.Lizard => WildlifeConfig.LizardTuning,
        WildlifeKind.Grasshopper => WildlifeConfig.GrasshopperTuning,
        WildlifeKind.Jerboa => WildlifeConfig.JerboaTuning,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a skittish critter"),
    };

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <summary>Whether it is bolting from somebody right now.</summary>
    public bool IsFleeing => _fleeSeconds > 0f;

    /// <inheritdoc />
    protected override float DrawnHeight => _tuning.Height;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => _tuning.HalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => _tuning.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => _tuning.JumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => IsFleeing ? _tuning.DartFactor : 1f;

    /// <inheritdoc />
    protected override bool FacesTarget => false;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        IsFleeing || NearestThreatSquared(targets) <= _tuning.RangeBlocks * _tuning.RangeBlocks;

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => target.IsImmune;

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and idle and walk clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateWalker(type, "SkittishCritter");

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta) =>
        _fleeSeconds = MathF.Max(0f, _fleeSeconds - scaledDelta);

    // Near enough it bolts (a new flight picks its own veer); bolting, it runs straight away from them
    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (dist <= _tuning.RangeBlocks)
        {
            if (!IsFleeing)
                _veer = (Random.Shared.NextSingle() * 2f - 1f) * WildlifeConfig.SkittishVeerDegrees * (MathF.PI / 180f);
            _fleeSeconds = WildlifeConfig.SkittishFleeSeconds;
        }

        if (!IsFleeing) return Vector3.Zero;
        var (sin, cos) = MathF.SinCos(_veer);
        return new Vector3(-(toward.X * cos - toward.Z * sin), 0f, -(toward.X * sin + toward.Z * cos));
    }
}
