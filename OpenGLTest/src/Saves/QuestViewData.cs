using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Saves;

/// <summary>What the quest book remembers for its player: the open page, where each page was looking, the unlocked quests
/// already seen and the equipped quest. Pages and quests by id, so an edited quest set only loses what it renamed; a save
/// from before the pages keeps its equipped quest and starts every page framed.</summary>
public sealed class QuestViewData
{
    /// <summary>The id of the open page, or null for the first.</summary>
    public string? Page { get; set; }

    /// <summary>The pan and zoom of every page opened so far, by page id; a page not in it is framed when it opens.</summary>
    public Dictionary<string, QuestPageView>? Pages { get; set; }

    /// <summary>The unlocked quests the player has had on an open page; any other unlocked, open quest marks its page as
    /// holding something new (<c>UI/Quests/QuestPageStatus</c>).</summary>
    public HashSet<string>? Seen { get; set; }

    /// <summary>The id of the equipped quest, whose requirements show under the minimap, or null.</summary>
    public string? Equipped { get; set; }

    /// <summary>Drops every page view a broken save gave a pan that is not a number or a zoom that is not above 0, so the
    /// page is framed again.</summary>
    public void DropBrokenPages()
    {
        if (Pages == null) return;
        foreach (var id in Pages.Where(p => !Usable(p.Value)).Select(p => p.Key).ToList()) Pages.Remove(id);
    }

    private static bool Usable(QuestPageView? view) =>
        view != null && float.IsFinite(view.PanX) && float.IsFinite(view.PanY) && float.IsFinite(view.Zoom) && view.Zoom > 0f;
}
