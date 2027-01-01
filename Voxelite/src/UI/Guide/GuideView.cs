using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// The guide pages' state, GL-free and the same in both books: the open section, its search, the list it gives and what is
/// chosen in it, and how far up and from where the plan is shown. <c>GuideInput</c> writes it and <c>GuidePageRenderer</c>
/// draws it.
/// </summary>
internal sealed class GuideView
{
    internal const int MaxSearchLength = 24;

    private readonly GuideEntry?[] _chosen = new GuideEntry?[GuideCatalog.Sections.Count];
    private readonly (int Known, int Total)[] _counts = new (int, int)[GuideCatalog.Sections.Count];
    private (GuideSection, string, int, int, IReadOnlyList<GuideEntry>?) _listedFor;

    public GuideSection Section { get; private set; }

    public TextFieldState Search { get; } = new(MaxSearchLength);

    /// <summary>Whether the search field has the keyboard.</summary>
    public bool Searching { get; set; }

    /// <summary>What the open section lists now (<see cref="GuideCatalog.Listed"/>).</summary>
    public IReadOnlyList<GuideEntry> Listed { get; private set; } = [];

    /// <summary>The first row of <see cref="Listed"/> shown.</summary>
    public int Row { get; private set; }

    /// <summary>The entry on the right page, or null for none yet.</summary>
    public GuideEntry? Chosen => _chosen[(int)Section];

    /// <summary>The top layer of the chosen structure's plan that is shown, 0 on the ground; those under it are too.</summary>
    public int Layer { get; private set; }

    /// <summary>How the plan is turned.</summary>
    public PlanPose Pose { get; private set; } = PlanPose.Start;

    /// <summary>Whether a structure's page shows its notes instead of its plan.</summary>
    public bool ShowsNotes { get; set; }

    /// <summary>The first line of the entry's page shown.</summary>
    public int Line { get; private set; }

    /// <summary>Whether lines were left under the page's end, as the last draw found.</summary>
    public bool HasMoreLines { get; set; }

    /// <summary>A section's known and countable things, as of the last <see cref="Refresh"/>.</summary>
    public (int Known, int Total) CountOf(GuideSection section) => _counts[(int)section];

    /// <summary>The same over the whole book.</summary>
    public (int Known, int Total) CountOfAll => (_counts.Sum(c => c.Known), _counts.Sum(c => c.Total));

    /// <summary>Lists the open section again when it, the search or what the player knows changed.</summary>
    public void Refresh(Inventory inventory)
    {
        var wanted = (Section, Search.Text, inventory.KnownCount, inventory.Creatures.Version,
            (IReadOnlyList<GuideEntry>?)GuideCatalog.Of(Section));
        if (wanted == _listedFor) return;
        if (wanted.Item1 != _listedFor.Item1 || wanted.Item2 != _listedFor.Item2) Row = 0;
        _listedFor = wanted;
        Listed = GuideCatalog.Listed(Section, inventory, Search.Text);
        Row = GuideLayout.ClampRow(Section, Row, Listed.Count);
        foreach (var section in GuideCatalog.Sections)
            _counts[(int)section] = (GuideCatalog.KnownIn(section, inventory), GuideCatalog.Of(section).Count);
    }

    /// <summary>Turns to a section, its search empty.</summary>
    public void Turn(GuideSection section)
    {
        if (section != Section) Search.Clear();
        Section = section;
        Searching = false;
        TopOfPage();
    }

    /// <summary>Puts <paramref name="entry"/> on the right page.</summary>
    public void Choose(GuideEntry entry)
    {
        if (entry.Section != Section) Turn(entry.Section);
        _chosen[(int)entry.Section] = entry;
        TopOfPage();
    }

    /// <summary>Turns to the page of the structure <paramref name="pattern"/> builds.</summary>
    public void TurnTo(MultiblockPattern pattern)
    {
        if (GuideCatalog.Of(GuideSection.Multiblocks).FirstOrDefault(e => e.Id == pattern.Anchor.Id) is { } entry) Choose(entry);
    }

    /// <summary>Shows the chosen structure's plan up to <paramref name="layer"/>, held to the ones it has.</summary>
    public void ShowLayer(int layer) => Layer = Math.Clamp(layer, 0, LastLayer);

    /// <summary>Turns the plan by a drag of <paramref name="texels"/> of the book.</summary>
    public void DragPlan(Vector2 texels) => Pose = Pose.Dragged(texels);

    private int LastLayer => (Chosen?.Pattern?.Size.Y ?? 1) - 1;

    /// <summary>The wheel over the open book at <paramref name="pointer"/>: the list on the left page, the text or the plan's
    /// top layer on the right.</summary>
    public void Scroll(Vector2 pointer, Vector2 canvas, int steps)
    {
        if (pointer.X < canvas.X * 0.5f) Row = GuideLayout.ClampRow(Section, Row - steps, Listed.Count);
        else if (Chosen?.Pattern != null && !ShowsNotes) ShowLayer(Layer + steps);
        else if (steps > 0) Line = Math.Max(0, Line - steps);
        else if (HasMoreLines) Line -= steps;
    }

    /// <summary>Whether <paramref name="entry"/>'s plan can be read: every block of it was obtained.</summary>
    public static bool IsPlanOpen(GuideEntry? entry, Inventory inventory) => entry?.Pattern != null && entry.IsKnownTo(inventory);

    private void TopOfPage()
    {
        Line = 0;
        Layer = LastLayer;
        Pose = PlanPose.Start;
        HasMoreLines = false;
        ShowsNotes = false;
    }
}
