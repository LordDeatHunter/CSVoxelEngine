using VoxelEngine.Data;
using VoxelEngine.UI.Look;

namespace VoxelEngine.UI;

/// <summary>
/// The one place the list-based UI takes its spacing, border widths, text sizes and palette from, so a
/// panel, a card and a button agree without each renderer holding its own numbers. Canvas units (see
/// <see cref="UiCanvas"/>); GL-free. What it is all made of is the <see cref="UiLook"/> in
/// <see cref="Look"/>; the signal colors here (amber, green, red) mean the same in every look.
/// </summary>
public static class UiTheme
{
    /// <summary>The material the whole interface is drawn in. Everything here that comes from it is read anew each time, so nothing
    /// may keep a copy.</summary>
    public static UiLook Look { get; private set; } = UiLook.Bronze;

    /// <summary>Draws the interface in <paramref name="look"/> from the next draw on.</summary>
    public static void Use(UiLook look) => Look = look;

    /// <summary>The spacing scale: gaps and paddings are one of these.</summary>
    public static class Space
    {
        public const float Xs = 4f;
        public const float Sm = 8f;
        public const float Md = 12f;
        public const float Lg = 16f;
    }

    /// <summary>The room a button keeps between its label and each side; a label wider than the rest is shrunk.</summary>
    public const float ButtonLabelPad = Space.Md;

    /// <summary>Outline widths: a hairline, the standard frame, and a selected or picked frame.</summary>
    public static class Border
    {
        public const float Thin = 1.5f;
        public const float Standard = 2f;
        public const float Selected = 3f;
    }

    /// <summary>
    /// Text sizes as the pixel height of a digit (the font is sized by cap height so the size survives
    /// swapping the font file); <see cref="Rendering.Overlays.UIRenderer"/> turns them into draw scales.
    /// </summary>
    public static class TextSize
    {
        public const float Body = 14f;
        public const float Head = 22f;
    }

    // Fills
    /// <summary>The dark chip a mark stands on over an icon.</summary>
    public static Rgba ChipBackground => Look.Inset.FillTop.WithAlpha(0.9f);
    public static Rgba SelectedBackground => Look.RowPicked;
    public static Rgba HoverBackground => Look.RowHover;
    /// <summary>A row held under the pointer: darker than the hover, as if pressed in.</summary>
    public static Rgba PressedBackground => Look.RowPressed;

    // Frames
    public static Rgba SlotBorderColor => Look.Edge;
    public static readonly Rgba SelectedBorderColor = Rgba.White;

    // Accents and text: amber for what is picked or wants a look, green ready states, red danger, muted dims
    public static readonly Rgba AccentAmber = new(255, 172, 58);
    public static readonly Rgba ReadyGreen = new(126, 217, 87);
    public static readonly Rgba DangerRed = new(240, 104, 92);
    /// <summary>A clickable chat link (the <c>/locate</c> coordinates), drawn underlined.</summary>
    public static readonly Rgba LinkBlue = new(110, 180, 255);
    /// <summary>The server's own words in the chat (<c>/say</c>).</summary>
    public static readonly Rgba ServerViolet = new(206, 150, 255);
    public static Rgba TextDim => Look.TextDim;
    /// <summary>A block's or item's description on its hover tooltip: a pale parchment, quieter than the stats.</summary>
    public static readonly Rgba DescriptionTint = new(214, 200, 160);
    public static readonly Rgba TextShadow = new(0, 0, 0, 180);

    /// <summary>What headings and resting labels are lettered in.</summary>
    public static Rgba Paint => Look.Paint;

    /// <summary>The lettering on a polished plate (a picked tab, a chip that is on).</summary>
    public static Rgba PlateInk => Look.PlateInk;

    /// <summary>The thin line between two rows.</summary>
    public static Rgba RowRule => Look.Rule;

    /// <summary>
    /// The pixel-bevel boxes (<see cref="Bevel"/>) of <see cref="Look"/>: what has no sprite of its own, from cards and
    /// sunken wells to knobs and tooltips. Frames, buttons and slots are pieces of the look's sheet
    /// (<see cref="SkinSheet"/>).
    /// </summary>
    public static class Bevels
    {
        /// <summary>A raised section inside a panel (a card, a settings group).</summary>
        public static BevelStyle Card => Look.Card;

        /// <summary>A box over everything: a tooltip, the chat's suggestions.</summary>
        public static BevelStyle Tooltip => Look.Tooltip;

        /// <summary>A small plate: a knob, a swatch, a toggle, a scrollbar's thumb.</summary>
        public static BevelStyle Chip => Look.Chip;

        public static BevelStyle ChipHover => Look.ChipHover;

        /// <summary>A small plate that is on or picked: polished.</summary>
        public static BevelStyle ChipOn => Look.ChipOn;

        /// <summary>A sunken box: a text field, a list's well, a tile.</summary>
        public static BevelStyle Inset => Look.Inset;

        /// <summary>A sunken tile under the pointer.</summary>
        public static BevelStyle InsetHover => Look.InsetHover;

        /// <summary>A focused text field: the sunken box ringed in amber.</summary>
        public static BevelStyle InsetFocused => Inset.Ringed(AccentAmber);

        /// <summary>A text field whose text means nothing: the sunken box ringed in red.</summary>
        public static BevelStyle InsetInvalid => Inset.Ringed(DangerRed);

        /// <summary>A bar's fill (a slider, the loading bar).</summary>
        public static BevelStyle Fill => Look.Fill;
    }
}
