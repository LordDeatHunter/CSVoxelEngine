using VoxelEngine.Data;

namespace VoxelEngine.UI;

/// <summary>
/// The one place the list-based UI takes its spacing, border widths, text sizes and palette from, so a
/// panel, a card and a button agree without each renderer holding its own numbers. Canvas units (see
/// <see cref="UiCanvas"/>); GL-free. The look is a machine's control plate (see <see cref="Bevels"/>): stencil paint
/// for headings and labels, amber for whatever is lit, kongtext and Pixel Operator.
/// </summary>
public static class UiTheme
{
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

    // Translucent fills
    public static readonly Rgba ChipBackground = Rgba.Gray(0.12f, 0.9f);
    public static readonly Rgba SlotBackground = Rgba.Gray(0.08f, 0.55f);
    public static readonly Rgba SelectedBackground = Rgba.Gray(0.18f, 0.65f);
    public static readonly Rgba HoverBackground = Rgba.Gray(0.14f, 0.6f);
    /// <summary>A row held under the pointer: darker than the hover, as if pressed in.</summary>
    public static readonly Rgba PressedBackground = Rgba.Gray(0.05f, 0.7f);
    /// <summary>A button under the pointer: lighter and more opaque than any resting button fill.</summary>
    public static readonly Rgba ButtonHover = Rgba.Gray(0.28f, 0.95f);

    // Frames
    public static readonly Rgba SlotBorderColor = Rgba.Gray(0.65f, 0.45f);
    public static readonly Rgba SelectedBorderColor = Rgba.White;

    // Accents and text: amber lamp light for what is lit or picked, green ready states, red danger, muted dims
    public static readonly Rgba AccentAmber = new(255, 172, 58);
    public static readonly Rgba ReadyGreen = new(126, 217, 87);
    public static readonly Rgba DangerRed = new(230, 110, 110);
    /// <summary>A clickable chat link (the <c>/locate</c> coordinates), drawn underlined.</summary>
    public static readonly Rgba LinkBlue = new(110, 180, 255);
    /// <summary>The server's own words in the chat (<c>/say</c>).</summary>
    public static readonly Rgba ServerViolet = new(206, 150, 255);
    public static readonly Rgba TextDim = Rgba.Gray(0.55f, 1f);
    /// <summary>A block's or item's description on its hover tooltip: a pale parchment, quieter than the stats.</summary>
    public static readonly Rgba DescriptionTint = new(196, 186, 150);
    public static readonly Rgba TextShadow = new(0, 0, 0, 180);

    /// <summary>The stencil paint headings and resting labels are lettered in.</summary>
    public static readonly Rgba Paint = new(226, 220, 200);

    /// <summary>The lettering on lit amber glass (<see cref="Bevels.ChipOn"/>).</summary>
    public static readonly Rgba LampInk = new(44, 20, 4);

    /// <summary>
    /// The pixel-bevel looks (<see cref="Bevel"/>), a machine's control plate: blued iron panels,
    /// verdigris enamel buttons, sunken slots and fields
    /// (their dark band on top), and amber lamp glass for whatever is lit (a chip that is on). Raised boxes cut their
    /// corners by two pixels, small ones (chips, scrollbars) by one.
    /// </summary>
    public static class Bevels
    {
        private static readonly Rgba Iron = new(6, 7, 8);

        public static readonly BevelStyle Panel = new(new Rgba(46, 51, 54, 240), new Rgba(30, 34, 37, 240), Iron,
            new Rgba(86, 94, 98), new Rgba(15, 17, 19));

        /// <summary>A panel over a busy canvas (the quest book's details, the group card): nothing shows through.</summary>
        public static readonly BevelStyle PanelOpaque = Panel with
        {
            FillTop = new Rgba(46, 51, 54), FillBottom = new Rgba(30, 34, 37),
        };

