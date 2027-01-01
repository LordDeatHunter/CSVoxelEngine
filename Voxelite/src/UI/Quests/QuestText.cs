using System.Linq;
using VoxelEngine.Content.Quests;

namespace VoxelEngine.UI.Quests;

/// <summary>The quest book's and the toast's fixed strings and the requirement lines. GL-free.</summary>
internal static class QuestText
{
    public const string Title = "QUESTS";
    public const string Hint = "Drag to pan  -  Wheel to zoom  -  Click a quest for details, a large one for its other page  -  [1-9] pages  -  [P] to close";
    public const string ToastHeading = "Quest Complete!";
    public const string Complete = "Complete";
    public const string InProgress = "In progress";
    public const string Requirements = "Requirements";
    public const string RequirementsAnyOf = "Requirements (any one)";
    public const string Equip = "EQUIP";
    public const string Unequip = "UNEQUIP";
    public const string Hidden = "The requirements are a secret until you complete it.";
    public const string Locked = "Locked";
    public const string FinishFirst = "Finish first";
    public const string Unknown = "???";
    public const string Tracking = "Tracking";
    public const string EmptyPage = "Nothing here yet";

    /// <summary>"12 / 30 complete" for the header.</summary>
    public static string Tally(int complete, int total) => $"{complete} / {total} complete";

    /// <summary>"12 / 30" for a page's row.</summary>
    public static string PageTally(int complete, int total) => $"{complete} / {total}";

    /// <summary>"Also on Primitive machines": the other pages a gateway seen on page <paramref name="page"/> stands on.</summary>
    public static string AlsoOn(QuestBook book, QuestType quest, int page) =>
        "Also on " + string.Join(", ", quest.Places.Where(p => p.Page != page).Select(p => book.Pages[p.Page].Name));

    /// <summary>The requirement's line, "Obtain 4 Oak Log", "Kill a Slime", "Bind a spell circle to a
    /// staff".</summary>
    public static string Line(QuestRequirement requirement)
    {
        var many = requirement.Count > 1;
        switch (requirement.Kind)
        {
            case QuestRequirementKind.Learn:
                return many ? $"Learn {requirement.Count} aspects with the Codex Arcana" : "Learn an aspect with the Codex Arcana";
            case QuestRequirementKind.Bind:
                return many ? $"Bind {requirement.Count} spell circles to a staff" : "Bind a spell circle to a staff";
            case QuestRequirementKind.SelfCast:
                return many ? $"Cast {requirement.Count} spells on yourself" : "Cast a spell on yourself (sneak + right-click)";
            case QuestRequirementKind.Discover:
                return many ? $"Discover {requirement.Count} spells by casting them" : "Cast a spell circle for the first time";
            case QuestRequirementKind.Waystone:
                return many ? $"Discover {requirement.Count} waystones" : "Discover a waystone";
            case QuestRequirementKind.Tame or QuestRequirementKind.Ride when requirement.Entity == null:
                var animals = requirement.Kind == QuestRequirementKind.Tame ? "animal" : "mount";
                return $"{requirement.Kind} {(many ? $"{requirement.Count} {animals}s" : $"any {animals}")}";
        }
        var verb = requirement.Kind switch
        {
            QuestRequirementKind.Obtain => "Obtain",
            QuestRequirementKind.Craft => "Craft",
            QuestRequirementKind.Break => "Break",
            QuestRequirementKind.Place => "Place",
            QuestRequirementKind.Build => "Build",
            QuestRequirementKind.Quench => "Quench",
            QuestRequirementKind.Tame => "Tame",
            QuestRequirementKind.Ride => "Ride",
            _ => "Kill"
        };
        var article = requirement.Entity == null ? "" : "AEIOU".Contains(requirement.TargetName[0]) ? "an " : "a ";
        var amount = many ? $"{requirement.Count} " : article;
        return $"{verb} {amount}{requirement.TargetName}";
    }

    /// <summary>"3/10" progress for a requirement.</summary>
    public static string Progress(int have, int count) => $"{have}/{count}";
}
