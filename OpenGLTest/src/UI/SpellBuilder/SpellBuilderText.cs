using System.Collections.Generic;
using System.Text;
using VoxelEngine.Content.Spells;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.SpellBuilder;

/// <summary>The spell workbench's words, GL-free: its captions, a phrase per verdict, and a design read out as a sentence.</summary>
public static class SpellBuilderText
{
    /// <summary>The panel's title.</summary>
    public const string Title = "SPELL WORKBENCH";

    /// <summary>Shown when the table is used, or the panel drawn, without a staff in hand.</summary>
    public const string HoldStaffHint = "Hold a staff to use the spell table";

    /// <summary>The captions of the rune shelves, in <see cref="SpellBuilderCatalog.Shelves"/> order.</summary>
    public static readonly string[] ShelfHeaders = ["ELEMENT", "FORM", "ON HIT", "MODIFIER"];

    /// <summary>The caption over the held reagents.</summary>
    public const string ReagentsLabel = "REAGENTS   (spent when bound)";

    /// <summary>Shown in place of the reagent tiles when the staff has no reagent socket.</summary>
    public const string NoSockets = "This staff has no reagent sockets";

    /// <summary>Shown in place of the reagent tiles when nothing held is a reagent.</summary>
    public const string NoReagents = "You hold nothing that empowers a spell";

    /// <summary>What an empty socket of each kind says, in <see cref="SpellSocketKind"/> order.</summary>
    public static readonly string[] EmptySocket = ["ELEMENT", "FORM", "ON HIT", "+", ""];

    /// <summary>The stage chips, first to last.</summary>
    public static readonly string[] StageNames = ["I", "II", "III", "IV", "V", "VI"];

    /// <summary>A readable phrase for <paramref name="verdict"/>.</summary>
    public static string Verdict(SpellVerdict verdict) => verdict switch
    {
        SpellVerdict.Valid => "Ready to bind",
        SpellVerdict.MissingElement => "A stage needs an element",
        SpellVerdict.TooManyElements => "Only one element",
        SpellVerdict.MissingShape => "A stage needs a form",
        SpellVerdict.TooManyShapes => "Only one form",
        SpellVerdict.TooManyTriggers => "Only one on-hit rune",
        SpellVerdict.DuplicateModifier => "Modifier used twice",
        SpellVerdict.DuplicateReagent => "Reagent used twice",
        SpellVerdict.TooManyReagents => "No free reagent socket",
        SpellVerdict.DisallowedPart => "This staff cannot hold a rune",
        SpellVerdict.StageWithoutPayload => "A stage has nothing to cast the next",
        SpellVerdict.MissingPayloadStage => "The payload has no spell to cast",
        SpellVerdict.TooManyStages => "This staff cannot nest that deep",
        _ => verdict.ToString(),
    };

    /// <summary>
    /// <paramref name="design"/> as one sentence, stage by stage: its element and form, its modifiers and
    /// reagents, what happens on hit, and "then" before each payload stage. A missing element or form reads as "...".
    /// </summary>
    public static string Describe(SpellDesign design)
    {
        var text = new StringBuilder();
        for (var i = 0; i < design.Stages.Count; i++)
        {
            if (i > 0) text.Append(", then ");
            var stage = design.Stages[i];
            text.Append(stage.First(SpellPartKind.Element)?.DisplayName ?? "...").Append(' ')
                .Append(stage.First(SpellPartKind.Shape)?.DisplayName ?? "...");
            AppendList(text, stage.Parts, SpellPartKind.Modifier, " with ");
            AppendList(text, stage.Parts, SpellPartKind.Reagent, " fed ");
            if (stage.First(SpellPartKind.Trigger) is { } trigger)
                text.Append("; on hit: ").Append(trigger.DisplayName);
        }
        return text.ToString();
    }

    /// <summary>
    /// What <paramref name="part"/> does, read out of its data: a form's delivery, an on-hit rune's effect, a
    /// reagent's price, then every number it changes and the mana it adds.
    /// </summary>
    public static string Explain(SpellPart part)
    {
        var text = new StringBuilder(part.DisplayName).Append(": ");
        switch (part.Kind)
        {
            case SpellPartKind.Element:
                text.Append(part.Effect != null ? $"applies {part.Effect}" : "an element");
                break;
            case SpellPartKind.Shape:
                text.Append(part.Delivery switch
                {
                    SpellDelivery.Beam when part.Channeled => "a ray held as long as you cast, draining mana by the second",
                    SpellDelivery.Beam => "an instant ray",
                    SpellDelivery.Aura => $"everything within {part.Radius:0.#} blocks",
                    SpellDelivery.Self => "falls on the caster",
                    _ => "a bolt that flies straight",
                });
                break;
            case SpellPartKind.Trigger:
                text.Append(part.OnHit switch
                {
                    SpellOnHit.Burst => $"bursts over mobs within {part.Radius:0.#} blocks",
                    SpellOnHit.Chain => $"jumps to {part.Targets} more within {part.Radius:0.#} blocks",
                    _ => "casts the next stage where it lands",
                });
                break;
            case SpellPartKind.Reagent:
                text.Append("costs ").Append(part.ItemCount).Append(' ').Append(Inventory.DisplayName(part.ItemId));
                break;
            default:
                text.Append("changes the stage");
                break;
        }
        AppendFactor(text, "damage", part.DamageFactor);
        AppendFactor(text, "range", part.RangeFactor);
        AppendFactor(text, "radius", part.RadiusFactor);
        AppendFactor(text, "speed", part.SpeedFactor);
        AppendFactor(text, "duration", part.EffectFactor);
        AppendFactor(text, "mana", part.CostFactor);
        if (part.ExtraTargets > 0) text.Append(", +").Append(part.ExtraTargets).Append(" chain targets");
        if (part.CostShare > 0f)
            text.Append(", +").Append((int)System.MathF.Round(part.CostShare * ManaConfig.StartMax)).Append(" mana");
        return text.ToString();
    }

    private static void AppendFactor(StringBuilder text, string name, float factor)
    {
        if (factor == 1f) return;
        text.Append(", ").Append(name).Append(" x").Append(factor.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>What a bind will spend, or what it is short of: "<paramref name="lead"/> 2 Crow Feather, 1 Slimeball".</summary>
    public static string Items(string lead, Dictionary<ushort, int> owed)
    {
        var text = new StringBuilder(lead);
        var first = true;
        foreach (var (id, count) in owed)
        {
            text.Append(first ? " " : ", ").Append(count).Append(' ').Append(Inventory.DisplayName(id));
            first = false;
        }
        return text.ToString();
    }

    private static void AppendList(StringBuilder text, IReadOnlyList<SpellPart> parts, SpellPartKind kind, string lead)
    {
        var any = false;
        foreach (var part in parts)
        {
            if (part.Kind != kind) continue;
            text.Append(any ? ", " : lead).Append(part.DisplayName);
            any = true;
        }
    }
}
