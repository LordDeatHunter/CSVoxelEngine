using System;
using System.Collections.Generic;
using System.IO;
using VoxelEngine.Content.Quests;
using VoxelEngine.Quests;

namespace VoxelEngine.Content.Loot;

/// <summary>
/// Champion loot (plans/COMBAT.md CB-10), from <c>data/loot/champion/tiers.json</c>: a champion rolls its own loot again,
/// then has <see cref="Chance"/> of one roll from the table of the highest age tier its killer reached (the last tier whose
/// quest the killer's log completed; the first tier needs no quest), and every boss bonus whose quest the killer completed
/// has its own chance of one roll of its table. Data only: which quests mark the tiers and what each table drops are JSON.
/// Every quest and table is checked when it loads, after the quests and the loot tables.
/// </summary>
public sealed class ChampionLootTiers
{
    /// <summary>One age tier: the quest that reaches it (null for the first) and its table.</summary>
    public sealed record Tier(QuestType? Quest, LootTable Table);

    /// <summary>One boss bonus: the quest that earns it, its table and its chance.</summary>
    public sealed record Bonus(QuestType Quest, LootTable Table, float Chance);

    private ChampionLootTiers(float chance, IReadOnlyList<Tier> tiers, IReadOnlyList<Bonus> bonuses)
    {
        Chance = chance;
        Tiers = tiers;
        Bonuses = bonuses;
    }

    /// <summary>The tiers loaded last, or null before content loads (no champion bonus loot at all).</summary>
    public static ChampionLootTiers? Current { get; private set; }

    /// <summary>The chance of the tier roll.</summary>
    public float Chance { get; }

    /// <summary>The age tiers, in order.</summary>
    public IReadOnlyList<Tier> Tiers { get; }

    /// <summary>The boss bonuses.</summary>
    public IReadOnlyList<Bonus> Bonuses { get; }

    /// <summary>The table of the highest tier <paramref name="killer"/> reached (the first tier for no killer, or a killer
    /// that completed none of the tier quests).</summary>
    public LootTable TableFor(QuestLog? killer)
    {
        var table = Tiers[0].Table;
        foreach (var tier in Tiers)
            if (tier.Quest == null || killer?.IsComplete(tier.Quest) == true)
                table = tier.Table;
        return table;
    }

    /// <summary>
    /// The champion extra a kill adds to <paramref name="into"/>: the tier roll at <see cref="Chance"/>, then every bonus
    /// the <paramref name="killer"/> earned at its own chance. <paramref name="roll"/> gives uniform numbers in 0..1.
    /// </summary>
    public void Roll(QuestLog? killer, LootContext context, List<ushort> into, Func<float> roll)
    {
        if (roll() < Chance) TableFor(killer).Roll(context, into);
        if (killer == null) return;
        foreach (var bonus in Bonuses)
            if (killer.IsComplete(bonus.Quest) && roll() < bonus.Chance)
                bonus.Table.Roll(context, into);
    }

    /// <summary>Loads and checks <paramref name="path"/>: every quest must exist in the quest book and every table among the
    /// loot tables, and there must be a first tier with no quest; a missing file means no champion bonus loot.</summary>
    internal static void Load(string path)
    {
        Current = null;
        if (!File.Exists(path)) return;
        var definition = ContentFiles.ReadJson<Definition>(path);
        if (definition.Tiers is not { Count: > 0 } tiers || tiers[0].Quest != null)
            throw new InvalidOperationException($"'{path}' needs a first tier with no quest.");
        if (!(definition.Chance >= 0f && definition.Chance <= 1f))
            throw new InvalidOperationException($"'{path}' has chance {definition.Chance}; expected 0..1.");
        var loadedTiers = new List<Tier>();
        foreach (var tier in tiers)
            loadedTiers.Add(new Tier(tier.Quest == null ? null : QuestOf(tier.Quest, path), TableOf(tier.Table, path)));
        var loadedBonuses = new List<Bonus>();
        foreach (var bonus in definition.Bonuses ?? [])
        {
            if (!(bonus.Chance >= 0f && bonus.Chance <= 1f))
                throw new InvalidOperationException($"'{path}' has a bonus chance {bonus.Chance}; expected 0..1.");
            loadedBonuses.Add(new Bonus(QuestOf(bonus.Quest, path), TableOf(bonus.Table, path), bonus.Chance));
        }
        Current = new ChampionLootTiers(definition.Chance, loadedTiers, loadedBonuses);
    }

    /// <summary>Forgets the loaded tiers (content reset).</summary>
    internal static void Reset() => Current = null;

    private static QuestType QuestOf(string? id, string path) =>
        id != null && QuestRegistry.Book.TryGet(id, out var quest)
            ? quest
            : throw new InvalidOperationException($"'{path}' names unknown quest '{id}'.");

    private static LootTable TableOf(string? name, string path) =>
        name != null && ContentRegistry.LootTableFor(name) is { } table
            ? table
            : throw new InvalidOperationException($"'{path}' names unknown loot table '{name}'.");

    private sealed class Definition
    {
        public float Chance { get; set; }
        public List<TierDefinition>? Tiers { get; set; }
        public List<BonusDefinition>? Bonuses { get; set; }
    }

    private sealed class TierDefinition
    {
        public string? Quest { get; set; }
        public string? Table { get; set; }
    }

    private sealed class BonusDefinition
    {
        public string? Quest { get; set; }
        public string? Table { get; set; }
        public float Chance { get; set; }
    }
}
