namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One species' numbers among the animals that charge (<see cref="Boar"/>: the boar, the dire boar, the buffalo, the moose): its
/// true body height and half width, its walk and charge speeds, how fast a player shoves it aside, and its gore's reach
/// (from the body center), damage and knockback. <see cref="AngerSeconds"/> is how long it stays angry;
/// one that <see cref="HoldsGrudge"/> counts that from its last sight of whoever it is after, any other from the moment
/// it was wronged, so it soon calms down however near they stay. <see cref="NoticeRangeBlocks"/> above 0 makes it angry
/// at anyone it notices that near; one that also <see cref="WarnsFirst"/> lets them off if they are out of that range by the
/// time its threat display ends.
/// </summary>
public readonly record struct ChargerTuning(float Height, float HalfExtent, float WalkSpeed, float ChargeSpeed,
    float ShoveSpeed, float GoreReach, int GoreDamage, float KnockbackSpeed, float KnockbackLift, float AngerSeconds,
    bool HoldsGrudge = true, float NoticeRangeBlocks = 0f, bool WarnsFirst = false);
