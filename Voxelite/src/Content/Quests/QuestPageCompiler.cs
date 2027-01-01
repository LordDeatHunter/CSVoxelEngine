using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content.Quests;

/// <summary>
/// The quest book's pages (<c>data/quests/pages/&lt;id&gt;.json</c>) and where every quest stands on them, for
/// <see cref="QuestLoader"/>. A book without page files has the one page <see cref="QuestPage.Only"/>, which nothing
/// needs to name. The rule that keeps every line on one page: each parent of a quest stands on the quest's own page, at
/// home there or as a gateway.
/// </summary>
internal static class QuestPageCompiler
{
    /// <summary>The subfolder of the quest folder that holds the pages.</summary>
    internal const string Folder = "pages";

    /// <summary>The page files of <paramref name="questFolder"/>, or none.</summary>
    internal static List<(QuestPageDefinition Page, string Path)> Read(string questFolder)
    {
        var folder = Path.Combine(questFolder, Folder);
        return Directory.Exists(folder)
            ? [.. ContentFiles.JsonFilesIn(folder).Select(file => (ReadPage(file.Path), file.Path))]
            : [];
    }

    private static QuestPageDefinition ReadPage(string path)
    {
        var page = ContentFiles.ReadJson<QuestPageDefinition>(path);
        page.Id = Path.GetFileNameWithoutExtension(path);
        return page;
    }

    /// <summary>The pages in list order, or <see cref="QuestPage.Only"/> without any, throwing an error that names the
    /// file of a page with no name or an unknown icon.</summary>
    internal static IReadOnlyList<QuestPage> Compile(IReadOnlyList<(QuestPageDefinition Page, string Path)>? pages)
    {
        if (pages is not { Count: > 0 }) return [QuestPage.Only];
        var compiled = new List<QuestPage>();
        foreach (var (page, path) in pages.OrderBy(p => p.Page.Order ?? 0).ThenBy(p => p.Page.Id, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(page.Name))
                throw new InvalidOperationException($"Quest page '{page.Id}' in '{path}' has no name.");
            if (!QuestLoader.TryResolveIcon(page.Icon, out var icon, out var entity))
                throw new InvalidOperationException(
                    $"Quest page '{page.Id}' in '{path}' has icon '{page.Icon}', which is not a registered block, item or entity/<name>.");
            compiled.Add(new QuestPage(compiled.Count, page.Id!, page.Name, icon, entity));
        }
        return compiled;
    }

    /// <summary>The index of the page <paramref name="owner"/> ("Quest 'x'", "Quest label 'x'") names, the only page when
    /// it names none; throws naming its file otherwise.</summary>
    internal static int IndexOf(string? page, IReadOnlyList<QuestPage> pages, string owner, string path)
    {
        if (page == null && pages.Count == 1) return 0;
        for (var i = 0; i < pages.Count; i++)
            if (pages[i].Id == page)
                return i;
        throw new InvalidOperationException(page == null
            ? $"{owner} in '{path}' has no page; expected one of {string.Join(", ", pages.Select(p => p.Id))}."
            : $"{owner} in '{path}' names page '{page}', which is not a quest page.");
    }

    /// <summary>Every place the quest stands: its own page first, then its gateways in page order.</summary>
    internal static QuestPlace[] PlacesOf(QuestDefinition quest, Vector2 position, IReadOnlyList<QuestPage> pages, string path)
    {
        var owner = $"Quest '{quest.Id}'";
        var home = IndexOf(quest.Page, pages, owner, path);
        var gateways = new List<QuestPlace>();
        foreach (var (page, pos) in quest.Gateways ?? [])
        {
            var index = IndexOf(page, pages, owner, path);
            if (index == home)
                throw new InvalidOperationException($"{owner} in '{path}' is a gateway to '{page}', its own page.");
            gateways.Add(new QuestPlace(index, QuestLoader.ReadVector(pos, "gateway position", path)
                ?? throw new InvalidOperationException($"{owner} in '{path}' has no position on page '{page}'.")));
        }
        return [new QuestPlace(home, position), .. gateways.OrderBy(g => g.Page)];
    }

    /// <summary>Refuses a quest whose parent does not stand on the quest's own page, where its line would have nothing to
    /// start from.</summary>
    internal static void RejectAbsentParents(IReadOnlyList<(QuestDefinition Quest, string Path)> quests, int[][] parents,
        QuestPlace[][] places, IReadOnlyList<QuestPage> pages)
    {
        for (var i = 0; i < quests.Count; i++)
            foreach (var parent in parents[i])
            {
                var home = places[i][0].Page;
                if (Array.Exists(places[parent], place => place.Page == home)) continue;
                var name = quests[parent].Quest.Id;
                throw new InvalidOperationException(
                    $"Quest '{quests[i].Quest.Id}' in '{quests[i].Path}' is on page '{pages[home].Id}' but its parent '{name}' is not: give '{name}' a gateway there.");
            }
    }
}
