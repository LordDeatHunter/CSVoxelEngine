using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free mining rules shared by the break loop and the tests. A block's <c>tools</c> dict
/// (tag name to minimum tier) gates it when <see cref="BlockType.RequiresTool"/> is set: the
/// held item must belong to one of those tags at or above the required tier, or the hit deals
/// nothing. A tool's <c>power</c> is that tier and nothing else — the damage a hit removes is
/// the item's <see cref="Item.BlockDamage"/>, and its pace its own <see cref="Item.HitDelayMs"/>, but only on a block it
/// is a right tool for (<see cref="IsRightTool"/>): on any other block every item mines exactly like a bare hand, so an
/// axe digs sand no faster than a fist. Worn gloves add their small share (<see cref="FistProfile.BlockDamage"/>) to every
/// such hand-like hit, a wrong tool's included, so that stays true with gloves on.
/// One punch's damage to an enemy is <see cref="Item.EntityDamage"/>; see <see cref="Combat"/>.
/// </summary>
public static class Mining
{
    /// <summary>Gap between punches for a bare hand or any item that declares no tool pace.</summary>
    public const float DefaultHitGapMs = 600f;

    /// <summary>Gap between block hits for a bare hand or an item that declares no tool pace. Mining is
    /// quicker than punching: a punch stays on <see cref="DefaultHitGapMs"/>.</summary>
    public const float DefaultBlockHitGapMs = 300f;

    /// <summary>Mining tier a bare hand counts as when a block's <c>tools</c> gate is checked.</summary>
    public const float DefaultPower = 0.5f;

    /// <summary>Damage per hit a bare hand or an item that declares no <c>blockDamage</c> deals
    /// against a block's hardness.</summary>
    public const float DefaultBlockDamage = 0.5f;

    /// <summary>State a gate check assumes when the caller has none: a full-cube log, which keeps the
    /// tool gate (only a thin tree-wood cell is exempt, see <see cref="BlockType.HandMaxThickness"/>).</summary>
    public const byte FullCubeState = WoodState.FullCube;

    /// <summary>The tool kind in a block's <see cref="BlockType.MiningTools"/> (and its <c>tools</c> table) that every blade
    /// (<see cref="IsBlade"/>) belongs to, though no tag lists them.</summary>
    public const string BladeTool = "blade";

    /// <summary>Damage per punch a bare hand or an item that declares no <c>entityDamage</c>
    /// deals to an enemy.</summary>
    public const float DefaultEntityDamage = 1f;

    /// <summary>Whether the held item may damage this block under its requiresTool gate. Never
    /// for a fluid or an unbreakable block, which nothing mines.</summary>
    public static bool CanMine(ushort blockId, Item? held, byte state = FullCubeState)
    {
        var block = BlockType.ById[blockId];
        return block is { Fluid: false, Unbreakable: false } && !Refused(block, held, state);
    }

    /// <summary>Whether <paramref name="held"/> is an axe: a member of the <c>axe</c> tag, which swings an
    /// overhead chop at what it mines instead of a punch.</summary>
    public static bool IsAxe(Item? held) => held != null && ContentRegistry.IsInTag("axe", held.Id);

    /// <summary>Hammers share the rock mining tag but keep their own grip and attack.</summary>
    public static bool IsPickaxe(Item? held) =>
        held != null && ContentRegistry.IsInTag("pickaxe", held.Id) && !IsHammer(held);

    /// <summary>Whether <paramref name="held"/> is a hammer: a member of the <c>hammer</c> tag, which works a station with a
    /// wound-up overhead blow instead of a punch, and crushes what it mines (its drops come out through the quern's recipes,
    /// <see cref="Simulation.DropManager.Crush"/>; it mines rock as a member of the <c>pickaxe</c> tag).</summary>
    public static bool IsHammer(Item? held) => held != null && ContentRegistry.IsInTag("hammer", held.Id);

    /// <summary>Whether <paramref name="held"/> is the tool of <paramref name="station"/>: a member of the station's tool
    /// tag (a hammer on an anvil, a knife on a fleshing beam), or an empty hand on a bare-handed station (a potter's
    /// table, <see cref="WorkStationProfile.BareHanded"/>), which picks and works its recipes
    /// (<see cref="Simulation.WorkStations.WorkStationManager"/>) instead of mining it. False with no station.</summary>
    public static bool IsStationTool(Item? held, WorkStationProfile? station) =>
        station != null && (station.ToolTag is { } tag ? held != null && ContentRegistry.IsInTag(tag, held.Id) : held == null);

    /// <summary>Damage one hit deals, or 0 when the block's gate refuses the held item. An
    /// unbreakable block takes no damage from anything.</summary>
    public static float HitDamage(ushort blockId, Item? held, byte state = FullCubeState)
    {
        var block = BlockType.ById[blockId];
        if (block == null || block.Fluid || block.Unbreakable) return 0f;
        return Refused(block, held, state) ? 0f : BlockDamage(held, blockId);
    }

