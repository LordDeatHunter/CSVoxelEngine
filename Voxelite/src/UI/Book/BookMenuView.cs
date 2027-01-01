using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.UI.Book;

/// <summary>
/// The Codex Arcana's and the Field Guide's menu state, GL-free: whether the open book is up, its page, what is chosen on each page (an aspect,
/// a spell and its rename field), the inventory items the study page lists with the last one studied, and the item
/// being dragged. <c>BookInput</c> writes it and <c>BookMenuRenderer</c> draws it.
/// </summary>
internal sealed class BookMenuView
{
    public bool IsOpen { get; private set; }

    /// <summary>Whether the open book is the Codex Arcana; the Field Guide has the guide's pages alone.</summary>
    public bool IsCodex { get; private set; } = true;

    public BookMenuTab Tab { get; set; }

    /// <summary>The guide's pages.</summary>
    public GuideView Guide { get; } = new();

    /// <summary>The pointer in canvas units, or null.</summary>
    public Vector2? Hover { get; set; }

    /// <summary>The chosen aspect's id, or null for none yet.</summary>
    public string? Aspect { get; set; }

    /// <summary>What the study page's list is searched for.</summary>
    public TextFieldState Search { get; } = new(GuideView.MaxSearchLength);

    /// <summary>Whether the study page's search field has the keyboard.</summary>
    public bool Searching { get; set; }

    /// <summary>The inventory's item ids the study page lists: those its search finds.</summary>
    public IReadOnlyList<ushort> Items { get; set; } = [];

    /// <summary>The first row of <see cref="Items"/> shown.</summary>
    public int ItemRow { get; set; }

    /// <summary>The item pressed and held on the study page (0 none).</summary>
    public ushort Dragged { get; set; }

    /// <summary>The item studied last through this page and what the study made of it.</summary>
    public (ScanTarget Target, ScanOutcome Outcome)? Studied { get; set; }

    /// <summary>The discovered spells' keys, in the order shown.</summary>
    public IReadOnlyList<string> Spells { get; set; } = [];

    /// <summary>The first row of <see cref="Spells"/> shown.</summary>
    public int SpellRow { get; set; }

    /// <summary>The chosen spell's key, or null.</summary>
    public string? Spell { get; set; }

    /// <summary>Whether the chosen spell's name is being typed.</summary>
    public bool Renaming { get; set; }

    public TextFieldState RenameField { get; } = new(ArcanaConfig.MaxSpellNameLength);

    public void Open(BookMenuTab tab, bool codex)
    {
        IsOpen = true;
        IsCodex = codex;
        Tab = codex ? tab : BookMenuTab.Guide;
        Guide.Searching = false;
        Searching = false;
        Dragged = 0;
        Renaming = false;
    }

    public void Close()
    {
        IsOpen = false;
        Dragged = 0;
        Renaming = false;
        Guide.Searching = false;
        Searching = false;
        Hover = null;
    }
}
