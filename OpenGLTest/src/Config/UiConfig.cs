namespace VoxelEngine.Config;

/// <summary>Tuning for the menus' and panels' feel (what they are made of is <c>UiTheme.Look</c>).</summary>
public static class UiConfig
{
    /// <summary>How long a button's hover highlight takes to ease fully in or out.</summary>
    public const float HoverEaseSeconds = 0.12f;

    /// <summary>How long the metal takes to run down the main menu's stem to an entry, and to draw back.</summary>
    public const float MenuPourSeconds = 0.28f;

    /// <summary>How long a list's eased scroll takes to cover most (95%) of a jump.</summary>
    public const float ScrollEaseSeconds = 0.16f;

    /// <summary>How long a list row's pick highlight takes to fade in, and the last pick's to fade out.</summary>
    public const float SelectionFadeSeconds = 0.14f;

    /// <summary>How long a crafting row says what it made, and the rows then keep their places.</summary>
    public const float CraftMadeSeconds = 2.5f;

    /// <summary>How long no click makes anything after the crafting list's rows moved: longer than a double click.</summary>
    public const float CraftSettleSeconds = 0.35f;

    /// <summary>How long the crafting list shows each kind of a part that several items fit.</summary>
    public const float CraftKindSeconds = 1.2f;

    /// <summary>Seconds between two looks of the open steps popup at what the player holds.</summary>
    public const float StepsCheckSeconds = 0.25f;

    /// <summary>How long an editing key (a paste, Backspace, an arrow) is held in a text field before it repeats, and the
    /// time between two repeats.</summary>
    public const double KeyRepeatDelaySeconds = 0.45;
    public const double KeyRepeatIntervalSeconds = 0.04;

    /// <summary>How far a held button's face and label sink, in canvas units.</summary>
    public const float PressDepth = 2f;

    /// <summary>The height of the fade over a scrolling list's top and bottom edges when more lies past them.</summary>
    public const float ScrollFadeHeight = 18f;

    /// <summary>The width of a scrolling list's scrollbar.</summary>
    public const float ScrollbarWidth = 10f;

    /// <summary>The shortest a scrollbar's thumb gets, so a long list's stays easy to see.</summary>
    public const float ScrollThumbMinLength = 24f;

    /// <summary>A wrapped block's line step, in cap heights.</summary>
    public const float TextLineSpacing = 1.7f;

    /// <summary>The share of the requested text scale a wrapped block may shrink to before its last line is cut.</summary>
    public const float TextMinScaleShare = 0.8f;
}
