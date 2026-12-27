using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.Rendering.Overlays.UIRenderer;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The HUD over the world: the crosshair, the hearts, the air, the mana bar, the status-effect icons, the hotbar and the selected item's name, the
/// held staff's spell slot, the
/// toast line, the FPS counter and the profiler table, the hover tooltip and the Tab player list,
/// plus the hotbar hit-test over the same <see cref="HotbarLayout"/> the draw reads. It owns the
/// crosshair, heart and effect-icon sprites, which <see cref="UIRenderer"/> creates and deletes through it at
/// their original points, and draws through the <see cref="UIRenderer"/> primitives. Render thread
/// only.
/// </summary>
internal sealed class HudRenderer : IDisposable
{
    private const float CrosshairSize = 32f;

    // Hearts row above the hotbar, in pixels. The sprites are 32px wide with 1px of empty
    // padding down each side, so only the middle 30px are drawn and the stride matches it:
    // neighbors sit exactly edge to edge with no double-padding gap.
    private const float HeartDrawWidth = 30f;
    private const float HeartDrawHeight = 32f;
    private const float HeartStride = 30f;
    // The hearts clear the stamina and mana bars between them and the hotbar
    private const float HeartGap = StaminaBarGap + StaminaBarHeight + ManaBarGap + ManaBarHeight + 6f;
    // The air bubbles ride a row above the hearts, right-aligned with it like Minecraft's
    private const float BubbleDrawSize = 34f;
    private const float BubbleStride = 28f;
    private const float BubbleGap = 6f;
    // The thin stamina bar sits just above the hotbar, the mana bar above it, under the hearts, which with the
    // bubbles, the item name and the toast stack above it
    private const float StaminaBarHeight = 8f;
    private const float StaminaBarGap = 4f;
    private const float ManaBarHeight = 12f;
    private const float ManaBarGap = 3f;
    // Both are liquid bars (LiquidBar): a deep body, a lit color and a breath, over one shared track. An exhausted
    // stamina bar runs red and throbs.
    private static readonly Rgba VitalBarTrack = Rgba.Gray(0.04f, 0.6f);
    private static readonly LiquidBarStyle ManaLiquid = new(new Rgba(22, 44, 176), new Rgba(96, 178, 255), 0.14f, 2.8f);
    internal static readonly LiquidBarStyle StaminaLiquid =
        new(new Rgba(178, 104, 14), new Rgba(255, 226, 96), 0.1f, 2.2f);
    internal static readonly LiquidBarStyle StaminaExhaustedLiquid =
        new(new Rgba(112, 22, 16), new Rgba(238, 92, 54), 0.45f, 0.6f);
    // The selected item's name (DrawHotbarName) sits this far above the hearts row, leaving room
    // for descenders.
    private const float HotbarNameGap = 12f;
    // The held staff's slot line (DrawStaffSlot) starts this far right of the hotbar row's right edge
    private const float StaffSlotGap = 12f;

    // Hotbar metrics, in pixels
    // Aliases of the shared hotbar geometry (HotbarLayout), so the HUD draws read short names.
    private const float SlotSize = HotbarLayout.SlotSize;
    private const float BottomMargin = HotbarLayout.BottomMargin;
    // The toast row sits this far above the item-name row, so the two never overlap
    private const float ToastRowGap = 26f;
    // Smallest width of the Tab player list panel; a long name widens it
    private const float PlayerListWidth = 200f;

    // Fraction of a slot the icon's footprint fills, leaving a margin inside the border
    private const float IconFill = 0.72f;

    // The FPS counter's top-left corner, in pixels; the profiler table starts one line below it
    private const float FpsTop = 10f;

    // Frame-timing overlay (DrawProfiler), in pixels
    private const float ProfilerLeft = 10f;
    private const float ProfilerPadding = 6f;
    private static readonly Rgba ProfilerBackground = Rgba.Gray(0.04f, 0.6f);

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly uint _crosshairTexture;
    private readonly uint _heartTexture;
    private readonly uint _heartEmptyTexture;
    private readonly uint _bubbleTexture;
    private readonly Mesh _bubbleMesh;
    // One HUD icon per status effect id (StatusEffect.Id), 0 where the effect names no icon
    private readonly uint[] _effectIcons = new uint[StatusEffect.MaxKinds];

    // Heart sprites with the 1px side padding cropped out of their UVs (see the Heart
    // metrics above); a partly filled heart clips the full sprite with a scissor.
    private readonly Mesh _heartEmptyMesh;
    private readonly Mesh _heartFullMesh;

    // The crosshair's five cropped pieces (see DrawCrosshair)
    private readonly Mesh _crosshairCenterMesh;
    private readonly Mesh[] _crosshairArmMeshes;

    // The boss bar: a name line over a bar cut from the 48x32 boss_health sheet (16 px segments, 16 px rows),
    // drawn at two canvas units per texture pixel
    private const float BossBarWidth = HudConfig.BossBarWidth;
    private const float BossBarHeight = 32f;
    private const float BossBarNameGap = 12f;
    // Between the short bars of a boss with several pools
    private const float BossBarPartGap = 16f;
    private readonly SegmentedBarRenderer _bossBar;

    // The shown values of the hearts, the boss bar and the mana bar, which ease toward the real ones
    // (-1 until the first draw, so a bar starts at its true value instead of sliding in)
    private float _shownHealth = -1f;
    private float[] _shownBoss = [-1f];
    private float _shownMana = -1f;
    private float _shownStamina = -1f;
    // The drain ghosts of the mana and stamina bars (LiquidBar.StepGhost): where each stood before a spend
    private float _ghostMana;
    private float _ghostStamina;
    private float _barDt;
    private bool _bossDrawn;
    private float _barTime = -1f;

    /// <summary>How much vertical room the boss bar block (name and bar) takes under <c>top</c>, in canvas units.</summary>
    internal static float BossBarBlockHeight => TextSize.Body + BossBarNameGap + BossBarHeight;

