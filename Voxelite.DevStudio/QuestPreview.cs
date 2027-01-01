using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Quests;

namespace VoxelEngine.DevStudio;

/// <summary>
/// The quest editor's lenient compile: every quest as it would draw, however broken. Duplicate ids after the first, unknown
/// parents, unknown gateway pages and unresolved icons are skipped rather than refused, and a quest or label on an unknown
/// page lands on the first, so the canvas never goes blank mid-edit.
/// </summary>
internal static class QuestPreview
{
    /// <summary>The book the canvas draws from the live documents and the pages (<see cref="PagesOf"/>).</summary>
    public static QuestBook Build(IReadOnlyList<QuestDocument> live, IReadOnlyList<QuestLabelDocument> labels,
        IReadOnlyList<QuestPage> pages)
    {
        var entries = new List<QuestDefinition>();
        var indexById = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var document in live)
            if (indexById.TryAdd(document.Id, entries.Count))
                entries.Add(document.Quest);

        var parents = entries.Select(e => (e.Parents ?? [])
            .Select(p => indexById.GetValueOrDefault(p, -1)).Where(p => p >= 0).Distinct().ToArray()).ToArray();
        var children = entries.Select(_ => new List<int>()).ToArray();
        for (var i = 0; i < entries.Count; i++)
        foreach (var p in parents[i])
            children[p].Add(i);

        var quests = new QuestType[entries.Count];
        for (var i = 0; i < entries.Count; i++)
        {
            var quest = entries[i];
            quests[i] = new QuestType
            {
                Index = i,
                Id = quest.Id!,
                Title = string.IsNullOrWhiteSpace(quest.Title) ? quest.Id! : quest.Title,
                Description = quest.Description ?? "",
                IconId = QuestLoader.TryResolveIcon(quest.Icon, out var icon, out var iconEntity) ? icon : (ushort)0,
                IconEntity = iconEntity,
                Places = PlacesOf(quest, pages),
                Shape = quest.Shape?.ToLowerInvariant() switch
                {
                    "hex" => QuestShape.Hex,
                    "circle" => QuestShape.Circle,
                    _ => parents[i].Length == 0 ? QuestShape.Hex : QuestShape.Circle,
                },
                Reveal = (QuestReveal)QuestEditorState.RevealOf(quest),
                Unlock = (QuestUnlock)QuestEditorState.UnlockOf(quest),
                Readable = quest.Readable ?? true,
                AnyOf = quest.AnyOf ?? false,
                Mystery = quest.Mystery ?? false,
                Parents = parents[i],
                Children = children[i],
                Requirements = [],
            };
        }
        // Labels draw leniently too: a blank text shows its name, a missing position the origin, an unknown page the first,
        // an unknown size or color the default
        var previewLabels = labels.Select(d => new QuestLabel(d.Id,
            string.IsNullOrWhiteSpace(d.Label.Text) ? d.Id : d.Label.Text,
            IndexOf(d.Label.Page, pages) ?? 0, QuestPlacement.Point(d.Label.Pos),
            (QuestLabelSize)QuestEditorState.SizeOf(d.Label), (QuestLabelColor)QuestEditorState.ColorOf(d.Label)));
        return new QuestBook(quests, [.. previewLabels], pages);
    }

    /// <summary>The page files as the real loader compiles them, or, when it refuses one, every page under its name or id
    /// with no icon.</summary>
    public static IReadOnlyList<QuestPage> PagesOf(IReadOnlyList<(QuestPageDefinition Page, string Path)> files)
    {
        try
        {
            return QuestPageCompiler.Compile(files);
        }
        catch (InvalidOperationException)
        {
            return [.. files.Select((file, i) => new QuestPage(i, file.Page.Id!, file.Page.Name ?? file.Page.Id!, 0, null))];
        }
    }

    private static QuestPlace[] PlacesOf(QuestDefinition quest, IReadOnlyList<QuestPage> pages)
    {
        var home = IndexOf(quest.Page, pages) ?? 0;
        var gateways = (quest.Gateways ?? [])
            .Select(g => (Page: IndexOf(g.Key, pages), At: QuestPlacement.Point(g.Value)))
            .Where(g => g.Page != null && g.Page != home)
            .Select(g => new QuestPlace(g.Page!.Value, g.At))
            .OrderBy(g => g.Page);
        return [new QuestPlace(home, QuestPlacement.Point(quest.Pos)), .. gateways];
    }

    private static int? IndexOf(string? id, IReadOnlyList<QuestPage> pages)
    {
        for (var i = 0; i < pages.Count; i++)
            if (pages[i].Id == id)
                return i;
        return null;
    }
}