    /// <summary>
    /// Hardness of the block in a cell with state byte <paramref name="state"/>: the block's own
    /// <see cref="BlockType.Hardness"/>, except that tree wood scales it by thickness, from
    /// <see cref="BlockType.TipHardness"/> of it at the thinnest up to all of it at a full cube
    /// (so placed, detached wood is as hard as a trunk). 0 for an unknown id.
    /// </summary>
    public static float HardnessOf(ushort blockId, byte state)
    {
        var type = BlockType.ById[blockId];
        if (type == null) return 0f;
        if (type.Renderer != BlockRenderer.TreeWood) return type.Hardness;

        var share = WoodState.IsFullCube(state) ? 1f : WoodState.Thickness(state) / (float)WoodState.FullCube;
        return type.Hardness * (type.TipHardness + (1f - type.TipHardness) * share);
    }

    /// <summary>Damage per hit the held item removes from a block; a bare hand deals the
    /// baseline. This is the item's <c>blockDamage</c>, not its mining tier (<see cref="Power"/>).</summary>
    public static float BlockDamage(Item? held) => held?.BlockDamage ?? DefaultBlockDamage;

    /// <summary>Damage per hit <paramref name="held"/> removes from <paramref name="blockId"/>: a hand's (the bare hand's
    /// plus the worn gloves' <paramref name="handBonus"/>, <see cref="UI.InventoryPanel.Equipment.HandBlockBonus"/>)
    /// unless the item is a right tool for the block (<see cref="IsRightTool"/>), then its
    /// <see cref="BlockDamage(Item?)"/>, times the block's <see cref="BlockType.BladeFactor"/> when the item is a blade (a
    /// sword cuts a cobweb fast), and never less than the hand's. The client's break loop and the server's
    /// <see cref="Networking.ServerSide.BreakProgress"/> both read this, so they agree.</summary>
    public static float BlockDamage(Item? held, ushort blockId, float handBonus = 0f)
    {
        var hand = DefaultBlockDamage + MathF.Max(handBonus, 0f);
        if (!IsRightTool(held, blockId)) return hand;
        var damage = BlockDamage(held);
        if (IsBlade(held) && BlockType.ById[blockId] is { BladeFactor: > 1f } block) damage *= block.BladeFactor;
        return MathF.Max(damage, hand);
    }

    /// <summary>Whether <paramref name="held"/> is a right tool for <paramref name="blockId"/>: a member of one of the
    /// block's <see cref="BlockType.MiningTools"/> (any blade for <see cref="BladeTool"/>), whatever its tier. A bare
    /// hand, an item that is no tool (a block, food, a staff) and a tool of another kind are not.</summary>
    public static bool IsRightTool(Item? held, ushort blockId)
    {
        if (held == null || BlockType.ById[blockId] is not { } block) return false;
        foreach (var kind in block.MiningTools)
            if (kind == BladeTool ? IsBlade(held) : ContentRegistry.IsInTag(kind, held.Id))
                return true;
        return false;
    }

