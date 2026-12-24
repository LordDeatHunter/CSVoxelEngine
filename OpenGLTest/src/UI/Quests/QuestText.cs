using VoxelEngine.Content.Quests;

namespace VoxelEngine.UI.Quests;

/// <summary>The quest book's and the toast's fixed strings and the requirement lines. GL-free.</summary>
internal static class QuestText
{
    public const string Title = "QUESTS";
    public const string Hint = "Drag to pan  -  Wheel to zoom  -  Click a quest for details  -  [P] to close";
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

    /// <summary>"12 / 30 complete" for the header.</summary>
    public static string Tally(int complete, int total) => $"{complete} / {total} complete";

    /// <summary>The requirement's line, "Obtain 4 Oak Log", "Kill a Slime", "Study Ignis" (how many different
    /// things of the aspect is the progress beside it), "Unlock the Ignis aspect", "Bind a spell circle to a staff".</summary>
    public static string Line(QuestRequirement requirement)
    {
        if (requirement.Unlock) return $"Unlock the {requirement.TargetName} aspect";
        if (requirement.Kind == QuestRequirementKind.Study) return $"Study {requirement.TargetName}";
        var many = requirement.Count > 1;
        switch (requirement.Kind)
        {
            case QuestRequirementKind.Learn:
                return many ? $"Learn {requirement.Count} aspects with the Arcanum" : "Learn an aspect with the Arcanum";
            case QuestRequirementKind.Bind:
                return many ? $"Bind {requirement.Count} spell circles to a staff" : "Bind a spell circle to a staff";
            case QuestRequirementKind.SelfCast:
                return many ? $"Cast {requirement.Count} spells on yourself" : "Cast a spell on yourself (sneak + right-click)";
            case QuestRequirementKind.Discover:
                return many ? $"Discover {requirement.Count} spells by casting them" : "Cast a spell circle for the first time";
        }
        var verb = requirement.Kind switch
        {
            QuestRequirementKind.Obtain => "Obtain",
            QuestRequirementKind.Craft => "Craft",
            QuestRequirementKind.Break => "Break",
            QuestRequirementKind.Place => "Place",
            QuestRequirementKind.Build => "Build",
            _ => "Kill"
        };
        var amount = requirement.Count == 1 ? (requirement.Kind == QuestRequirementKind.Kill ? "a " : "") : $"{requirement.Count} ";
        return $"{verb} {amount}{requirement.TargetName}";
    }

    /// <summary>"3/10" progress for a requirement.</summary>
    public static string Progress(int have, int count) => $"{have}/{count}";
}
