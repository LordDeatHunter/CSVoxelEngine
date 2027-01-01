using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Items;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// What an entry's page writes, GL-free: what the thing is and does, its numbers (equipment's as bars), where it comes from,
/// and in the Codex Arcana its aspects and deeper text (<see cref="GuideLore"/>). An unknown thing's page says nothing
/// but how to come to know it. Also the words of the sections themselves.
/// </summary>
public static class GuideNotes
{
    // The tooltip lines a stat bar says better
    private static readonly string[] BarredLines = ["Damage ", "Durability ", "Power ", "Block damage "];

    /// <summary>A section's name.</summary>
    public static string Title(GuideSection section) => section.ToString();

    /// <summary>What a section says while nothing in it is known.</summary>
    public static string Empty(GuideSection section) => section switch
    {
        GuideSection.Blocks => "No block is written here yet. Mine one, pick one up or craft one, and its page fills itself in.",
        GuideSection.Items => "No item is written here yet. Whatever you pick up, craft or take out of a chest gets a page.",
        GuideSection.Creatures => "No creature is written here yet. Hit one to learn about it, if you dare.",
        _ => "No structure is known.",
    };

    /// <summary>The page of <paramref name="entry"/> as it stands for the player; <paramref name="codex"/> when the book in
    /// hand is the Codex Arcana.</summary>
    public static List<GuideLine> Describe(GuideEntry entry, Inventory inventory, bool codex)
    {
        var lines = new List<GuideLine>();
        if (!entry.IsKnownTo(inventory))
        {
            lines.Add(new GuideLine(GuideLineKind.Faint, "You know too little to write about this."));
            return lines;
        }
        if (entry.Creature is { } creature) AddCreature(lines, entry, creature, inventory);
        else if (entry.Pattern is { } pattern)
            lines.Add(new GuideLine(GuideLineKind.Body, pattern.Anchor.Description ?? ""));
        else AddThing(lines, entry.Id, inventory);
        if (codex) AddArcane(lines, entry, inventory);
        return lines;
    }

    private static void AddThing(List<GuideLine> lines, ushort id, Inventory inventory)
    {
        var tooltip = ItemTooltip.Lines(id, null, inventory.Equipment, out _);
        lines.Add(new GuideLine(GuideLineKind.Kind, tooltip.Count > 1 ? tooltip[1] : ""));
        var item = ItemRegistry.TryGet(id);
        if (item?.Description is { } description) lines.Add(new GuideLine(GuideLineKind.Body, description));
        var stats = item != null ? GuideStats.Of(item, inventory) : [];
        lines.AddRange(stats.Select(stat => new GuideLine(GuideLineKind.Stat, "", stat)));
        if (stats.Count > 0) lines.Add(new GuideLine(GuideLineKind.Faint, "A full bar is the best you know of its kind."));

        // Everything else its tooltip tells, but for the kind and the text above and what the bars say
        var gear = item is GearItem worn ? worn.Info.Modifiers.Where(m => m.Value > 0f).Select(GearText.Line).ToHashSet() : [];
        foreach (var line in tooltip.Skip(2))
        {
            var isBarred = stats.Count > 0 && (gear.Contains(line) || BarredLines.Any(b => line.StartsWith(b, StringComparison.Ordinal)));
            // A lantern's own fuel is that lantern's, not the kind's
            if (isBarred || line == item?.Description?.Trim() || BlockType.ById[id]?.Lantern == true && line.StartsWith("Fuel ", StringComparison.Ordinal))
                continue;
            lines.Add(new GuideLine(GuideLineKind.Body, line));
        }
        lines.AddRange(GuideSources.Of(id, inventory).Select(line => new GuideLine(GuideLineKind.Faint, line)));
    }

    private static void AddCreature(List<GuideLine> lines, GuideEntry entry, EntityType creature, Inventory inventory)
    {
        lines.Add(new GuideLine(GuideLineKind.Kind, creature.Attitude == EntityAttitude.Hostile ? "Hostile" : "Leaves you alone"));
        if (creature.Description is { } description) lines.Add(new GuideLine(GuideLineKind.Body, description));
        lines.Add(new GuideLine(GuideLineKind.Body, $"Health {creature.MaxHealth}"));
        if (creature.WeakTo.Count > 0) lines.Add(new GuideLine(GuideLineKind.Body, "Weak to: " + EffectNames(creature.WeakTo)));
        if (creature.FireProof) lines.Add(new GuideLine(GuideLineKind.Body, "Fire and lava do nothing to it."));
        else if (creature.Immune.Count > 0) lines.Add(new GuideLine(GuideLineKind.Body, "Immune to: " + EffectNames(creature.Immune)));
        if (creature.Tame is { } tame) AddFoods(lines, tame, GuideLore.IsResearched(entry, inventory), inventory);
        if (GuideSources.LeftBy(creature, inventory) is { } left) lines.Add(new GuideLine(GuideLineKind.Faint, left));
    }

    // A researched creature names every food it likes; before that only those its reader has held
    private static void AddFoods(List<GuideLine> lines, TameSpec tame, bool researched, Inventory inventory)
    {
        var foods = tame.Foods().Where(id => researched || inventory.Knows(id)).ToList();
        if (researched)
        {
            lines.Add(new GuideLine(GuideLineKind.Body, "Tamed with:"));
            foreach (var pair in foods.Chunk(2))
                lines.Add(new GuideLine(GuideLineKind.Foods, string.Join(", ", pair.Select(Inventory.DisplayName)),
                    Food: pair[0], OtherFood: pair.Length > 1 ? pair[1] : (ushort)0));
            return;
        }
        lines.Add(new GuideLine(GuideLineKind.Body, foods.Count > 0
            ? $"Tamed with: {string.Join(", ", foods.Select(Inventory.DisplayName))}"
            : "It can be tamed with a food you have not held yet."));
        lines.Add(new GuideLine(GuideLineKind.Faint, "Study it with the Codex Arcana to learn every food it likes."));
    }

    // The codex's own part: the aspects of a studied thing and its deeper text, or that there is more to learn
    private static void AddArcane(List<GuideLine> lines, GuideEntry entry, Inventory inventory)
    {
        var studied = GuideLore.IsStudied(entry, inventory);
        if (studied) lines.Add(new GuideLine(GuideLineKind.Aspects, "Aspects"));
        else if (GuideLore.CarriesAspects(entry))
            lines.Add(new GuideLine(GuideLineKind.Faint, "The book has not studied it yet. Hold right-click on it, or lay it on the study page."));
        if (GuideLore.Open(entry, inventory) is not { } lore) return;
        lines.Add(new GuideLine(GuideLineKind.Heading, "What the codex adds"));
        lines.Add(new GuideLine(GuideLineKind.Body, lore));
    }

    private static string EffectNames(IEnumerable<string> effects) =>
        string.Join(", ", effects.Order(StringComparer.Ordinal).Select(e => e.Replace('_', ' ')));
}
