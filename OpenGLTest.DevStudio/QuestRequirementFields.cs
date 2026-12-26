using System;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.DevStudio;

/// <summary>
/// Which field of a quest requirement each type reads (an item or tag, a block, an entity, nothing), for the quest
/// editor: building one, moving its target when its type changes, and which icon grid entries it can name.
/// </summary>
public static class QuestRequirementFields
{
    /// <summary>The requirement types, in the order the type dropdown lists them.</summary>
    public static readonly string[] Types = ["obtain", "craft", "break", "place", "build", "kill", "learn", "bind", "discover", "selfcast"];

    /// <summary>The prefix that makes an obtain or craft target a tag instead of an item.</summary>
    public const string TagPrefix = "#";

    /// <summary>A requirement of <paramref name="type"/> naming <paramref name="target"/> in the field that type reads.</summary>
    public static QuestRequirementDefinition Make(string type, string target)
    {
        var requirement = new QuestRequirementDefinition { Type = type };
        ApplyTarget(requirement, target);
        return requirement;
    }

    /// <summary>Whether a requirement of <paramref name="type"/> can name an icon grid entry of <paramref name="kind"/>:
    /// obtain and craft take an item or a block (its block item), break, place and build a block, kill an entity.</summary>
    public static bool Accepts(string? type, IconKind kind) => type?.ToLowerInvariant() switch
    {
        "obtain" or "craft" => kind is IconKind.Item or IconKind.Block,
        "break" or "place" or "build" => kind == IconKind.Block,
        "kill" => kind == IconKind.Entity,
        _ => false,
    };

    /// <summary>The requirement a dropped entry of <paramref name="kind"/> adds: obtain an item, break a block, kill an entity.</summary>
    public static string TypeFor(IconKind kind) => kind switch
    {
        IconKind.Block => "break",
        IconKind.Entity => "kill",
        _ => "obtain",
    };

    /// <summary>The text a requirement's target field shows: its item, <c>#tag</c>, block or entity.</summary>
    public static string TargetOf(QuestRequirementDefinition requirement) =>
        requirement.Tag is { } tag ? TagPrefix + tag
            : requirement.Item ?? requirement.Block ?? requirement.Entity ?? "";

    /// <summary>Whether the requirement's type names a tag-capable item (obtain or craft).</summary>
    public static bool TakesItem(QuestRequirementDefinition requirement) =>
        requirement.Type?.ToLowerInvariant() is "obtain" or "craft";

    /// <summary>Whether the requirement's type names nothing (the spell circles' learn, bind, discover and selfcast).</summary>
    public static bool TakesNothing(QuestRequirementDefinition requirement) =>
        requirement.Type?.ToLowerInvariant() is "learn" or "bind" or "discover" or "selfcast";

    /// <summary>Puts <paramref name="target"/> in the one field the requirement's type reads and clears the rest.</summary>
    public static void ApplyTarget(QuestRequirementDefinition requirement, string target)
    {
        target = target.Trim();
        requirement.Item = requirement.Tag = requirement.Block = requirement.Entity = null;
        switch (requirement.Type?.ToLowerInvariant())
        {
            case "kill":
                requirement.Entity = target;
                requirement.Label = null;
                break;
            case "learn" or "bind" or "discover" or "selfcast":
                requirement.Label = null;
                break;
            case "break" or "place" or "build":
                requirement.Block = StripTag(target);
                requirement.Label = null;
                break;
            default:
                if (target.StartsWith(TagPrefix, StringComparison.Ordinal)) requirement.Tag = target[TagPrefix.Length..];
                else
                {
                    requirement.Item = target;
                    requirement.Label = null;
                }
                break;
        }
    }

    private static string StripTag(string target) =>
        target.StartsWith(TagPrefix, StringComparison.Ordinal) ? target[TagPrefix.Length..] : target;
}