    /// <summary>The tool kinds <paramref name="held"/> is a right tool of on some block (tag names, or
    /// <see cref="BladeTool"/>), in a stable order; empty for an item that mines everything like a hand (a hoe, food).
    /// What its tooltip names.</summary>
    public static IReadOnlyList<string> ToolKindsOf(Item held)
    {
        var kinds = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var block in BlockType.Types.Values)
            foreach (var kind in block.MiningTools)
                if (kind == BladeTool ? IsBlade(held) : ContentRegistry.IsInTag(kind, held.Id))
                    kinds.Add(kind);
        return [.. kinds];
    }

    /// <summary>Whether <paramref name="held"/> has an edge it can cut a block with: it slices or swings as a sword
    /// (daggers, knives, swords). What a block's <see cref="BlockType.BladeFactor"/> favors. (A scythe mines nothing:
    /// its swing reaps.)</summary>
    public static bool IsBlade(Item? held) => held is { Attack: AttackPattern.Slice or AttackPattern.Sword };

    /// <summary>Damage one punch deals to an enemy; a bare hand deals the baseline.</summary>
    public static float EntityDamage(Item? held) => held?.EntityDamage ?? DefaultEntityDamage;

    /// <summary>Mining tier of the held item: what a block's <c>tools</c> gate compares against.
    /// Deliberately not a damage number — see <see cref="BlockDamage"/>.</summary>
    public static float Power(Item? held) => held?.ToolPower ?? DefaultPower;

    /// <summary>Whether a held power meets a required power (float tiers: a 0 requirement
    /// admits any member of the tag).</summary>
    public static bool MeetsRequired(float heldPower, float requiredPower) => heldPower >= requiredPower;

    /// <summary>Seconds between punches for the held item; a bare hand uses the baseline.</summary>
    public static float HitGapSeconds(Item? held) => HitGapMs(held) / 1000f;

    /// <summary>Seconds between block hits for the held item (mining); a bare hand uses its own baseline.</summary>
    public static float BlockHitGapSeconds(Item? held) => BlockHitGapMs(held) / 1000f;

    /// <summary>Seconds between hits <paramref name="held"/> lands on <paramref name="blockId"/>, divided by
    /// <paramref name="speedFactor"/> (status effects and the mining-speed stat): a bare hand's pace unless the item is
    /// a right tool for the block (<see cref="IsRightTool"/>), then its own, and never slower than the hand's. The client's
    /// break loop and the server's <see cref="Networking.ServerSide.BreakProgress"/> both read this.</summary>
    public static float BlockHitGapSeconds(Item? held, ushort blockId, float speedFactor)
    {
        var gapMs = IsRightTool(held, blockId) ? MathF.Min(BlockHitGapMs(held), DefaultBlockHitGapMs) : DefaultBlockHitGapMs;
        return gapMs / 1000f / MathF.Max(speedFactor, 0.05f);
    }

    /// <summary>The effect-slowed mining pace: <see cref="BlockHitGapSeconds(Item?)"/> divided by
    /// <paramref name="attackFactor"/>, as <see cref="HitGapSeconds(Item?, float)"/> does for punches.</summary>
    public static float BlockHitGapSeconds(Item? held, float attackFactor) =>
        BlockHitGapSeconds(held) / MathF.Max(attackFactor, 0.05f);

    /// <summary>The effect-slowed pace: seconds between hits for the held item while a status
    /// effect scales the attacker's pace by <paramref name="attackFactor"/> (1 = unslowed, lower =
    /// slower). Only the local player's own cadence reads it; the server's
    /// <c>AttackPacing</c> and <c>BreakProgress</c> keep the unslowed overload, since they check
    /// a minimum gap and a slower client is therefore always legal.</summary>
    public static float HitGapSeconds(Item? held, float attackFactor) =>
        HitGapSeconds(held) / MathF.Max(attackFactor, 0.05f);

    /// <summary>Whether <paramref name="held"/> is a weapon: an item with its own attack pattern (sword, slice).
    /// Only a weapon's punch pace is its own and scaled by the attack-speed stat; a tool or bare hand punches
    /// at <see cref="DefaultHitGapMs"/>, however fast it mines.</summary>
    public static bool IsWeapon(Item? held) => held != null && held.Attack != AttackPattern.Punch;

    /// <summary>Seconds between punches: a weapon's own pace divided by <paramref name="attackFactor"/> (status
    /// effects and the attack-speed stat), anything else the default pace divided by <paramref name="effectFactor"/>
    /// alone.</summary>
    public static float PunchGapSeconds(Item? held, float effectFactor, float attackSpeedFactor = 1f) =>
        (IsWeapon(held) ? HitGapMs(held) : DefaultHitGapMs) / 1000f
        / MathF.Max(effectFactor * (IsWeapon(held) ? attackSpeedFactor : 1f), 0.05f);

    /// <summary>Milliseconds between punches for the held item; a bare hand or an item with no declared
    /// <c>hitDelayMs</c> uses <see cref="DefaultHitGapMs"/>.</summary>
    public static float HitGapMs(Item? held) => held?.HitDelayMs ?? DefaultHitGapMs;

    /// <summary>Milliseconds between block hits for the held item: its <c>mineDelayMs</c>, else its <c>hitDelayMs</c>; a bare
    /// hand or an item that declares neither uses <see cref="DefaultBlockHitGapMs"/>.</summary>
    public static float BlockHitGapMs(Item? held) => held?.MineDelayMs ?? held?.HitDelayMs ?? DefaultBlockHitGapMs;

    private static bool Refused(BlockType block, Item? held, byte state)
    {
        // A scythe mines nothing at all: what it cuts, its finished swing reaps (ScytheSweep)
        if (held?.Attack is AttackPattern.Scythe or AttackPattern.Whip) return true;
        if (!block.RequiresTool || block.Tools is not { Count: > 0 } tools) return false;
        // Thin tree wood (a baby tree, a twig) is punchable by hand: its thickness lives in the state byte
        if (block.Renderer == BlockRenderer.TreeWood && WoodState.Thickness(state) <= block.HandMaxThickness) return false;
        var id = held?.Id ?? BlockType.Air;
        if (id == BlockType.Air) return true;
        foreach (var (tag, required) in tools)
            if (MeetsRequired(Power(held), required) && ContentRegistry.IsInTag(tag, id))
                return false;
        return true;
    }
}
