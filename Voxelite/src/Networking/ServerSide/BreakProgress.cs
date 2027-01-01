using System;
using System.Collections.Generic;
using VoxelEngine.Interaction;
using VoxelEngine.Items;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>What the server made of a <see cref="NetIntentKind.BreakComplete"/>.</summary>
public enum BreakVerdict
{
    /// <summary>The block breaks.</summary>
    Break,
    /// <summary>No mining was started (or the last one already ended).</summary>
    NotStarted,
    /// <summary>The completion names another cell, or the cell no longer holds the block mined.</summary>
    OtherTarget,
    /// <summary>The held item changed since mining started, which restarts the break.</summary>
    HeldChanged,
    /// <summary>The block's <c>requiresTool</c> gate refuses the held item: it takes no damage.</summary>
    ToolRefused,
    /// <summary>Not enough hits fit into the time since mining started.</summary>
    TooFast,
    /// <summary>The block is unbreakable (<see cref="BlockType.IsUnbreakable"/>): it can never be
    /// broken, not even in creative.</summary>
    Unbreakable,
}

/// <summary>
/// One player's mining on the server, the authoritative twin of the client's hold-to-mine loop in
/// <see cref="VoxelEngine.Interaction.LeftClickAction.UpdateBlockBreaking"/>. <see cref="Start"/>
/// records the target, the held item and when mining began; <see cref="Complete"/> breaks the
/// block only when the hits the held item lands at its pace since then add up to the block's
/// hardness, exactly as the client counts them:
/// the first hit lands the moment mining starts and one more every
/// <see cref="Mining.BlockHitGapSeconds(Item?, ushort, float)"/>, each removing
/// <see cref="Mining.BlockDamage(Item?, ushort, float)"/> (a wrong tool's both the hand's, worn gloves' share included), counted on from the damage the
/// block already took (<see cref="MinedDamage"/>) and what other players deal to it meanwhile (<see cref="AddPrior"/>).
/// <see cref="Abort"/> ends a break short of breaking and says how much of
/// the damage the client claims its own clock allows, which the block keeps. A changed
/// target or held item restarts the break, a refused tool never completes it, and a creative
/// player breaks at once, except an unbreakable block, which nobody breaks. Any verdict ends the
/// current break. GL-free; main thread only.
/// </summary>
public sealed class BreakProgress
{
    // Hits past this many are treated as never: an item with (next to) no block damage
    private const int MaxHits = 1_000_000;

    private bool _active;
    private int _x;
    private int _y;
    private int _z;
    private ushort _blockId;
    private ushort _heldId;
    private int _heldInstance;
    private bool _allowed;
    private double _startedAt;
    private double _requiredSeconds;
    private float _priorDamage;
    private float _hitDamage;
    private float _hitGapSeconds;
    private float _hardness;

    private int _face;
    private int _swingsShown;

    /// <summary>The side face (0..3, -1 for a top or bottom) the break in progress was started on, which a chopped
    /// trunk shows its bite in.</summary>
    public int Face => _face;

    /// <summary>The rest of a wide trunk's row, which shares every hit of the break (<see cref="ChopRow"/>); empty for
    /// anything else.</summary>
    public IReadOnlyList<(int X, int Y, int Z)> Row { get; private set; } = [];

    /// <summary>Whether a break is in progress.</summary>
    public bool IsActive => _active;

    /// <summary>The cell being mined.</summary>
    public (int X, int Y, int Z) Cell => (_x, _y, _z);

    /// <summary>The block being mined.</summary>
    public ushort BlockId => _blockId;

    /// <summary>What one hit of the break takes off the block (its share, with a <see cref="Row"/>); 0 when the tool is refused or nothing is mined.</summary>
    public float HitDamage => _active && _allowed ? _hitDamage : 0f;

