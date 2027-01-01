namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One kind of stalking cat's numbers (<see cref="JungleStalker"/>): its body, gaits, how far it notices prey, the
/// band it pounces from, how long its crouch warns, the leap, the blow, how long it backs off and waits, whether it
/// hunts <see cref="Hidden"/> (no health bar until it is hurt or has pounced) and the status effect its bite leaves.
/// </summary>
public readonly record struct StalkerTuning(float Height, float HalfExtent, float ShoveSpeed, float WalkSpeed,
    float RunSpeed, float JumpSpeed, float NoticeRangeBlocks, float PounceRangeBlocks, float PounceMinBlocks,
    float CrouchSeconds, float PounceSpeed, float PounceLift, float StrikeReach, int PounceDamage,
    float KnockbackSpeed, float KnockbackLift, float RetreatSeconds, float PounceCooldownSeconds, bool Hidden,
    string? BiteEffect)
{
    /// <summary>The jungle stalker: a lone, hidden hunter with a heavy pounce.</summary>
    public static readonly StalkerTuning Jungle = new(WildlifeConfig.StalkerHeight, WildlifeConfig.StalkerHalfExtent,
        WildlifeConfig.StalkerShoveSpeed, WildlifeConfig.StalkerWalkSpeed, WildlifeConfig.StalkerRunSpeed,
        WildlifeConfig.StalkerJumpSpeed, WildlifeConfig.StalkerNoticeRangeBlocks, WildlifeConfig.StalkerPounceRangeBlocks,
        WildlifeConfig.StalkerPounceMinBlocks, WildlifeConfig.StalkerCrouchSeconds, WildlifeConfig.StalkerPounceSpeed,
        WildlifeConfig.StalkerPounceLift, WildlifeConfig.StalkerStrikeReach, WildlifeConfig.StalkerPounceDamage,
        WildlifeConfig.StalkerKnockbackSpeed, WildlifeConfig.StalkerKnockbackLift, WildlifeConfig.StalkerRetreatSeconds,
        WildlifeConfig.StalkerPounceCooldownSeconds, Hidden: true, BiteEffect: null);

    /// <summary>The frost stalker: a pack hunter in the open, quicker back on its prey, whose bite leaves frostburn.</summary>
    public static readonly StalkerTuning Frost = new(FrostMobConfig.StalkerHeight, FrostMobConfig.StalkerHalfExtent,
        FrostMobConfig.StalkerShoveSpeed, FrostMobConfig.StalkerWalkSpeed, FrostMobConfig.StalkerRunSpeed,
        FrostMobConfig.StalkerJumpSpeed, FrostMobConfig.StalkerNoticeRangeBlocks, FrostMobConfig.StalkerPounceRangeBlocks,
        FrostMobConfig.StalkerPounceMinBlocks, FrostMobConfig.StalkerCrouchSeconds, FrostMobConfig.StalkerPounceSpeed,
        FrostMobConfig.StalkerPounceLift, FrostMobConfig.StalkerStrikeReach, FrostMobConfig.StalkerPounceDamage,
        FrostMobConfig.StalkerKnockbackSpeed, FrostMobConfig.StalkerKnockbackLift, FrostMobConfig.StalkerRetreatSeconds,
        FrostMobConfig.StalkerPounceCooldownSeconds, Hidden: false, BiteEffect: FrostMobConfig.StalkerBiteEffect);
}
