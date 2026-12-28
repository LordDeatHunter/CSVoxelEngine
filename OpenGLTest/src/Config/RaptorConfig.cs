namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the raptor (<c>Raptor</c>, <c>Simulation.Dinosaurs.RaptorPacks</c>), the pack hunter of the underground jungle:
/// its body, how the pack closes in, spreads round its prey and sends one member in at a time, and its bite and leap. Made
/// for a player fresh from the pharaoh, beside the sandworm: one alone is no fight at all (it runs), three to five
/// together are. Speeds are blocks per second, times seconds, damage hit points.
/// </summary>
public static class RaptorConfig
{
    // --- Body: two blocks to the crest, three and a half from snout to tail tip ---
    public const float Height = 1.75f;
    public const float HalfExtent = 0.5f;
    public const float ShoveSpeed = 4f;
    public const float JumpSpeed = 9f;
    public const float DeathSeconds = 2.2f;

    // --- Pace. The walk, stalk and run clips are authored at the *ClipSpeed values; a player walks at 8 ---
    public const float WalkSpeed = 2f;
    public const float StalkSpeed = 2.3f;
    public const float StalkClipSpeed = 1.21f;
    public const float ProwlSpeed = 5.8f;
    public const float RunSpeed = 9f;

    // --- The pack: raptors within PackRangeBlocks of one another hunt together. They notice a player within
    // NoticeRangeBlocks and stalk; the hunt opens (they run) once one is within OpenRangeBlocks, one is hurt, or
    // StalkSeconds have passed, and they keep after their prey out to HuntRangeBlocks, for RousedSeconds past the last
    // sign of it. RaptorPacks briefs them every BriefSeconds ---
    public const float PackRangeBlocks = 28f;
    public const float NoticeRangeBlocks = 24f;
    public const float OpenRangeBlocks = 11f;
    public const float HuntRangeBlocks = 40f;
    public const float StalkSeconds = 9f;
    public const float RousedSeconds = 8f;
    public const float BriefSeconds = 0.25f;

    // --- The ring: they spread at RingBlocks round the prey. Those who hold its eyes stand within HoldSpreadDegrees of
    // where it looks; the flankers wait FlankDegrees round to either side, drifting FlankDriftDegrees back and forth ---
    public const float RingBlocks = 6.5f;
    public const float RingSlackBlocks = 1.1f;
    public const float HoldSpreadDegrees = 28f;
    public const float FlankDegrees = 115f;
    public const float FlankDriftDegrees = 25f;
    public const float FlankDriftHz = 0.11f;

    // --- The leap: one at a time, at least PackLeapGapSeconds after the last of the pack, from LeapMinBlocks to
    // LeapMaxBlocks off with a clear line, after its crouch (the tell). It flies at LeapSpeed with LeapLift, its body the
    // blow for LeapSeconds, then falls back for RetreatSeconds; one that finds no opening in LeapPatienceSeconds hands the
    // turn on ---
    public const float PackLeapGapSeconds = 2.6f;
    public const float LeapCooldownSeconds = 6f;
    public const float LeapPatienceSeconds = 4.5f;
    public const float LeapMinBlocks = 3f;
    public const float LeapMaxBlocks = 8.5f;
    public const float LeapSpeed = 13f;
    public const float LeapLift = 6.5f;
    public const float LeapSeconds = 0.8f;
    public const float RetreatSeconds = 1.5f;
    public const int LeapDamage = 36;
    public const float LeapKnockbackSpeed = 9f;
    public const float LeapKnockbackLift = 4f;

    // --- The bite: anybody within BiteReach of its middle and in front of it ---
    public const float BiteReach = 2.3f;
    public const float BiteCooldownSeconds = 1.5f;
    public const int BiteDamage = 28;
    public const float BiteKnockbackSpeed = 4f;

    // --- Calls: whoever holds the prey's eyes calls every CallMin..MaxSeconds, and the rest answer within
    // AnswerMin..MaxSeconds; at ease one calls now and then ---
    public const float CallMinSeconds = 5f;
    public const float CallMaxSeconds = 9f;
    public const float AnswerMinSeconds = 0.5f;
    public const float AnswerMaxSeconds = 1.6f;
    public const float IdleCallMinSeconds = 14f;
    public const float IdleCallMaxSeconds = 40f;
}