    /// <summary>What the block has taken in all by the hits shown so far (<see cref="TakeSwing"/>), always short of its
    /// hardness: only a completion breaks it.</summary>
    public float DamageDealt => ShortOfBreaking(_priorDamage + (_swingsShown + 1) * HitDamage);

    /// <summary>Whether the break in progress is of this cell.</summary>
    public bool IsOn(int x, int y, int z) => _active && x == _x && y == _y && z == _z;

    /// <summary>Another player dealt <paramref name="damage"/> to the block being mined: this break needs that much less.</summary>
    public void AddPrior(float damage)
    {
        if (!_active || _hardness <= 0f) return;
        _priorDamage = ShortOfBreaking(_priorDamage + damage);
        _requiredSeconds = RequiredSeconds(_hardness, _hitDamage, _hitGapSeconds, _priorDamage);
    }

    private float ShortOfBreaking(float damage) => Math.Max(0f, Math.Min(damage, MathF.BitDecrement(_hardness)));

    /// <summary>
    /// Starts (or restarts) mining the cell (<paramref name="x"/>, <paramref name="y"/>,
    /// <paramref name="z"/>) holding <paramref name="blockId"/> with state <paramref name="state"/>,
    /// with <paramref name="held"/> in hand (identified by <paramref name="heldId"/> and, for a tool,
    /// its <paramref name="heldInstance"/>), at server time <paramref name="now"/>; <paramref name="handBonus"/> is the
    /// worn gloves' share of a hand-like hit (<see cref="UI.InventoryPanel.Equipment.HandBlockBonus"/>).
    /// <paramref name="row"/> is the rest of the trunk's row the hits are shared out over.
    /// </summary>
    public void Start(int x, int y, int z, ushort blockId, byte state, Item? held, ushort heldId, int heldInstance,
        double now, float speedFactor = 1f, float priorDamage = 0f, int face = -1, float handBonus = 0f,
        IReadOnlyList<(int X, int Y, int Z)>? row = null)
    {
        _face = face;
        Row = row ?? [];
        _swingsShown = 0;
        _active = true;
        (_x, _y, _z) = (x, y, z);
        _blockId = blockId;
        _heldId = heldId;
        _heldInstance = heldInstance;
        _allowed = Mining.CanMine(blockId, held, state);
        _startedAt = now;
        _hardness = Mining.HardnessOf(blockId, state);
        _priorDamage = Math.Max(0f, priorDamage);
        _hitDamage = Mining.BlockDamage(held, blockId, handBonus) / (Row.Count + 1);
        _hitGapSeconds = Mining.BlockHitGapSeconds(held, blockId, speedFactor);
        _requiredSeconds = RequiredSeconds(_hardness, _hitDamage, _hitGapSeconds, _priorDamage);
    }

    /// <summary>
    /// Whether the player is still swinging at the break at server time <paramref name="now"/>: a break is in
    /// progress and has not run past the time it needs (or <see cref="NetworkConfig.NetBreakSwingCapSeconds"/> for one
    /// that never completes) plus a grace, so a lost abort cannot leave the others watching a swing forever.
    /// </summary>
    public bool IsSwinging(double now) =>
        _active && now - _startedAt <= Math.Min(_requiredSeconds, NetworkConfig.NetBreakSwingCapSeconds)
            + NetworkConfig.NetBreakSwingGraceSeconds;

    /// <summary>
    /// True once for every hit of the break in progress that has landed by server time <paramref name="now"/> past
    /// the first (which the start itself shows), while <see cref="IsSwinging"/>: the server shows the others one swing
    /// per hit of a held break, at the held item's pace, though the client only reports the start and the end.
    /// </summary>
    public bool TakeSwing(double now)
    {
        if (!IsSwinging(now) || _hitGapSeconds <= 0f) return false;
        var hits = (int)Math.Min(MaxHits, Math.Floor((now - _startedAt) / _hitGapSeconds));
        if (hits <= _swingsShown) return false;
        _swingsShown = hits;
        return true;
    }

