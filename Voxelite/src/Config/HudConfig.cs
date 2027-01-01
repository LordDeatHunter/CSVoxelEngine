using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// HUD and overlay tuning: the selection outline and its pulse, a shown structure's ghost blocks, the
/// loading screen, and the hotbar's name fade, pickup pop and flash.
/// </summary>
public static class HudConfig
{
    /// <summary>How far each mob's hitbox is grown on every side, in blocks, for the look-at label's crosshair pick
    /// (<see cref="VoxelEngine.UI.Hud.EntityLookLabel.Pick"/>), so a thin or small body is not missed by a hair;
    /// a left click counts the crosshair as on a mob by the same margin (<see cref="VoxelEngine.Interaction.SwingAim"/>).</summary>
    public const float LookLabelMobMargin = 0.15f;

    /// <summary>
    /// Selection outline beam thickness per block of camera distance, so the outline keeps a
    /// roughly constant on-screen width (about 2 px at 1080p with the default FOV).
    /// </summary>
    public const float SelectionOutlinePixelScale = 0.0025f;

    /// <summary>Floor on the selection outline beam thickness, in blocks, for a box right at the eye.</summary>
    public const float SelectionOutlineMinThickness = 0.002f;

    /// <summary>
    /// Lowest opacity the selection outline breathes down to (SelectionPulse, selection-fragment.glsl's
    /// uPulseDepth = 1 - this); the top of each breath is full opacity. 1 switches the pulse off.
    /// </summary>
    public const float SelectionPulseMinOpacity = 0.7f;

    /// <summary>Seconds per breath of the selection outline (uPulsePeriod).</summary>
    public const float SelectionPulsePeriodSeconds = 1.6f;

    /// <summary>Opacity of the blocks a structure shown in the world still wants (GhostBlocks): clearly seen through, the
    /// block still read. It blends in linear light, where sunlit ground behind a dark block outshines it: at 0.65 the block
    /// is a shadow by day.</summary>
    public const float GhostBlockOpacity = 0.75f;

    /// <summary>The least block light those are drawn with, 0..1, so their own colors show in a cave and at night.</summary>
    public const float GhostBlockLightFloor = 0.4f;

    /// <summary>The share of their look that is <see cref="GhostBlockColor"/>, which no light touches. It is what shows them
    /// at night; by day it is as pale as sunlit ground and washes them out, the more the less opaque they are.</summary>
    public const float GhostBlockOwnLight = 0.1f;

    /// <summary>The pale color mixed over them, sRGB.</summary>
    public static readonly Vector3 GhostBlockColor = new(0.72f, 0.86f, 1f);

    /// <summary>The same three for what a building site still lacks: nearly all of it one verdigris (the bronze look's
    /// patina) shaded by the texture's brightness, so it is one hue over wood, stone and metal, plainly not there yet on
    /// grass, sand and snow, and the block in hand is still known by its pattern.</summary>
    public const float UnbuiltOpacity = 0.8f;
    public const float UnbuiltOwnLight = 0.85f;
    public static readonly Vector3 UnbuiltColor = new(0.30f, 0.88f, 0.78f);

    // Per-second rate the loading screen's shown bar eases toward the real load progress (MathUtils.Damp).
    public const float LoadingProgressDampRate = 6f;
    // Per-second rate the hearts, the boss bar and the mana bar ease toward their real values (MathUtils.Damp).
    public const float BarDampRate = 9f;
    // Seconds of wall time for one revolution of the loading screen's spinner.
    public const double LoadingSpinnerPeriodSeconds = 1.2;
    // The world's first frames stay fully covered by the loading picture: each pass pays its first use there (the driver
    // compiles its shaders, the JIT its code: 50-160 ms a frame, desktop RTX 3070). The picture's tiles vanish after them
    // (LoadingMosaicConfig).
    public const int LoadingCoveredFrames = 4;
    // Straight segments the loading spinner's ring and its arc are each drawn from; enough that
    // neither shows a corner at the ring's radius, nor a visible overlap where two translucent segments meet.
    public const int LoadingSpinnerSegments = 96;
    // Length of the spinner's bright arc in turns: it fades from full at its head to nothing at its tail.
    public const float LoadingSpinnerTailTurns = 0.7f;
    /// <summary>Line segments in the crosshair's progress ring (a mined block's break, a log's split): enough to read as a smooth circle.</summary>
    public const int CrosshairRingSegments = 96;

