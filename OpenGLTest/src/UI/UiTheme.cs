using VoxelEngine.Data;

namespace VoxelEngine.UI;

/// <summary>
/// The one place the list-based UI takes its spacing, border widths, text sizes and palette from, so a
/// panel, a card and a button agree without each renderer holding its own numbers. Canvas units (see
/// <see cref="UiCanvas"/>); GL-free. The look is the established one (warm gold accents on translucent
/// near-black panels, kongtext), only named.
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
    public static readonly Rgba PanelBackground = Rgba.Gray(0.03f, 0.72f);
    public static readonly Rgba CardBackground = Rgba.Gray(0.07f, 0.85f);
    public static readonly Rgba ChipBackground = Rgba.Gray(0.12f, 0.9f);
    public static readonly Rgba SlotBackground = Rgba.Gray(0.08f, 0.55f);
    public static readonly Rgba SelectedBackground = Rgba.Gray(0.18f, 0.65f);
    public static readonly Rgba HoverBackground = Rgba.Gray(0.14f, 0.6f);
    /// <summary>A button under the pointer: lighter and more opaque than any resting button fill.</summary>
    public static readonly Rgba ButtonHover = Rgba.Gray(0.28f, 0.95f);

    // Frames
    public static readonly Rgba SlotBorderColor = Rgba.Gray(0.65f, 0.45f);
    public static readonly Rgba SelectedBorderColor = Rgba.White;

    // Accents and text: warm gold, green ready states, red danger, muted dims
    public static readonly Rgba AccentGold = new(232, 184, 72);
    public static readonly Rgba ReadyGreen = new(126, 217, 87);
    public static readonly Rgba DangerRed = new(230, 110, 110);
    /// <summary>A clickable chat link (the <c>/locate</c> coordinates), drawn underlined.</summary>
    public static readonly Rgba LinkBlue = new(110, 180, 255);
    public static readonly Rgba TextDim = Rgba.Gray(0.55f, 1f);
    public static readonly Rgba TextShadow = new(0, 0, 0, 180);

    /// <summary>The flat backdrop the loading screen fades out over the first playing frames.</summary>
    public static readonly Rgba MenuBackdropFill = Rgba.Gray(0.08f);

    /// <summary>
    /// The pixel-bevel looks (<see cref="Bevel"/>): dusky violet-gray panels, warm umber buttons that catch a gold rim
    /// under the pointer, and sunken slots and fields (their dark band on top). Raised boxes cut their corners by two
    /// pixels, small ones (chips, scrollbars) by one.
    /// </summary>
    public static class Bevels
    {
        private static readonly Rgba Ink = new(10, 8, 12);

        public static readonly BevelStyle Panel = new(new Rgba(42, 38, 48, 238), new Rgba(25, 22, 30, 238), Ink,
            new Rgba(82, 74, 92), new Rgba(17, 14, 21));

        /// <summary>A panel over a busy canvas (the quest book's details, the group card): nothing shows through.</summary>
        public static readonly BevelStyle PanelOpaque = Panel with
        {
            FillTop = new Rgba(42, 38, 48), FillBottom = new Rgba(25, 22, 30),
        };

        /// <summary>A raised section inside a panel (a card, a settings group).</summary>
        public static readonly BevelStyle Card = new(new Rgba(54, 49, 61, 226), new Rgba(40, 36, 46, 226),
            new Rgba(14, 12, 17), new Rgba(88, 80, 98), new Rgba(26, 23, 30), Chamfer: 1);

        public static readonly BevelStyle Button = new(new Rgba(96, 82, 70), new Rgba(64, 54, 47), new Rgba(12, 9, 8),
            new Rgba(146, 126, 104), new Rgba(38, 31, 27));

        /// <summary>A button under the pointer: warmer and brighter, its top-left rim gold.</summary>
        public static readonly BevelStyle ButtonHover = Button with
        {
            FillTop = new Rgba(132, 110, 80), FillBottom = new Rgba(94, 77, 57), Light = AccentGold,
            Dark = new Rgba(54, 42, 31),
        };

        /// <summary>A button held down: sunken, its bands swapped and its fill darker at the top.</summary>
        public static readonly BevelStyle ButtonPressed = Button with
        {
            FillTop = new Rgba(52, 44, 38), FillBottom = new Rgba(70, 60, 52), Light = new Rgba(30, 24, 21),
            Dark = new Rgba(112, 96, 80),
        };

        public static readonly BevelStyle ButtonDisabled = new(new Rgba(50, 48, 53, 230), new Rgba(40, 38, 43, 230),
            new Rgba(14, 13, 16), new Rgba(66, 63, 70), new Rgba(28, 27, 31));

        /// <summary>A filter or toggle chip; <see cref="ChipOn"/> when it is on.</summary>
        public static readonly BevelStyle Chip = Button with { Chamfer = 1 };

        public static readonly BevelStyle ChipOn = new(new Rgba(164, 122, 46), new Rgba(118, 86, 30), new Rgba(20, 14, 6),
            new Rgba(246, 208, 118), new Rgba(84, 60, 20), Chamfer: 1);

        /// <summary>A sunken box: an item slot, a text field, a list's well.</summary>
        public static readonly BevelStyle Inset = new(new Rgba(12, 11, 15, 224), new Rgba(21, 19, 25, 224),
            new Rgba(7, 6, 9), new Rgba(4, 3, 6), new Rgba(74, 67, 82), Chamfer: 1);

        /// <summary>A focused text field: the sunken box with a gold outline.</summary>
        public static readonly BevelStyle InsetFocused = Inset with { Outline = AccentGold };

        public static readonly BevelStyle ScrollThumb = Button with { Chamfer = 1 };

        /// <summary>The drop shadow under a raised box, drawn first and offset down and right.</summary>
        public static readonly BevelStyle Shadow = BevelStyle.Gradient(new Rgba(0, 0, 0, 96), new Rgba(0, 0, 0, 120))
            with { Chamfer = 2 };
    }
}