    /// <summary>
    /// Ends the break of the cell (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) short of breaking,
    /// the client claiming <paramref name="claimedDamage"/> dealt in all, at server time <paramref name="now"/>.
    /// Returns the damage the cell keeps: the claim held between the damage it started with and what the hits
    /// that fit since the start (plus <paramref name="slackSeconds"/>) could deal, and always short of its hardness;
    /// a refused tool deals none. False, ending nothing, when no break of that cell is in progress.
    /// </summary>
    public bool Abort(int x, int y, int z, float claimedDamage, double now, double slackSeconds, out float keptDamage)
    {
        keptDamage = 0f;
        if (!_active || x != _x || y != _y || z != _z) return false;
        _active = false;
        keptDamage = _priorDamage;
        if (!_allowed || _hitDamage <= 0f) return true;

        var elapsed = Math.Max(0.0, now - _startedAt + slackSeconds);
        var hits = _hitGapSeconds <= 0f ? MaxHits : (int)Math.Min(MaxHits, Math.Floor(elapsed / _hitGapSeconds) + 1);
        var most = _priorDamage + hits * _hitDamage;
        keptDamage = Math.Clamp(claimedDamage, _priorDamage, Math.Min(most, MathF.BitDecrement(_hardness)));
        return true;
    }

    /// <summary>
    /// Judges a completion of the cell holding <paramref name="blockId"/> now, with the held item
    /// now identified by <paramref name="heldId"/>/<paramref name="heldInstance"/>, at server time
    /// <paramref name="now"/>. <paramref name="slackSeconds"/> forgives the start arriving later
    /// than the completion relative to when the client sent them (network jitter).
    /// </summary>
    public BreakVerdict Complete(int x, int y, int z, ushort blockId, ushort heldId, int heldInstance, bool creative,
        double now, double slackSeconds)
    {
        var verdict = Judge(x, y, z, blockId, heldId, heldInstance, creative, now, slackSeconds);
        _active = false;
        return verdict;
    }

    /// <summary>Abandons any break in progress.</summary>
    public void Reset() => _active = false;

    private BreakVerdict Judge(int x, int y, int z, ushort blockId, ushort heldId, int heldInstance, bool creative,
        double now, double slackSeconds)
    {
        if (BlockType.IsUnbreakable(blockId)) return BreakVerdict.Unbreakable;
        if (creative) return BreakVerdict.Break;
        if (!_active) return BreakVerdict.NotStarted;
        if (x != _x || y != _y || z != _z || blockId != _blockId) return BreakVerdict.OtherTarget;
        if (heldId != _heldId || heldInstance != _heldInstance) return BreakVerdict.HeldChanged;
        if (!_allowed) return BreakVerdict.ToolRefused;
        return now - _startedAt + slackSeconds >= _requiredSeconds ? BreakVerdict.Break : BreakVerdict.TooFast;
    }

    /// <summary>
    /// Seconds from the first hit to the hit that breaks a block of <paramref name="hardness"/> when
    /// each hit deals <paramref name="damage"/> every <paramref name="hitGapSeconds"/>: hits are
    /// summed in float exactly like the client's loop, so both agree on the count. 0 for a block of
    /// hardness 0 (it pops on first contact); infinity when no number of hits would ever do it.
    /// <paramref name="priorDamage"/> is what the block already took, the count's start.
    /// </summary>
    public static double RequiredSeconds(float hardness, float damage, float hitGapSeconds, float priorDamage = 0f)
    {
        if (hardness <= 0f) return 0.0;
        if (damage <= 0f || hardness / damage > MaxHits) return double.PositiveInfinity;
        var dealt = priorDamage;
        var hits = 0;
        while (dealt < hardness)
        {
            dealt += damage;
            hits++;
        }
        return (hits - 1) * (double)Math.Max(0f, hitGapSeconds);
    }
}