    // --- HUD feedback (HotbarNameFade, HotbarPickupPop) ---
    // Selecting a hotbar slot (or the selected slot changing item) shows the item's name above
    // the hotbar: fully opaque for the hold, then faded out, about 1.5 s in all.
    public const float HotbarNameHoldSeconds = 1.0f;
    public const float HotbarNameFadeSeconds = 0.5f;
    // A name too wide for its box (the equipment card's) scrolls back and forth: it rests this long at each end,
    // and travels at MarqueeSpeed canvas pixels per second.
    public const float MarqueeHoldSeconds = 1.0f;
    public const float MarqueeSpeed = 30f;
    // A slot whose count rises (a pickup, a craft result, a server snapshot) bumps its icon to
    // this scale and springs back over the duration. The hotbar's icon fill leaves room for it.
    public const float HotbarPopSeconds = 0.3f;
    public const float HotbarPopScale = 1.3f;

    // How long a broken tool's hotbar slot flashes, and the strength of its white overlay at the start
    public const float HotbarFlashSeconds = 0.35f;
    public const float HotbarFlashAlpha = 0.6f;

    // --- UI animations (PanelTransition, PickupFlyIcons) ---
    // The [E] panel fades and slides up into place over the open time and fades away over the
    // shorter close time; the slide is how many canvas pixels it starts below its place.
    public const float PanelOpenSeconds = 0.18f;
    public const float PanelCloseSeconds = 0.12f;
    public const float PanelSlidePixels = 28f;

    // A collected drop's icon arcs from where the drop was into its hotbar slot over this long,
    // bowed up by the arc height at mid-flight and shrinking to the end scale on arrival.
    public const float PickupFlySeconds = 0.4f;
    public const float PickupFlyArcPixels = 60f;
    public const float PickupFlyEndScale = 0.6f;

    // The sparkle trail behind an item dragged across the [E] panel (DragTrail): particles per canvas pixel the
    // pointer travels, their lifetime, square size, scatter around the pointer and drift (canvas pixels per second).
    public const int DragTrailMax = 48;
    public const float DragTrailSpawnPerPixel = 0.25f;
    public const float DragTrailLifeSeconds = 0.45f;
    public const float DragTrailSizePixels = 6f;
    public const float DragTrailSpreadPixels = 14f;
    public const float DragTrailDriftPixelsPerSecond = 30f;
    public const float DragTrailFallPixelsPerSecond = 24f;
    public const byte DragTrailAlpha = 200;

    // The player's active status effects (HudRenderer.DrawEffects): one icon per effect, this many
    // canvas pixels square, in a row beside the hearts with this gap between icons and before them.
    public const float EffectIconSize = 28f;
    public const float EffectIconGap = 6f;

    // The bottom-right pickup feed (PickupFeed): a row lives this long after its last pickup, fades over
    // the final stretch, and the feed shows at most this many rows.
    public const float PickupFeedSeconds = 3f;
    public const float PickupFeedFadeSeconds = 0.4f;
    public const int PickupFeedMaxRows = 6;

    // The boss bar in the middle of the screen's top; the dungeon strip in the corner keeps clear of it.
    public const float BossBarWidth = 640f;
    // A dead pool's bar (BossBarPieces) starts to go once its eased fill is down to this share, and takes this long to
    // close while the others grow into its place.
    public const float BossBarDrainedShare = 0.01f;
    public const float BossBarPartLeaveSeconds = 0.4f;

    // The strip of the dungeon a player is in (DungeonStrip): how often the authoritative side reads what it says, how
    // fast it slides in and out, how many pieces crack a second when several fell at once, and how long its door, boss and
    // keys jump when they change.
    public const float DungeonReadSeconds = 0.2f;
    public const float DungeonStripSlideRate = 7f;
    public const float DungeonPiecesPerSecond = 2.2f;
    public const float DungeonPopSeconds = 0.35f;
}
