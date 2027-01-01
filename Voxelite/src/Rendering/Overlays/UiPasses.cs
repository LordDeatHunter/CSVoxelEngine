using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using VoxelEngine.Content;
using VoxelEngine.Data;
using VoxelEngine.Juice;
using VoxelEngine.Player;
using VoxelEngine.Player.Climate;
using VoxelEngine.Player.Scenes;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI.Building;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Riding;
using VoxelEngine.UI.Chest;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.UI.Circle;
using VoxelEngine.Interaction.Ghosts;
using VoxelEngine.Magic.Book;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.Fishing;
using VoxelEngine.UI.Forge;
using VoxelEngine.UI.Dungeons;
using VoxelEngine.UI.OrbTable;
using VoxelEngine.UI.SideConfig;
using VoxelEngine.UI.StationTools;
using VoxelEngine.UI.Steps;
using VoxelEngine.UI.ChestFilter;
using VoxelEngine.UI.CompassPanel;
using VoxelEngine.UI.Sign;
using VoxelEngine.UI.Map;
using VoxelEngine.UI.Quests;
using VoxelEngine.UI.Waystone;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The UI hand-off: the HUD pass over the finished frame (the underwater wash, the damage
/// vignette, the crosshair and look-at label, the compass or clock, the minimap, the hotbar, hearts and toasts,
/// the [E] panel, the circle screen, the waystone screen, the [M] map screen and the pause menu), the chat, tooltip and player-list passes after it, and the
/// world-less frames: the main menu, the opaque loading screen and the loading fade over the first
/// playing frames. Every pass draws through the one <see cref="UIRenderer"/> its owner builds,
/// straight into the default framebuffer in display space. Render thread only.
/// </summary>
internal sealed class UiPasses
{
    private readonly GL _gl;
    private readonly RenderManager _owner;

    private FrameLighting Lighting => _owner.Lighting;
    private TextureUnits Units => _owner.Units;
    private RenderTargets Targets => _owner.Targets;

    // Space between the boss bar block and the look-at label pushed below it
    private const float BossBarLabelGap = 8f;

    // What the frost crystals show, eased frame to frame, and the time of the frame it last advanced
    private readonly FrostVignette _frost = new();
    private float? _frostTime;

    internal UiPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
    }

    // The orb table's screen, with its "how many?" popup over it: nothing behind the popup lights up under the pointer
    private void DrawOrbTable(OrbTableView view, float time)
    {
        var ui = _owner.Ui;
        var pointer = ui.Pointer;
        if (view.Amount.IsOpen) ui.Pointer = null;
        ui.SetOverlay(new Vector2(0f, view.Transition.SlideY), view.Transition.Alpha);
        ui.OrbTable.Draw(view, time);
        ui.ClearOverlay();
        ui.Pointer = pointer;
        if (view.Amount.IsOpen) ui.AmountMenu.Draw(view.Amount, time, 0f);
    }

    internal void RenderUI(IWindow window, Inventory inventory, InventoryView view, float time,
        int fps, bool showProfiler, Camera? camera = null, bool showCoordinates = true,
        PauseMenuView? menu = null, SettingsMenuView? settings = null,
        int health = PlayerHealth.MaxHealth, float airShare = 1f, float manaShare = 1f, float damageFlash = 0f, HotbarNameFade? hotbarName = null,
        HotbarPickupPop? hotbarPops = null, double lightingTime = 0.0, HudToast? toast = null, PickupFeed? pickupFeed = null,
        CrosshairState crosshair = default, LookLabelState? lookAt = null, string? staffSlot = null,
        uint effectMask = 0, CircleScreenView? circle = null, int maxHealth = PlayerHealth.MaxHealth,
        ChestView? chest = null, WaystoneView? waystone = null, BossBarState? boss = null, ForgeView? forge = null,
        MapFrame? map = null, SideConfigView? sideConfig = null, BaitMenuView? baitMenu = null,
        FishingBarState? fishingBar = null, string[]? debugInfo = null, ClimateExposure? climate = null, SignView? sign = null,
        ChestFilterView? chestFilter = null, DungeonStrip? dungeon = null, OrbTableView? orbTable = null,
        CompassPanelView? compassPanel = null, StationToolsView? stationTools = null, SiteSign? siteSign = null)
    {
        // Any panel (the [E] inventory, the circle screen, the waystone screen, the anvil's recipe list or the map
        // screen) hides the crosshair and the status row.
        var mapUp = map?.Screen.IsOpen == true;
        var panelUp = view.IsOpen || circle?.IsOpen == true || waystone?.IsOpen == true || forge?.IsOpen == true
                      || sideConfig?.IsOpen == true || baitMenu?.IsOpen == true || sign?.IsOpen == true
                      || chestFilter?.IsOpen == true || orbTable?.IsOpen == true || compassPanel?.IsOpen == true
                      || stationTools?.IsOpen == true || mapUp;
        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize, UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));

        // Cheap underwater wash over the whole view: the world fog alone leaves nearby
        // geometry untinted, and this is what sells "the camera is in the water"
        if (Lighting.UnderwaterT > 0.001f)
        {
            var wet = MathUtils.SmoothStep(Lighting.UnderwaterT);
            var tint = Lighting.EyeInMurk ? Lighting.MurkColor : FrameLighting.UnderwaterFogColor;
            var alpha = (Lighting.EyeInMurk ? 0.35f : 0.18f) * wet;
            _owner.Ui.DrawRect(_owner.Ui.ScreenCenter, _owner.Ui.ScreenSize,
                Rgba.FromFloat(tint.X, tint.Y, tint.Z, alpha));
        }

        // The hit flash and the low-health pulse share the vignette's one full-screen pass
        var lowHealth = LowHealthVignette.Intensity((float)health / maxHealth, time,
            dead: health <= 0, creative: camera?.IsCreative == true);
        // ...and so do the damage direction arc toward the last blow (DamageDirection) and the
        // droplets streaking down after the eye surfaced (SurfacingDroplets)
        var hitArc = camera?.DamageArcStrength ?? 0f;
        var droplets = camera?.Droplets.Intensity ?? 0f;
        // ...and so does the climate's heat haze, growing with its gauge (none while dead)
        var heat = health > 0 ? ClimateTint.Heat(climate?.Heat ?? 0f) : 0f;
        if (damageFlash > 0.001f || lowHealth > 0.001f || hitArc > 0.001f || droplets > 0.001f || heat > 0.001f)
            _owner.Vignette?.Render(window.FramebufferSize, damageFlash, lowHealth, time, hitArc,
                camera?.DamageArcScreenDirection ?? Vector2.Zero,
                droplets, camera?.Droplets.Seconds ?? 0f, camera?.Droplets.Seed ?? 0, heat);

        // The frost crystals are their own pass over it (they melt away after a death rather than vanish)
        var frameSeconds = _frostTime is { } last ? Math.Clamp(time - last, 0f, 0.25f) : 0f;
        _frostTime = time;
        _frost.Update(frameSeconds, health > 0 ? climate?.Cold ?? 0f : 0f, climate?.ColdHits ?? 0,
            health > 0 && FrostVignette.IsFrostburned(effectMask));
        _owner.Ui.Frost.Render(window.Size, _frost);

        // The compass and the clock stack at the top center; the look-at label rides below them
        var hasCompass = camera != null && HasCompassEquipped(inventory);
        var hasClock = camera != null && HasClockEquipped(inventory);
        if (!panelUp && (menu == null || !menu.IsOpen))
        {
            _owner.Ui.Hud.DrawCrosshair(crosshair.ThrowCharge, crosshair.Progress, crosshair.HitMarker);
            // The boss bar takes the spot under the strip, pushing the look-at label below it
            var labelTop = TopStripRenderer.LookLabelTop(hasCompass, hasClock, showCoordinates);
            if (boss is { } bar)
            {
                _owner.Ui.Hud.DrawBossBar(bar, labelTop);
                labelTop += HudRenderer.BossBarBlockHeight + BossBarLabelGap;
            }
            // The look-at label (its debug lines ride the profiler overlay, i.e. X); a building site has its own sign
            if (siteSign != null)
                _owner.Ui.SiteSign.Draw(siteSign, time);
            else if (lookAt is { } label)
                _owner.Ui.TopStrip.DrawLookLabel(label, time, showProfiler, labelTop);
            // A fish on the line: the reel minigame's bar under the crosshair
            if (fishingBar is { } reel)
                _owner.Ui.FishingBar.Draw(reel);
        }
        if (hasCompass)
            _owner.Ui.TopStrip.DrawCompass(camera!.Yaw, camera.Position, map?.Pins ?? [], showCoordinates);
        if (hasClock)
            _owner.Ui.TopStrip.DrawClock(Clock.DayNumber(lightingTime), Clock.Readout(lightingTime),
                TopStripRenderer.ClockTop(hasCompass, showCoordinates));
        // The minimap stands down while the map screen covers it
        if (map is { } minimap)
        {
            _owner.Ui.Map.Sync(minimap.Tracker);
            if (!mapUp)
                _owner.Ui.Map.DrawMinimap(minimap.Tracker, minimap.Pins, minimap.Focus, GameSettings.MinimapRound);
        }
        _owner.Ui.Hud.BeginBars(time);
        // The profiler's table sits under the FPS line, so it keeps the line even with the setting off
        if (GameSettings.ShowFps || showProfiler)
            _owner.Ui.Hud.DrawFps(fps);
        if (showProfiler)
        {
            var below = _owner.Ui.Hud.DrawProfiler(FrameProfiler.Lines);
            if (debugInfo != null)
                _owner.Ui.Hud.DrawDebugInfo(debugInfo, below);
        }
        // The profiler's table takes the dungeon strip's corner
        if (dungeon != null && camera != null && !showProfiler && !panelUp)
            _owner.Ui.DungeonStrip.Draw(dungeon, camera.GetViewMatrix() * camera.GetProjectionMatrix());
        var heading = camera != null ? Compass.HeadingFromYaw(camera.Yaw) : 0f;
        _owner.Ui.Hud.DrawHotbar(inventory, heading, time, hotbarPops);
        if (hotbarPops != null && camera != null)
            _owner.Ui.Hud.DrawFlyingPickups(hotbarPops.Flying, camera.GetViewMatrix() * camera.GetProjectionMatrix(),
                heading, time);
        // The day/first-pickup/full-inventory toast rides above the item-name row
        if (toast is { Alpha: > 0f, Text.Length: > 0 })
            _owner.Ui.Hud.DrawToast(toast.Text, toast.Alpha);
        if (pickupFeed is { Count: > 0 })
            _owner.Ui.Hud.DrawPickupFeed(pickupFeed, heading, time);
        // The vitals stay up under a panel or the pause menu, so health and mana can be read while one is open
        if (camera?.IsCreative != true)
            _owner.Ui.Hud.DrawHearts(health, maxHealth);
        _owner.Ui.Hud.DrawAir(airShare, health);
        _owner.Ui.Hud.DrawMana(manaShare, health, camera?.IsCreative == true);
        if (camera?.Stamina is { } stamina)
            _owner.Ui.Hud.DrawStamina(stamina.Fraction, stamina.IsExhausted, health, camera.IsCreative);
        // The mount's own card while riding, in the hotbar's band left of the offhand (the passenger sees it too)
        if (health > 0 && MountVitals.Of(camera?.Ride?.Mount) is { } mount)
            _owner.Ui.MountCard.Draw(mount, time);
        else
            _owner.Ui.MountCard.Reset();
        _owner.Ui.Hud.DrawEffects(effectMask, health);
        if (climate != null && camera?.IsCreative != true)
            _owner.Ui.ClimateGauge.Draw(climate, health, time);
        if (!panelUp && (menu == null || !menu.IsOpen))
        {
            if (staffSlot != null)
                _owner.Ui.Hud.DrawStaffSlot(staffSlot);
            if (hotbarName != null)
                _owner.Ui.Hud.DrawHotbarName(hotbarName.Name, hotbarName.Alpha);
        }
        view.Transition.Step(view.IsOpen, time);
        view.StepScrolls(time);
        view.Steps.Refresh(inventory, time);
        var stepsUp = view.IsOpen && view.Steps.Plan != null;
        // The buttons of the panel and the chest card behind the "how many?" popup stay unlit; its own take the pointer
        var amountUp = view.IsOpen && view.Amount.IsOpen;
        var uiPointer = _owner.Ui.Pointer;
        if (amountUp || stepsUp && uiPointer is { } over
            && new RecipeStepsLayout(_owner.Ui.ScreenSize, view.Steps.Plan!.Rows.Count).Panel.Contains(over))
            _owner.Ui.Pointer = null;
        if (view.IsOpen || view.Transition.Visible)
        {
            _owner.Ui.SetOverlay(new Vector2(0f, view.Transition.SlideY), view.Transition.Alpha);
            _owner.Ui.Panel.DrawInventoryPanel(inventory, view, time, heading, camera?.IsCreative == true && chest?.LanternInstance == null,
                chest is { IsOpen: true });
            _owner.Ui.ClearOverlay();
        }
        _owner.Ui.Pointer = amountUp ? null : uiPointer;
        if (stepsUp) _owner.Ui.RecipeSteps.Draw(view.Steps, time, heading);
        if (chest != null)
        {
            chest.Transition.Step(chest.IsOpen, time);
            if (chest.IsOpen || chest.Transition.Visible)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, chest.Transition.SlideY), chest.Transition.Alpha);
                _owner.Ui.ChestCard.Draw(chest, view.Focus == InventoryFocus.ChestSearch, time, heading);
                _owner.Ui.ClearOverlay();
            }
        }
        // A row dragged toward a slot rides the pointer over the panel, the chest card and the hotbar
        var liftedPointer = view.IsOpen && view.Drag is { Lifted: true } ? view.HoverCanvas : null;
        view.Trail.Advance(time, liftedPointer);
        _owner.Ui.Panel.DrawDragTrail(view.Trail);
        if (view.Drag is { Lifted: true } drag && liftedPointer is { } pointer)
            _owner.Ui.Panel.DrawDraggedRow(drag.Id, pointer, heading, time);
        // The "how many?" popup rides over the panel, the chest card and the hotbar
        if (amountUp)
        {
            _owner.Ui.Pointer = uiPointer;
            _owner.Ui.AmountMenu.Draw(view.Amount, time, heading);
        }
        if (circle != null)
        {
            circle.Transition.Step(circle.IsOpen, time);
            if (circle.IsOpen || circle.Transition.Visible)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, circle.Transition.SlideY), circle.Transition.Alpha);
                _owner.Ui.CircleScreen.Draw(circle, inventory, time);
                _owner.Ui.ClearOverlay();
            }
        }
        if (waystone != null)
        {
            waystone.Transition.Step(waystone.IsOpen, time);
            if (waystone.IsOpen)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, waystone.Transition.SlideY), waystone.Transition.Alpha);
                _owner.Ui.Waystone.Draw(waystone, time);
                _owner.Ui.ClearOverlay();
            }
        }
        if (forge != null)
        {
            forge.Transition.Step(forge.IsOpen, time);
            if (forge.IsOpen)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, forge.Transition.SlideY), forge.Transition.Alpha);
                _owner.Ui.Forge.Draw(forge, time, camera != null ? Compass.HeadingFromYaw(camera.Yaw) : 0f);
                _owner.Ui.ClearOverlay();
            }
        }
        if (baitMenu != null)
        {
            baitMenu.Transition.Step(baitMenu.IsOpen, time);
            if (baitMenu.IsOpen)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, baitMenu.Transition.SlideY), baitMenu.Transition.Alpha);
                _owner.Ui.BaitMenu.Draw(baitMenu, time, camera != null ? Compass.HeadingFromYaw(camera.Yaw) : 0f);
                _owner.Ui.ClearOverlay();
            }
        }
        if (sideConfig != null)
        {
            sideConfig.Transition.Step(sideConfig.IsOpen, time);
            if (sideConfig.IsOpen)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, sideConfig.Transition.SlideY), sideConfig.Transition.Alpha);
                if (sideConfig.Machine is { } machine) _owner.Ui.MachineScreen.Draw(machine, time);
                else _owner.Ui.SideConfig.Draw(sideConfig);
                _owner.Ui.ClearOverlay();
            }
        }
        if (orbTable != null)
        {
            orbTable.Transition.Step(orbTable.IsOpen, time);
            if (orbTable.IsOpen) DrawOrbTable(orbTable, time);
        }
        if (stationTools != null)
        {
            stationTools.Transition.Step(stationTools.IsOpen, time);
            if (stationTools.IsOpen)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, stationTools.Transition.SlideY), stationTools.Transition.Alpha);
                _owner.Ui.StationTools.Draw(stationTools, time);
                _owner.Ui.ClearOverlay();
            }
        }
        if (sign != null)
        {
            sign.Transition.Step(sign.IsOpen, time);
            if (sign.IsOpen)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, sign.Transition.SlideY), sign.Transition.Alpha);
                _owner.Ui.Sign.Draw(sign, time);
                _owner.Ui.ClearOverlay();
            }
        }
        if (chestFilter != null)
        {
            chestFilter.Transition.Step(chestFilter.IsOpen, time);
            if (chestFilter.IsOpen)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, chestFilter.Transition.SlideY), chestFilter.Transition.Alpha);
                _owner.Ui.ChestFilter.Draw(chestFilter, time);
                _owner.Ui.ClearOverlay();
            }
        }
        if (compassPanel != null)
        {
            compassPanel.Transition.Step(compassPanel.IsOpen, time);
            if (compassPanel.IsOpen)
            {
                _owner.Ui.SetOverlay(new Vector2(0f, compassPanel.Transition.SlideY), compassPanel.Transition.Alpha);
                _owner.Ui.CompassPanel.Draw(compassPanel);
                _owner.Ui.ClearOverlay();
            }
        }
        if (map is { Screen: var screen } frame)
        {
            screen.Transition.Step(screen.IsOpen, time);
            if (screen.IsOpen || screen.Transition.Visible)
            {
                _owner.Ui.SetOverlay(Vector2.Zero, screen.Transition.Alpha);
                _owner.Ui.Map.DrawScreen(screen, frame.Tracker, frame.Pins,
                    camera?.IsCreative == true || (camera != null && HasCompassEquipped(inventory)), time);
                _owner.Ui.ClearOverlay();
            }
        }
        if (menu != null && settings != null)
            _owner.Ui.Menu.DrawPauseMenu(menu, settings);
        _owner.Ui.End();
        // The font and the item icons take unit 0, and this pass sits across the frame boundary.
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// The Codex Arcana's pass over the HUD: it makes the ink sketch the held book asked for (<see cref="IconCapture"/>),
    /// and with <paramref name="drawHud"/> draws the "aspect learned" card, the "spell discovered" flourish, the prompt under the crosshair
    /// (<paramref name="showPrompt"/>: no screen is up) and the open menu, which knows the structure outlined in the world
    /// (<paramref name="ghost"/>).
    /// </summary>
    internal void RenderBook(IWindow window, BookScans scans, BookMenuView menu, Inventory inventory, MultiblockGhost ghost, bool drawHud,
        bool showPrompt, double time, SpellDiscoveries discoveries)
    {
        var sketches = _owner.Players.BookPages.Sketches;
        var wanted = sketches.TryTakeRequest(out var target);
        if (!wanted && (!drawHud || (!menu.IsOpen && scans.Learned.Current == null && scans.Hold.Candidate == null
                                     && discoveries.Current == null))) return;
        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize,
            UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));
        if (wanted)
        {
            var sketch = InkSketch.From(_owner.Ui.Icons.Capture(target));
            sketches.Store(target.Thing, sketch.Texels > 0 ? sketch : null);
        }
        if (drawHud)
        {
            if (showPrompt && !menu.IsOpen) _owner.Ui.BookHud.DrawPrompt(scans.Hold);
            if (menu.IsOpen) _owner.Ui.BookMenu.Draw(menu, inventory, ghost, (float)time);
            _owner.Ui.BookHud.DrawLearned(scans.Learned);
            _owner.Ui.Discovery.Draw(discoveries, inventory.Arcana, (float)time);
        }
        _owner.Ui.End();
        Units.InvalidateTextureUnits();
    }

    /// <summary>Draws the chat HUD (the log and, while open, the input line) in its own UI pass over the world.</summary>
    internal void RenderChat(IWindow window, ChatView chat, double time)
    {
        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize,
            UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));
        _owner.Ui.Chat.DrawChat(chat, (float)time);
        _owner.Ui.End();
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// Draws the quest book (see <see cref="QuestBookRenderer"/>) over the world and the HUD while it is open or
    /// fading out, then the quest-complete toast card, in their own UI pass. <paramref name="time"/> is the window
    /// clock, so the fade runs while paused. <paramref name="showTracker"/> adds the equipped quest's requirements under the minimap.
    /// </summary>
    internal void RenderQuests(IWindow window, QuestBookView view, QuestLog log, QuestToastQueue toasts, QuestViewData data,
        bool showTracker, double time)
    {
        view.Transition.Step(view.IsOpen, (float)time);
        if (!view.Transition.Visible && toasts.Current == null && !showTracker) return;
        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize,
            UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));
        if (showTracker) _owner.Ui.Quests.DrawTracker(log, data, (float)time);
        if (view.Transition.Visible)
        {
            _owner.Ui.SetOverlay(Vector2.Zero, view.Transition.Alpha);
            _owner.Ui.Quests.Draw(view, log, (float)time);
            _owner.Ui.ClearOverlay();
        }
        _owner.Ui.Quests.DrawToast(toasts, view.IsOpen && view.Selected != null, (float)time);
        _owner.Ui.End();
        Units.InvalidateTextureUnits();
    }

    /// <summary>Draws the death screen (see <see cref="Menus.MenuRenderer.DrawDeathScreen"/>) in its own UI pass over the world and the HUD.</summary>
    internal void RenderDeathScreen(IWindow window, string? deathLine)
    {
        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize,
            UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));
        _owner.Ui.Menu.DrawDeathScreen(deathLine);
        _owner.Ui.End();
        Units.InvalidateTextureUnits();
    }

    /// <summary>The black bars over and under a scene's picture and the black it cuts through; nothing without a
    /// scene.</summary>
    internal void RenderSceneBars(IWindow window, SceneCamera scene)
    {
        if (!scene.IsActive) return;
        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize,
            UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));
        var screen = _owner.Ui.ScreenSize;
        if (scene.IsViewing)
        {
            var bar = new Vector2(screen.X, screen.Y * SceneConfig.BarShare);
            _owner.Ui.DrawRect(new Vector2(screen.X * 0.5f, bar.Y * 0.5f), bar, Rgba.Gray(0f));
            _owner.Ui.DrawRect(new Vector2(screen.X * 0.5f, screen.Y - bar.Y * 0.5f), bar, Rgba.Gray(0f));
        }
        if (scene.Black > 0f) _owner.Ui.DrawRect(_owner.Ui.ScreenCenter, screen, Rgba.Gray(0f, scene.Black));
        _owner.Ui.End();
        Units.InvalidateTextureUnits();
    }

    /// <summary>Draws one hover tooltip (see <see cref="HudRenderer.DrawTooltip"/>), or nothing when
    /// the cursor hovers nothing. <paramref name="time"/> is the world's lighting clock, the one the
    /// rows' icons and chrome animate on.</summary>
    internal void RenderTooltip(IWindow window, HoverTooltip? tooltip, float time)
    {
        if (tooltip is not { Lines.Count: > 0 } hover) return;
        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize,
            UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));
        // The anchor is the pointer in window pixels; the box is laid out and drawn in canvas units
        _owner.Ui.Hud.DrawTooltip(_owner.Ui.ToCanvas(hover.Anchor), hover.Lines, hover.Colors, hover.Rarity, time, hover.BarFraction, hover.Beside);
        _owner.Ui.End();
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// Draws the Tab player list (see <see cref="HudRenderer.DrawPlayerList"/>) over the HUD while
    /// the key is held: the local player first, then every other player on the server.
    /// </summary>
    internal void RenderPlayerList(IWindow window, IReadOnlyList<string> names)
    {
        if (names.Count == 0) return;
        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize,
            UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));
        _owner.Ui.Hud.DrawPlayerList(names);
        _owner.Ui.End();
        Units.InvalidateTextureUnits();
    }

    // Clear color of a menu frame; the menu and loading backdrops cover it anyway.
    private static readonly Vector4 MenuClearColor = new(0.06f, 0.07f, 0.09f, 1f);

    /// <summary>
    /// A whole frame with no world: the main menu (<paramref name="menu"/>) or, when
    /// <paramref name="loading"/> is set, the opaque loading / saving screen. Nothing HDR runs -
    /// no <c>RenderManager.BeginFrame</c>, <c>FrameLighting.SetLighting</c>,
    /// <c>TerrainPasses.CullWater</c> or <c>ScreenPasses.RenderPostProcess</c>, and no GPU timer
    /// bracket - and <see cref="RenderManager.LightSource"/> may be null. The default
    /// framebuffer is cleared and written directly, in display space like the HUD. Render thread only.
    /// </summary>
    internal void RenderMenuFrame(IWindow window, MainMenuView? menu, SettingsMenuView settings,
        LoadingScreenView? loading, double time, Vector2? pointerWindow)
    {
        Units.InvalidateTextureUnits();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        _gl.Viewport(Targets.OutputSize);
        _gl.ClearColor(MenuClearColor.X, MenuClearColor.Y, MenuClearColor.Z, MenuClearColor.W);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize,
            UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));
        // Menu buttons light up from the pointer, which the gameplay pass sets but this frame never reaches.
        _owner.Ui.Pointer = pointerWindow is { } p ? _owner.Ui.ToCanvas(p) : null;
        if (loading != null)
            _owner.Ui.LoadingScreen.DrawLoadingScreen(loading, time);
        else if (menu != null)
            _owner.Ui.Menu.DrawMainMenu(menu, settings, (float)time);
        _owner.Ui.End();
        // The font takes unit 0, and this pass sits across the frame boundary.
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// The loading screen over the first playing frames: still covering the frame, then vanishing tile by tile over
    /// whatever the frame already holds (<see cref="LoadingMosaic"/>). Program calls it after
    /// <c>WorldRenderer.RenderUI</c>, where framebuffer 0 is already bound. Render thread only.
    /// </summary>
    internal void RenderLoadingOverlay(IWindow window, LoadingScreenView loading, double time)
    {
        var windowSize = new Vector2(window.Size.X, window.Size.Y);
        _owner.Ui.Begin(window.Size, window.FramebufferSize,
            UiCanvas.EffectiveScale(GameSettings.RequestedGuiScale, windowSize, UiCanvas.ReferenceSize));
        _owner.Ui.LoadingScreen.DrawOverWorld(loading, time);
        _owner.Ui.End();
        Units.InvalidateTextureUnits();
    }

    // The compass item id, resolved once: null when no item named "compass" is registered,
    // in which case the HUD compass never shows rather than throwing every frame.
    private ushort? _compassId;
    private bool _compassResolved;

    private bool HasCompassEquipped(Inventory inventory)
    {
        if (!_compassResolved)
        {
            _compassResolved = true;
            try
            {
                _compassId = ContentRegistry.RequireItem("compass").Id;
            }
            catch (InvalidOperationException)
            {
                _compassId = null;
            }
        }
        return _compassId.HasValue && inventory.ContainsInHotbar(_compassId.Value);
    }

    // The clock item id, resolved once like the compass's
    private ushort? _clockId;
    private bool _clockResolved;

    private bool HasClockEquipped(Inventory inventory)
    {
        if (!_clockResolved)
        {
            _clockResolved = true;
            try
            {
                _clockId = ContentRegistry.RequireItem("clock").Id;
            }
            catch (InvalidOperationException)
            {
                _clockId = null;
            }
        }
        return _clockId.HasValue && inventory.ContainsInHotbar(_clockId.Value);
    }
}