    internal HudRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _bossBar = new SegmentedBarRenderer(gl, ui, "assets/textures/ui/boss_health.png", 16, 16);

        _crosshairTexture = TextureLoader.LoadFromFile(gl, "assets/textures/crosshair.png");
        _heartTexture = TextureLoader.LoadFromFile(gl, "assets/textures/ui/heart.png");
        _heartEmptyTexture = TextureLoader.LoadFromFile(gl, "assets/textures/ui/heart_empty.png");
        _bubbleTexture = TextureLoader.LoadFromFile(gl, "assets/textures/ui/bubble.png");
        _bubbleMesh = Primitives.CreateRectangle(gl, 1f, 1f);
        foreach (var effect in StatusEffectRegistry.All)
            if (effect.IconPath != null)
                _effectIcons[effect.Id] = TextureLoader.LoadFromFile(gl, effect.IconPath);
        var heartUv = new UvRect(new Vector2(1f / 32f, 0f), new Vector2(31f / 32f, 1f));
        _heartEmptyMesh = Primitives.CreateRectangle(gl, 1f, 1f, uv: heartUv);
        _heartFullMesh = Primitives.CreateRectangle(gl, 1f, 1f, uv: heartUv);

        // The crosshair's five pieces, cropped out of the 16x16 texture: a 4x4 center dot and four
        // 5x4 pills with an empty row and column between them (see DrawCrosshair)
        _crosshairCenterMesh = Primitives.CreateRectangle(gl, 1f, 1f, uv: CrosshairUv(6f, 6f, 10f, 10f));
        _crosshairArmMeshes =
        [
            Primitives.CreateRectangle(gl, 1f, 1f, uv: CrosshairUv(6f, 0f, 10f, 5f)),
            Primitives.CreateRectangle(gl, 1f, 1f, uv: CrosshairUv(6f, 11f, 10f, 16f)),
            Primitives.CreateRectangle(gl, 1f, 1f, uv: CrosshairUv(0f, 6f, 5f, 10f)),
            Primitives.CreateRectangle(gl, 1f, 1f, uv: CrosshairUv(11f, 6f, 16f, 10f)),
        ];
    }

    /// <summary>
    /// Starts a HUD frame at <paramref name="time"/> (seconds): the step the hearts, boss bar and mana
    /// bar ease by this frame. Call once before their draws.
    /// </summary>
    internal void BeginBars(float time)
    {
        _barDt = _barTime < 0f ? 0f : time - _barTime;
        if (!_bossDrawn)
            Array.Fill(_shownBoss, -1f);
        _bossDrawn = false;
        _barTime = time;
    }

    private float Ease(ref float shown, float target)
    {
        shown = shown < 0f ? target : MathUtils.Damp(shown, target, HudConfig.BarDampRate, _barDt);
        return shown;
    }

    // One crosshair piece's pixel rect (y measured from the texture's top) as a UV rect
    private static UvRect CrosshairUv(float x0, float y0, float x1, float y1) =>
        new(new Vector2(x0 / CrosshairTextureSize, 1f - y1 / CrosshairTextureSize),
            new Vector2(x1 / CrosshairTextureSize, 1f - y0 / CrosshairTextureSize));

    /// <summary>
    /// The crosshair, cropped out of the 16x16 texture into its five pieces: the center dot stays
    /// put while the four arms slide outward with a throw's charge (snapping back on release), a
    /// smooth ring around them fills with <paramref name="progress"/> while a block is
    /// mined or a log split (nothing at zero, so creative never shows it) and an X flashes at
    /// <paramref name="hitMarker"/> when a hit lands.
    /// </summary>
    internal void DrawCrosshair(float throwCharge = 0f, float progress = 0f, float hitMarker = 0f)
    {
        var center = _ui.ScreenCenter;
        var unit = CrosshairSize / CrosshairTextureSize;
        var spread = MathUtils.SmoothStep(MathUtils.Clamp01(throwCharge)) * CrosshairSpreadPx;

        // The pieces' pixel rects in the texture: the dot at the middle, one pill per direction,
        // an empty row and column between each
        _ui.DrawMesh(_crosshairCenterMesh, RectTransform(center, new Vector2(4f * unit)), Rgba.White, _crosshairTexture);
        for (var i = 0; i < _crosshairArmMeshes.Length; i++)
        {
            var (size, offset) = i switch
            {
                0 => (new Vector2(4f, 5f), new Vector2(0f, -5.5f)),
                1 => (new Vector2(4f, 5f), new Vector2(0f, 5.5f)),
                2 => (new Vector2(5f, 4f), new Vector2(-5.5f, 0f)),
                _ => (new Vector2(5f, 4f), new Vector2(5.5f, 0f)),
            };
            var position = center + new Vector2(offset.X * unit, offset.Y * unit)
                + (i switch
                {
                    0 => new Vector2(0f, -spread),
                    1 => new Vector2(0f, spread),
                    2 => new Vector2(-spread, 0f),
                    _ => new Vector2(spread, 0f),
                });
            _ui.DrawMesh(_crosshairArmMeshes[i], RectTransform(position, size * unit), Rgba.White, _crosshairTexture);
        }

        // The progress ring around the crosshair: a faint track and the finished share drawn over it, smooth like the
        // loading spinner's, for a mined block's break or a log's split (nothing at zero, so creative never shows it)
        DrawProgressRing(center, MathUtils.Clamp01(progress));

        // The hit marker: two bars crossed at 45 degrees, fading out with the mark
        var mark = MathUtils.Clamp01(hitMarker);
        if (mark > 0.001f)
        {
            var color = new Rgba(255, 96, 96, (byte)(mark * 255f + 0.5f));
            for (var i = 0; i < 2; i++)
            {
                var rotation = Matrix4x4.CreateRotationZ((i == 0 ? 1f : -1f) * MathF.PI * 0.25f);
                var model = Matrix4x4.CreateScale(CrosshairMarkerLength, CrosshairMarkerWidth, 1f)
                            * rotation
                            * Matrix4x4.CreateTranslation(center.X, center.Y, 0f);
                _ui.DrawMesh(_ui.UnitSquare, model, color);
            }
        }
    }

    // The progress ring: a track of short line segments, and an arc of them from the top clockwise to the share done
    private void DrawProgressRing(Vector2 center, float progress)
    {
        if (progress <= 0.001f) return;
        const int segments = HudConfig.CrosshairRingSegments;
        // Opaque, so no translucent overlap shows where two segments meet
        var track = Rgba.Gray(0.25f);
        var lit = (int)MathF.Ceiling(progress * segments);
        for (var s = 0; s < segments; s++)
        {
            var from = RingPoint(center, (float)s / segments);
            var to = RingPoint(center, (float)(s + 1) / segments);
            _ui.Quests.DrawLine(from, to, CrosshairRingThickness, track);
            if (s >= lit) continue;
            // The last lit segment ends exactly at the progress, so the arc grows continuously
            var end = MathF.Min((s + 1f) / segments, progress);
            _ui.Quests.DrawLine(from, RingPoint(center, end), CrosshairRingThickness, Rgba.White);
        }
    }

    private static Vector2 RingPoint(Vector2 center, float turns)
    {
        var angle = turns * MathF.Tau;
        return center + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * CrosshairRingRadius;
    }

    // The crosshair texture's edge in pixels (its pieces' rects are authored against it)
    private const float CrosshairTextureSize = 16f;
    // How far a fully charged throw pushes the arms outward, in canvas units
    private const float CrosshairSpreadPx = 7f;
    // The progress ring's radius and line thickness
    private const float CrosshairRingRadius = 18f;
    private const float CrosshairRingThickness = 3f;
    // The hit marker's bars: their length and thickness
    private const float CrosshairMarkerLength = 26f;
    private const float CrosshairMarkerWidth = 3f;

    /// <summary>
    /// The survival hearts: 10 in a row centered above the hotbar, 1 heart per 10 HP.
    /// Every heart draws its empty shell first and the red heart over it, clipped from the
    /// left to its exact share of the (eased) HP, so damage reads continuously.
    /// </summary>
    internal void DrawHearts(int health, int maxHealth = PlayerHealth.MaxHealth)
    {
        var hp = Math.Clamp(Ease(ref _shownHealth, health), 0f, maxHealth);
        // Ten hearts always: each stands for a tenth of the pool, so gear that grows the pool grows every heart
        var perHeart = maxHealth / (float)PlayerHealth.HeartCount;
        var rowWidth = HeartDrawWidth + (PlayerHealth.HeartCount - 1) * HeartStride;
        var firstX = (_ui.ScreenSize.X - rowWidth) * 0.5f + HeartDrawWidth * 0.5f;
        var hotbarTop = _ui.ScreenSize.Y - BottomMargin - SlotSize;
        var centerY = hotbarTop - HeartGap - HeartDrawHeight * 0.5f;
        var fullSize = new Vector2(HeartDrawWidth, HeartDrawHeight);

        for (var i = 0; i < PlayerHealth.HeartCount; i++)
        {
            var center = new Vector2(firstX + i * HeartStride, centerY);
            _ui.DrawMesh(_heartEmptyMesh, RectTransform(center, fullSize), Rgba.White, _heartEmptyTexture);

            var share = Math.Clamp((hp - i * perHeart) / perHeart, 0f, 1f);
            if (share <= 0f) continue;
            if (share >= 1f - 1e-3f)
            {
                _ui.DrawMesh(_heartFullMesh, RectTransform(center, fullSize), Rgba.White, _heartTexture);
                continue;
            }
            DrawHeartFill(center, fullSize, share);
        }
    }

    /// <summary>
    /// A partly filled heart: the red heart clipped to its left <paramref name="share"/>, so the HP reads
    /// to the pixel instead of in half-heart steps.
    /// </summary>
    private void DrawHeartFill(Vector2 center, Vector2 size, float share)
    {
        var topLeft = center - size * 0.5f + _ui.OverlayOffset;
        var (sx, sy, sw, sh) = UiCanvas.ScissorRect(topLeft, new Vector2(size.X * share, size.Y),
            _ui.Scale, _ui.WindowSize, _ui.FramebufferSize);
        _gl.Enable(EnableCap.ScissorTest);
        _gl.Scissor(sx, sy, (uint)sw, (uint)sh);
        try
        {
            _ui.DrawMesh(_heartFullMesh, RectTransform(center, size), Rgba.White, _heartTexture);
        }
        finally
        {
            _gl.Disable(EnableCap.ScissorTest);
        }
    }

    /// <summary>The hearts row's right edge and vertical center on the canvas, where the climate gauge
    /// (<see cref="Climate.ClimateGaugeRenderer"/>) starts.</summary>
    internal (float Right, float CenterY) HeartsRowEdge()
    {
        var rowWidth = HeartDrawWidth + (PlayerHealth.HeartCount - 1) * HeartStride;
        var hotbarTop = _ui.ScreenSize.Y - BottomMargin - SlotSize;
        return ((_ui.ScreenSize.X + rowWidth) * 0.5f, hotbarTop - HeartGap - HeartDrawHeight * 0.5f);
    }

    /// <summary>
    /// The air meter: <see cref="PlayerHealth.HeartCount"/> bubbles in a row over the hearts, right-aligned
    /// with them, one per tenth of a lung. A bubble fades with the air in it and an empty slot draws
    /// nothing, so the row shrinks as the player runs out. Hidden with a full lung or when dead.
    /// </summary>
    internal void DrawAir(float airShare, int health)
    {
        if (airShare >= 1f || health <= 0)
            return;
        var rowRight = _ui.ScreenSize.X * 0.5f
            + (HeartDrawWidth + (PlayerHealth.HeartCount - 1) * HeartStride) * 0.5f;
        var hotbarTop = _ui.ScreenSize.Y - BottomMargin - SlotSize;
        var centerY = hotbarTop - HeartGap - HeartDrawHeight - BubbleGap - BubbleDrawSize * 0.5f;
        var size = new Vector2(BubbleDrawSize);
        var bubbles = Math.Clamp(airShare, 0f, 1f) * PlayerHealth.HeartCount;
        for (var i = 0; i < PlayerHealth.HeartCount; i++)
        {
            var fill = Math.Clamp(bubbles - i, 0f, 1f);
            if (fill <= 0f)
                continue;
            // Index 0 is the rightmost: the row empties from the left, the way a lung runs out
            var center = new Vector2(rowRight - BubbleDrawSize * 0.5f - i * BubbleStride, centerY);
            _ui.DrawMesh(_bubbleMesh, RectTransform(center, size), Rgba.FromFloat(1f, 1f, 1f, fill), _bubbleTexture);
        }
    }

    /// <summary>
    /// The mana bar: a liquid bar (<see cref="LiquidBar"/>) as wide as the hotbar row, just above it, its blue
    /// fill growing from the left with <paramref name="manaShare"/>. Hidden while dead and in
    /// <paramref name="creative"/>, which casts for free.
    /// </summary>
    internal void DrawMana(float manaShare, int health, bool creative)
    {
        if (health <= 0 || creative)
            return;
        var centerY = _ui.ScreenSize.Y - BottomMargin - SlotSize - StaminaBarGap - StaminaBarHeight - ManaBarGap
                      - ManaBarHeight * 0.5f;
        DrawLiquidBar(centerY, ManaBarHeight, ManaLiquid, Ease(ref _shownMana, manaShare), ref _ghostMana);
    }

    /// <summary>
    /// The stamina bar: a thin liquid bar as wide as the hotbar row, right on top of it, its amber fill growing from the
    /// left with <paramref name="staminaShare"/>, red and throbbing while <paramref name="exhausted"/> (no sprint until it has
    /// refilled a share). Hidden while dead and in <paramref name="creative"/>, which never tires.
    /// </summary>
    internal void DrawStamina(float staminaShare, bool exhausted, int health, bool creative)
    {
        if (health <= 0 || creative)
            return;
        var centerY = _ui.ScreenSize.Y - BottomMargin - SlotSize - StaminaBarGap - StaminaBarHeight * 0.5f;
        DrawLiquidBar(centerY, StaminaBarHeight, exhausted ? StaminaExhaustedLiquid : StaminaLiquid,
            Ease(ref _shownStamina, staminaShare), ref _ghostStamina);
    }

    // One liquid bar as wide as the hotbar row, centered on the screen at centerY, stepping its drain ghost
    private void DrawLiquidBar(float centerY, float height, in LiquidBarStyle style, float share, ref float ghost)
    {
        ghost = LiquidBar.StepGhost(ghost, share, _barDt);
        var size = new Vector2(HotbarLayout.RowWidth(), height);
        _ui.LiquidBars.Draw(new Vector2(_ui.ScreenSize.X * 0.5f, centerY),
            LiquidBar.For(style, VitalBarTrack, size, share, ghost, _barTime));
    }

    /// <summary>
    /// The boss bar: the name of <paramref name="boss"/> centered over a bar centered on the screen, its top at
    /// <paramref name="top"/> and filled left to right by its share; a boss with several pools (the Old Bloom's hearts) has
    /// one short bar for each, side by side in the same width. The name is drawn whole, never cut or wrapped.
    /// </summary>
    internal void DrawBossBar(BossBarState boss, float top)
    {
        _bossDrawn = true;
        var centerX = _ui.ScreenSize.X * 0.5f;
        _ui.DrawTextCentered(boss.Name, centerX, top, _ui.CountScale, Rgba.White);
        var corner = new Vector2(centerX - BossBarWidth * 0.5f, top + TextSize.Body + BossBarNameGap);
        var parts = boss.Parts?.Count ?? 1;
        if (_shownBoss.Length != parts)
        {
            _shownBoss = new float[parts];
            Array.Fill(_shownBoss, -1f);
        }
        var width = (BossBarWidth - (parts - 1) * BossBarPartGap) / parts;
        for (var part = 0; part < parts; part++)
            _bossBar.Draw(corner + new Vector2(part * (width + BossBarPartGap), 0f), width, BossBarHeight,
                Ease(ref _shownBoss[part], boss.Parts?[part] ?? boss.Share));
    }

    /// <summary>
    /// The player's active status effects: one icon per bit of <paramref name="mask"/>
    /// (<see cref="StatusEffect.Bit"/>) whose effect names one, in id order, in a row ending just left
    /// of the hearts and centered on them, so it never meets the air bubbles, the item name or the
    /// toast stacked above the hearts. Hidden while dead or with no effect.
    /// </summary>
    internal void DrawEffects(uint mask, int health)
    {
        if (health <= 0)
            return;
        var shown = ShownEffects(mask);
        if (shown == 0)
            return;

        var heartsLeft = (_ui.ScreenSize.X - (HeartDrawWidth + (PlayerHealth.HeartCount - 1) * HeartStride)) * 0.5f;
        var hotbarTop = _ui.ScreenSize.Y - BottomMargin - SlotSize;
        var centerY = hotbarTop - HeartGap - HeartDrawHeight * 0.5f;
        DrawEffectIcons(mask, heartsLeft - HudConfig.EffectIconGap - (shown - 1) * EffectStride - HudConfig.EffectIconSize * 0.5f,
            centerY);
    }

    /// <summary>
    /// A centered row of the status effects' icons in <paramref name="mask"/>, its top at <paramref name="top"/>, the
    /// same icons <see cref="DrawEffects"/> draws (the look-at label's mob line). Returns the y below the row, or
    /// <paramref name="top"/> when no effect has an icon.
    /// </summary>
    internal float DrawEffectRow(uint mask, float centerX, float top)
    {
        var shown = ShownEffects(mask);
        if (shown == 0)
            return top;
        const float size = HudConfig.EffectIconSize;
        DrawEffectIcons(mask, centerX - (shown - 1) * EffectStride * 0.5f, top + size * 0.5f);
        return top + size + HudConfig.EffectIconGap;
    }

    private const float EffectStride = HudConfig.EffectIconSize + HudConfig.EffectIconGap;

    // How many effects of `mask` have an icon to draw
    private int ShownEffects(uint mask)
    {
        var shown = 0;
        for (var id = 0; id < StatusEffect.MaxKinds; id++)
            if ((mask & (1 << id)) != 0 && _effectIcons[id] != 0)
                shown++;
        return shown;
    }

    // The icons of `mask`'s effects in id order, left to right from the first icon's center at firstX
    private void DrawEffectIcons(uint mask, float firstX, float centerY)
    {
        var x = firstX;
        for (var id = 0; id < StatusEffect.MaxKinds; id++)
        {
            if ((mask & (1 << id)) == 0 || _effectIcons[id] == 0)
                continue;
            _ui.DrawMesh(_bubbleMesh, RectTransform(new Vector2(x, centerY), new Vector2(HudConfig.EffectIconSize)), Rgba.White,
                _effectIcons[id]);
            x += EffectStride;
        }
    }

    /// <summary>
    /// The Tab player list: a centered panel with a header and one line per online player (the local
    /// one first), drawn over the HUD while Tab is held.
    /// </summary>
    internal void DrawPlayerList(IReadOnlyList<string> names)
    {
        if (_ui.Font == null || names.Count == 0) return;
        using var _ = _ui.UseFont(UiFont.Body);

        var lineHeight = TextSize.Body + 10f;
        var width = PlayerListWidth;
        foreach (var name in names)
            width = MathF.Max(width, _ui.TextWidth(name, _ui.CountScale) + 40f);
        var height = lineHeight * (names.Count + 1) + 24f;
        var center = new Vector2(_ui.ScreenSize.X * 0.5f, _ui.ScreenSize.Y * 0.28f);
        _ui.Bevel.Panel(new UiRect(center, new Vector2(width, height)));

        var top = center.Y - height * 0.5f + 14f;
        using (_ui.UseFont(UiFont.Display))
            _ui.DrawTextCentered($"Players ({names.Count})", center.X, top, _ui.CountScale, AccentAmber);
        for (var i = 0; i < names.Count; i++)
        {
            _ui.DrawText(names[i], new Vector2(center.X - width * 0.5f + 20f, top + lineHeight * (i + 1)),
                _ui.CountScale, Rgba.White);
        }
    }

    /// <summary>
    /// One hover tooltip (see <see cref="ItemTooltip"/>): a panel just below-right of the cursor
    /// with the hovered item's lines, clamped inside the canvas. The box wears the hovered item's rarity
    /// chrome (<see cref="RarityChromeRenderer"/>, animated on <paramref name="time"/>), or the plain
    /// border for a Common item.
    /// </summary>
    internal void DrawTooltip(Vector2 anchor, IReadOnlyList<string> lines, IReadOnlyDictionary<int, Rgba> colors,
        Rarity rarity, float time, float? barFraction = null)
    {
        if (_ui.Font == null || lines.Count == 0) return;
        // Every line in the body font, measured in the same face the box is sized by
        using var _ = _ui.UseFont(UiFont.Body);

        // Each source line wraps to the tooltip's width and keeps its own color on every wrapped row; the layout then clamps the
        // row count and places the box beside the anchor (canvas units) inside the canvas
        float Measure(ReadOnlySpan<char> text) => _ui.Font.MeasureSize(text.ToString(), _ui.CountScale).X;
        var wrapped = new List<string>();
        var rowColors = new List<Rgba>();
        for (var i = 0; i < lines.Count; i++)
        {
            var before = wrapped.Count;
            TextWrap.Wrap(lines[i], TooltipMaxTextWidth, Measure, wrapped);
            var color = colors.TryGetValue(i, out var picked) ? picked : i == 0 ? Rgba.White : TextDim;
            for (var row = before; row < wrapped.Count; row++) rowColors.Add(color);
        }

        var lineHeight = TextSize.Body + 6f;
        var layout = TooltipLayout.Compute(wrapped, anchor, _ui.ScreenSize, TooltipMaxTextWidth, TooltipMaxLines, lineHeight, Measure, barFraction.HasValue ? lineHeight : 0f);
        _ui.Bevel.Draw(layout.Box, Bevels.PanelOpaque with { Chamfer = 1 });
        // The rarity chrome glows over the bevel's own rim
        var style = RarityStyle.Of(rarity);
        if (style.HasChrome)
            _ui.Chrome.DrawTooltip(layout.Box.Center, layout.Box.Size, style, time);

        var pad = UiTheme.Space.Md;
        if (barFraction is { } fuel)
        {
            var width = layout.Box.Size.X - pad * 2f;
            var y = layout.Box.Bottom - pad - 4f;
            _ui.DrawRect(new Vector2(layout.Box.Center.X, y), new Vector2(width, 5f), SlotBorderColor);
            if (fuel > 0f) _ui.DrawRect(new Vector2(layout.Box.Left + pad + width * fuel * .5f, y), new Vector2(width * fuel, 5f), AccentAmber);
        }
        for (var i = 0; i < layout.Lines.Count; i++)
            _ui.DrawText(layout.Lines[i], new Vector2(layout.Box.Left + pad, layout.Box.Top + pad + lineHeight * i),
                _ui.CountScale, rowColors[i]);
    }

    // The widest a tooltip line runs before it wraps, and the most rows a tooltip shows
    private const float TooltipMaxTextWidth = 320f;
    private const int TooltipMaxLines = 18;

    /// <summary>
    /// One toast line (<see cref="HudToast"/>) centered a little above the item-name row, at
    /// <paramref name="alpha"/>. The chat log sits bottom-left, clear of the centered hotbar.
    /// </summary>
    internal void DrawToast(string text, float alpha)
    {
        var a = MathUtils.Clamp01(alpha);
        if (_ui.Font == null || a <= 0.004f || string.IsNullOrEmpty(text)) return;

        var heartsTop = HotbarLayout.Top(_ui.ScreenSize) - HeartGap - HeartDrawHeight;
        var top = heartsTop - HotbarNameGap - TextSize.Body - ToastRowGap;
        // A small bevel card behind the line, so it reads over any scene; the whole card fades through the overlay alpha
        using var _ = _ui.UseFont(UiFont.Body);
        _ui.SetOverlay(Vector2.Zero, a);
        var line = _ui.FitLine(text, _ui.CountScale, _ui.ScreenSize.X - 4f * UiTheme.Space.Lg);
        var width = _ui.TextWidth(line.Text, line.Scale);
        var center = new Vector2(_ui.ScreenSize.X * 0.5f, top + TextSize.Body * 0.5f);
        _ui.Bevel.Draw(new UiRect(center, new Vector2(width + UiTheme.Space.Lg * 2f, TextSize.Body + UiTheme.Space.Md * 1.5f)),
            Bevels.Panel with { Chamfer = 1 });
        _ui.DrawTextMiddle(line.Text, center, line.Scale, Rgba.White);
        _ui.ClearOverlay();
    }

    /// <summary>
    /// The pickup feed (<see cref="PickupFeed"/>): one right-aligned row per recent pickup in the
    /// bottom-right corner, "[icon] Name +gained (total)", the newest at the bottom.
    /// </summary>
    internal void DrawPickupFeed(PickupFeed feed, float headingDegrees, float timeSeconds)
    {
        if (_ui.Font == null) return;
        var rowHeight = SlotSize * 0.5f + UiTheme.Space.Md;
        var iconSize = rowHeight - UiTheme.Space.Sm;
        var right = _ui.ScreenSize.X - UiTheme.Space.Lg;
        var bottom = _ui.ScreenSize.Y - UiTheme.Space.Lg;
        for (var i = 0; i < feed.Count; i++)
        {
            var row = feed.At(i);
            var a = PickupFeed.Alpha(row);
            if (a <= 0.004f) continue;

            var text = $"{Inventory.DisplayName(row.Id)} +{row.Gained} ({row.Total})";
            using var _ = _ui.UseFont(UiFont.Body);
            var textWidth = _ui.TextWidth(text, _ui.CountScale);
            var width = iconSize + UiTheme.Space.Sm + textWidth + UiTheme.Space.Lg * 2f;
            var center = new Vector2(right - width * 0.5f,
                bottom - rowHeight * 0.5f - (feed.Count - 1 - i) * (rowHeight + UiTheme.Space.Sm));
            // Each row fades as a whole through the overlay alpha
            _ui.SetOverlay(Vector2.Zero, a);
            _ui.Bevel.Draw(new UiRect(center, new Vector2(width, rowHeight)), Bevels.Panel with { Chamfer = 1 });
            var left = center.X - width * 0.5f + UiTheme.Space.Lg;
            _ui.DrawIdIcon(new Vector2(left + iconSize * 0.5f, center.Y), iconSize, row.Id, headingDegrees, timeSeconds);
            _ui.DrawTextCenteredY(text, left + iconSize + UiTheme.Space.Sm, center.Y, _ui.CountScale, Rgba.White);
            _ui.ClearOverlay();
        }
    }

    /// <summary>
    /// The selected item's name centered over the hearts row (see <see cref="HotbarNameFade"/>),
    /// at <paramref name="alpha"/>, fitted to the hotbar's width. The chat log sits bottom-left,
    /// clear of the centered hotbar, so the two never overlap.
    /// </summary>
    internal void DrawHotbarName(string name, float alpha)
    {
        var a = MathUtils.Clamp01(alpha);
        if (_ui.Font == null || a <= 0.004f || string.IsNullOrEmpty(name)) return;

        var heartsTop = HotbarLayout.Top(_ui.ScreenSize) - HeartGap - HeartDrawHeight;
        var top = heartsTop - HotbarNameGap - TextSize.Body;
        _ui.TextFade = a;
        try
        {
            _ui.DrawTextCenteredFitted(name, _ui.ScreenSize.X * 0.5f, top, _ui.CountScale, Rgba.White, HotbarLayout.RowWidth());
        }
        finally
        {
            _ui.TextFade = 1f;
        }
    }

    /// <summary>
    /// The held staff's spell slot line (see <see cref="StaffSlotIndicator"/>), drawn plain like the item
    /// name just right of the hotbar row and centered on it vertically. Shown in creative too, where the
    /// selected slot still decides the cast.
    /// </summary>
    internal void DrawStaffSlot(string label)
    {
        if (_ui.Font == null || string.IsNullOrEmpty(label)) return;

        var left = (_ui.ScreenSize.X + HotbarLayout.RowWidth()) * 0.5f + StaffSlotGap;
        var top = HotbarLayout.CenterY(_ui.ScreenSize) - TextSize.Body * 0.5f;
        _ui.DrawText(label, new Vector2(left, top), _ui.CountScale, Rgba.White);
    }

    internal void DrawFps(int fps) =>
        _ui.DrawText(_ui.TextCache.Fps(fps), new Vector2(ProfilerLeft, FpsTop), _ui.CountScale, Rgba.White);

    /// <summary>
    /// Draws the frame-timing table under the FPS text: a translucent panel sized to the block
    /// so it reads over bright terrain, then one <see cref="UIRenderer.DrawText(string, Vector2, float, Rgba)"/> line per row. The lines
    /// are already formatted by <see cref="FrameProfiler"/> (rebuilt once a second), so this
    /// allocates nothing per frame.
    /// </summary>
    internal float DrawProfiler(IReadOnlyList<string> lines)
    {
        if (_ui.Font == null || lines.Count == 0) return FpsTop + 40f;

        // Cap height of a glyph, so the spacing follows the font rather than a magic number
        var lineStep = _ui.Font.MeasureSize("X".AsSpan(), _ui.CountScale).Y * 1.5f;
        var top = FpsTop + lineStep;

        // Only the longest line is measured — the count font is monospaced, so character
        // count orders the rows by width, and measuring all of them every frame would cost
        // as much again as drawing them
        var longest = 0;
        for (var i = 1; i < lines.Count; i++)
            if (lines[i].Length > lines[longest].Length)
                longest = i;

        var size = new Vector2(
            _ui.Font.MeasureSize(lines[longest].AsSpan(), _ui.CountScale).X + ProfilerPadding * 2f,
            lines.Count * lineStep + ProfilerPadding * 2f);
        _ui.DrawRect(new Vector2(ProfilerLeft - ProfilerPadding + size.X * 0.5f,
            top - ProfilerPadding + size.Y * 0.5f), size, ProfilerBackground);

        for (var i = 0; i < lines.Count; i++)
            _ui.DrawText(lines[i], new Vector2(ProfilerLeft, top + i * lineStep), _ui.CountScale, Rgba.White);
        return top + size.Y;
    }

    /// <summary>The info block (<see cref="DebugInfoLines"/>) on its own translucent panel with its top at <paramref name="top"/>.</summary>
    internal void DrawDebugInfo(IReadOnlyList<string> lines, float top)
    {
        if (_ui.Font == null || lines.Count == 0) return;

        var lineStep = _ui.Font.MeasureSize("X".AsSpan(), _ui.CountScale).Y * 1.5f;
        var longest = 0;
        for (var i = 1; i < lines.Count; i++)
            if (lines[i].Length > lines[longest].Length)
                longest = i;

        var size = new Vector2(
            _ui.Font.MeasureSize(lines[longest].AsSpan(), _ui.CountScale).X + ProfilerPadding * 2f,
            lines.Count * lineStep + ProfilerPadding * 2f);
        _ui.DrawRect(new Vector2(ProfilerLeft - ProfilerPadding + size.X * 0.5f,
            top + size.Y * 0.5f), size, ProfilerBackground);
        for (var i = 0; i < lines.Count; i++)
            _ui.DrawText(lines[i], new Vector2(ProfilerLeft, top + ProfilerPadding + i * lineStep), _ui.CountScale, Rgba.White);
    }

    /// <summary>Draws the hotbar centered along the bottom edge, highlighting the selected slot.</summary>
    /// <param name="inventory">Supplies the hotbar slots and the selected one.</param>
    /// <param name="headingDegrees">Compass heading (0 = north), picking heading-driven sheet frames.</param>
    /// <param name="timeSeconds">Scene clock, picking loop-driven sheet frames.</param>
    /// <param name="pops">Per-slot pickup pops scaling each icon and its count; null draws every slot at rest.</param>
    internal void DrawHotbar(Inventory inventory, float headingDegrees, float timeSeconds, HotbarPickupPop? pops = null)
    {
        var screen = _ui.ScreenSize;
        var slotSize = new Vector2(SlotSize);

        // The hotbar's slots, then the offhand slot to their left (Inventory.OffhandIndex); the pickup pops only
        // exist for the hotbar slots
        for (var i = 0; i <= Inventory.OffhandIndex; i++)
        {
            var center = HotbarLayout.SlotCenter(i, screen);
            var selected = i == inventory.SelectedIndex;

            _ui.Bevel.Draw(new UiRect(center, slotSize), selected ? SelectedSlot : HotbarSlot);
            // A broken tool's slot flashes: a bright panel fading out (HotbarPickupPop.FlashAt)
            var flash = i < Inventory.SlotCount ? pops?.FlashAt(i) ?? 0f : 0f;
            if (flash > 0f)
                _ui.DrawRect(center, slotSize, new Rgba(255, 255, 255,
                    (byte)Math.Clamp(flash * HudConfig.HotbarFlashAlpha * 255f, 0f, 255f)));
        }

        // Icons come after every background so the depth clear can't erase a later slot's panel
        for (var i = 0; i <= Inventory.OffhandIndex; i++)
        {
            var id = inventory.IdAt(i);
            if (id == 0) continue;
            var center = HotbarLayout.SlotCenter(i, screen);
            // The pop marks a pickup; IconFill leaves enough margin for it to stay in the slot
            var iconSize = SlotSize * IconFill * PopScale(pops, i);
            // Items show their flat sprites here like the list rows; blocks keep 3D cubes
            _ui.DrawIdIcon(center, iconSize, id, headingDegrees, timeSeconds,
                look: FluidLayer.FrameOf(inventory.GetToolStack(inventory.ToolInstanceAt(i))));
            _ui.OrbFills.Draw(center, iconSize, id, OrbFillIconRenderer.FillOf(inventory, inventory.ToolInstanceAt(i)));
        }

        // A two-handed item in the main hand disables the offhand: its slot is dimmed and the held item's shadow lies
        // over it, so the offhand reads as taken by the same weapon
        var mainHand = inventory.MainHandItem;
        if (!inventory.OffhandUsable && mainHand != null)
        {
            var offhandCenter = HotbarLayout.SlotCenter(Inventory.OffhandIndex, screen);
            _ui.DrawRect(offhandCenter, slotSize, DisabledOffhandShade);
            _ui.DrawIdIcon(offhandCenter, SlotSize * IconFill, mainHand.Id, headingDegrees, timeSeconds,
                TwoHandedShadowTint);
        }

        // Durability bars sit along the slot bottom, under the icons so they stay visible.
        for (var i = 0; i <= Inventory.OffhandIndex; i++)
        {
            var slot = inventory.SlotAt(i);
            if (!slot.IsTool) continue;
            var fraction = inventory.ToolDurabilityFraction(slot.ToolInstance);
            if (fraction == null) continue;
            var slotCenter = HotbarLayout.SlotCenter(i, screen);
            var center = new Vector2(slotCenter.X,
                slotCenter.Y + SlotSize * 0.5f - DurabilityPadBottom - DurabilityHeight * 0.5f);
            _ui.DrawDurabilityBar(center, SlotSize * DurabilityFill, fraction.Value);
        }

        // Counts overlay the slot's bottom-right corner, after the icons so text is on top.
        // Slots share pool totals, so two slots showing one block show the same number.
        if (_ui.Font != null)
        {
            // A two-handed item wears a small amber mark in its slot's bottom-left corner (SlotMarkers)
            for (var i = 0; i < Inventory.SlotCount; i++)
            {
                if (inventory.IdAt(i) is var twoHandedId and not 0
                    && ItemRegistry.TryGet(twoHandedId) is { TwoHanded: true })
                {
                    var markScale = _ui.CountScale * SlotMarkers.TwoHandedScale;
                    var markSize = _ui.Font.MeasureSize(TwoHandedMark.AsSpan(), markScale);
                    _ui.DrawText(TwoHandedMark, SlotMarkers.Origin(HotbarLayout.SlotCenter(i, screen), SlotSize,
                        SlotMarkers.TwoHanded, markSize), markScale, TwoHandedMarkColor);
                }
            }

            for (var i = 0; i <= Inventory.OffhandIndex; i++)
            {
                if (inventory.IdAt(i) == 0) continue;
                var text = _ui.TextCache.SlotCount(i, inventory.CountAt(i));
                // The count pops with its icon, growing out of the slot's corner
                var countScale = _ui.CountScale * PopScale(pops, i);
                var size = _ui.Font.MeasureSize(text.AsSpan(), countScale);
                _ui.DrawText(text,
                    SlotMarkers.Origin(HotbarLayout.SlotCenter(i, screen), SlotSize, SlotMarkers.Count, size),
                    countScale, Rgba.White);
                DrawAmmoCounter(inventory, i, screen);
            }
        }
    }

    // A bow's ammo counter sits in its slot's top-right corner (SlotMarkers), apart from the stack count and the two-handed mark:
    // cyan while it has a shot, red at 0
    private void DrawAmmoCounter(Inventory inventory, int slot, Vector2 screen)
    {
        if (ItemRegistry.TryGet(inventory.IdAt(slot))?.Bow is not { } bow) return;
        var ammo = BowShot.AmmoCount(bow, inventory);
        var text = _ui.TextCache.SlotAmmo(slot, ammo);
        var size = _ui.Font!.MeasureSize(text.AsSpan(), _ui.CountScale);
        _ui.DrawText(text,
            SlotMarkers.Origin(HotbarLayout.SlotCenter(slot, screen), SlotSize, SlotMarkers.Ammo, size),
            _ui.CountScale, ammo > 0 ? AmmoColor : AmmoEmptyColor);
    }

    internal static readonly Rgba AmmoColor = new(120, 220, 255, 255);
    internal static readonly Rgba AmmoEmptyColor = new(235, 80, 70, 255);

    // A hotbar slot: sunken and see-through; the selected one lighter, rimmed in amber
    private static readonly BevelStyle HotbarSlot = Bevels.Inset with
    {
        FillTop = new Rgba(14, 13, 18, 150), FillBottom = new Rgba(24, 22, 28, 150),
    };
    private static readonly BevelStyle SelectedSlot = Bevels.Inset with
    {
        FillTop = new Rgba(70, 62, 50, 190), FillBottom = new Rgba(48, 42, 36, 190), Outline = AccentAmber,
        Light = new Rgba(30, 24, 18), Dark = new Rgba(246, 208, 118),
    };

    // The two-handed mark, the dimming over a disabled offhand slot and the faded held item drawn over it
    private const string TwoHandedMark = "2H";
    private static readonly Rgba TwoHandedMarkColor = new(240, 200, 90, 255);
    private static readonly Rgba DisabledOffhandShade = new(0, 0, 0, 150);
    private static readonly Rgba TwoHandedShadowTint = new(255, 255, 255, 90);

    // The pickup pop scale of a hotbar slot; the offhand slot never pops
    private static float PopScale(HotbarPickupPop? pops, int slot) =>
        slot < Inventory.SlotCount ? pops?.ScaleAt(slot) ?? 1f : 1f;

    /// <summary>
    /// Draws every collected drop's icon in flight: from where the drop was (its world position
    /// projected through <paramref name="viewProjection"/>) arcing into its hotbar slot. A drop
    /// behind the camera starts from the bottom-center of the screen.
    /// </summary>
    internal void DrawFlyingPickups(PickupFlyIcons flying, Matrix4x4 viewProjection, float headingDegrees, float timeSeconds)
    {
        var screen = _ui.ScreenSize;
        for (var i = 0; i < flying.Count; i++)
        {
            var icon = flying.At(i);
            var clip = Vector4.Transform(new Vector4(icon.WorldPosition, 1f), viewProjection);
            var start = clip.W > 0.001f
                ? new Vector2((clip.X / clip.W * 0.5f + 0.5f) * screen.X, (0.5f - clip.Y / clip.W * 0.5f) * screen.Y)
                : new Vector2(screen.X * 0.5f, screen.Y);
            var progress = PickupFlyIcons.Progress(icon);
            var position = PickupFlyIcons.Arc(start, HotbarLayout.SlotCenter(icon.Slot, screen), progress);
            _ui.DrawIdIcon(position, SlotSize * IconFill * PickupFlyIcons.ScaleAt(progress), icon.Id,
                headingDegrees, timeSeconds);
        }
    }

    /// <summary>Hotbar slot under a window-pixel point (top-left origin), if any.</summary>
    internal int? HotbarSlotAt(Vector2 point)
    {
        point = _ui.ToCanvas(point);
        return HotbarLayout.SlotAt(point, _ui.ScreenSize);
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_crosshairTexture);
        _gl.DeleteTexture(_heartTexture);
        _gl.DeleteTexture(_heartEmptyTexture);
        _gl.DeleteTexture(_bubbleTexture);
        foreach (var icon in _effectIcons)
            if (icon != 0)
                _gl.DeleteTexture(icon);
        _bossBar.Dispose();
        _bubbleMesh.Dispose();
        _heartEmptyMesh.Dispose();
        _heartFullMesh.Dispose();
        _crosshairCenterMesh.Dispose();
        foreach (var arm in _crosshairArmMeshes)
            arm.Dispose();
    }
}
