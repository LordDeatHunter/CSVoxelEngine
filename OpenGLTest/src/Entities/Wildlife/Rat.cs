using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The rats of the caves, two hostile species of one habit: the <b>cave rat</b>, which comes in packs, and the
/// rarer, deeper <b>plague rat</b>, a little larger, twice as tough and twice as hard a biter, whose bite carries the
/// <see cref="PlagueEffect"/>. A rat <b>harries</b>: it runs in at whoever it noticed within
/// <see cref="WildlifeConfig.RatNoticeRangeBlocks"/>, bites in reach (the blow lands at its <see cref="BiteClip"/>'s
/// <see cref="ImpactEvent"/>, for a damage rolled in the species' range), then backs off for
/// <see cref="WildlifeConfig.RatRetreatSeconds"/> before it comes again, so a pack worries its prey from all sides
/// instead of standing on it. Main thread only.
/// </summary>
public sealed class Rat(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : Animal(type, position, WildlifeConfig.RatWalkSpeed, spawnIn)
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string RatName = "cave_rat";

    /// <inheritdoc cref="RatName" />
    public const string PlagueName = "plague_rat";

    /// <summary>The bite's one-shot clip, and the event in it at which the blow lands.</summary>
    public const string BiteClip = "bite";

    /// <inheritdoc cref="BiteClip" />
    public const string ImpactEvent = "impact";

    /// <summary>The status effect a plague rat's bite leaves (<c>assets/data/effects/plague.json</c>).</summary>
    public const string PlagueEffect = "plague";

    private float _biteCooldown;
    private float _retreatSeconds;

    /// <summary>Whether <paramref name="kind"/> is the plague rat.</summary>
    public static bool IsPlague(WildlifeKind kind) => kind == WildlifeKind.PlagueRat;

    /// <summary>The true body height of <paramref name="kind"/>: the plague rat is the larger.</summary>
    public static float HeightOf(WildlifeKind kind) =>
        WildlifeConfig.RatHeight * (IsPlague(kind) ? WildlifeConfig.PlagueRatSizeFactor : 1f);

    /// <summary>Half the body's horizontal edge for <paramref name="kind"/>.</summary>
    public static float HalfExtentOf(WildlifeKind kind) =>
        WildlifeConfig.RatHalfExtent * (IsPlague(kind) ? WildlifeConfig.PlagueRatSizeFactor : 1f);

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <summary>Whether it is backing off after a bite right now.</summary>
    public bool IsRetreating => _retreatSeconds > 0f;

    /// <inheritdoc />
    protected override float BaseBodyHeight => HeightOf(kind) / Type.Scale;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => HalfExtentOf(kind) / Type.Scale;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.RatShoveSpeed;

    /// <inheritdoc />
    public override bool ShowsHealthbar => true;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.RatWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.RatJumpSpeed;

    // It runs, in and out: the stroll is only for when it has noticed nobody
    /// <inheritdoc />
    protected override float GroundSpeedFactor => WildlifeConfig.RatRunSpeed / WildlifeConfig.RatWalkSpeed;

    /// <inheritdoc />
    public override string AttackClip => BiteClip;

    /// <inheritdoc />
    protected override bool FacesTarget => !IsRetreating;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        NearestThreatSquared(targets) <= WildlifeConfig.RatNoticeRangeBlocks * WildlifeConfig.RatNoticeRangeBlocks;

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups, its idle and walk clips and
    /// a bite clip carrying the impact event.</summary>
    public static void ValidateContent(EntityType type) =>
        EntityContract.RequireHumanoid(type, "Rat", BiteClip, ImpactEvent);

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _biteCooldown = MathF.Max(0f, _biteCooldown - scaledDelta);
        _retreatSeconds = MathF.Max(0f, _retreatSeconds - scaledDelta);
    }

    // Backing off it runs straight away from its prey; otherwise in, and it bites the moment it is in reach
    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (IsRetreating) return -toward;
        if (!StrikeReaches(target.Eye)) return toward;
        if (_biteCooldown > 0f) return Vector3.Zero;

        StartAttack();
        _biteCooldown = WildlifeConfig.RatBiteCooldownSeconds;
        return Vector3.Zero;
    }

    // The bite landed or not, it backs off once the blow is out
    /// <inheritdoc />
    public override bool TryTakeStrike()
    {
        if (!Animation.ConsumeEvent(ImpactEvent)) return false;
        _retreatSeconds = WildlifeConfig.RatRetreatSeconds;
        return true;
    }

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => MobTargets.InMeleeReach(Position, eye, WildlifeConfig.RatBiteReach);

    /// <summary>One bite's damage, rolled anew each time it is read: <see cref="WildlifeConfig.RatBiteDamageMin"/>..
    /// <see cref="WildlifeConfig.RatBiteDamageMax"/>, times <see cref="WildlifeConfig.PlagueRatFactor"/> for the
    /// plague rat.</summary>
    public override int StrikeDamage =>
        Random.Shared.Next(WildlifeConfig.RatBiteDamageMin, WildlifeConfig.RatBiteDamageMax + 1)
        * (IsPlague(kind) ? WildlifeConfig.PlagueRatFactor : 1);

    /// <inheritdoc />
    public override string? StrikeEffect => IsPlague(kind) ? PlagueEffect : null;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => WildlifeConfig.RatKnockbackSpeed;
}