        /// <summary>The main title's plate: bare steel, the name stamped into it.</summary>
        public static readonly BevelStyle Nameplate = new(new Rgba(100, 106, 106), new Rgba(74, 79, 80), Iron,
            new Rgba(146, 152, 150), new Rgba(40, 44, 46));

        /// <summary>A raised section inside a panel (a card, a settings group).</summary>
        public static readonly BevelStyle Card = new(new Rgba(54, 60, 63, 228), new Rgba(42, 47, 50, 228),
            new Rgba(12, 14, 15), new Rgba(84, 92, 96), new Rgba(24, 27, 29), Chamfer: 1);

        public static readonly BevelStyle Button = new(new Rgba(56, 102, 88), new Rgba(40, 78, 66), new Rgba(7, 14, 12),
            new Rgba(100, 146, 126), new Rgba(22, 46, 38));

        /// <summary>A button under the pointer: the enamel a shade brighter (its label lights amber).</summary>
        public static readonly BevelStyle ButtonHover = Button with
        {
            FillTop = new Rgba(66, 118, 102), FillBottom = new Rgba(48, 92, 78), Light = new Rgba(126, 172, 150),
        };

        /// <summary>A button held down: sunken, its bands swapped and its fill darker at the top.</summary>
        public static readonly BevelStyle ButtonPressed = Button with
        {
            FillTop = new Rgba(30, 60, 51), FillBottom = new Rgba(42, 80, 68), Light = new Rgba(16, 34, 28),
            Dark = new Rgba(84, 126, 108),
        };

        /// <summary>A button that does nothing now: its enamel gone chalky.</summary>
        public static readonly BevelStyle ButtonDisabled = new(new Rgba(62, 70, 68, 230), new Rgba(50, 57, 56, 230),
            new Rgba(14, 16, 16), new Rgba(80, 88, 86), new Rgba(32, 37, 36));

        /// <summary>A filter or toggle chip; <see cref="ChipOn"/> when it is on.</summary>
        public static readonly BevelStyle Chip = Button with { Chamfer = 1 };

        /// <summary>A chip that is on: amber lamp glass.</summary>
        public static readonly BevelStyle ChipOn = new(new Rgba(214, 134, 38), new Rgba(160, 90, 20), new Rgba(26, 12, 4),
            new Rgba(255, 204, 120), new Rgba(100, 52, 12), Chamfer: 1);

        /// <summary>A sunken box: a text field, a list's well.</summary>
        public static readonly BevelStyle Inset = new(new Rgba(9, 11, 12, 226), new Rgba(17, 20, 21, 226),
            new Rgba(4, 5, 6), new Rgba(3, 4, 4), new Rgba(66, 72, 74), Chamfer: 1);

        /// <summary>An item's slot: a dark well with one thin edge, light enough to read over night and dark enough over snow.
        /// The edge is all the frame a slot has.</summary>
        public static readonly BevelStyle Slot = Inset with
        {
            FillTop = Inset.FillTop with { A = 190 }, FillBottom = Inset.FillBottom with { A = 190 },
            Outline = Panel.Light, BevelPixels = 0,
        };

        /// <summary>The selected slot: a stronger edge in the place of the thin one.</summary>
        public static readonly BevelStyle SlotSelected = Slot with { Outline = AccentAmber, OutlinePixels = 2 };

        /// <summary>A focused text field: the sunken box ringed in amber.</summary>
        public static readonly BevelStyle InsetFocused = Inset with { Outline = AccentAmber };

        /// <summary>A text field whose text means nothing: the sunken box ringed in red.</summary>
        public static readonly BevelStyle InsetInvalid = Inset with { Outline = DangerRed };

        public static readonly BevelStyle ScrollThumb = Button with { Chamfer = 1 };

        public static readonly BevelStyle Shadow = BevelStyle.Gradient(new Rgba(0, 0, 0, 96), new Rgba(0, 0, 0, 120))
            with { Chamfer = 2 };
    }
}
