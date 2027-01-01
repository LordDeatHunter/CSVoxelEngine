using System;
using System.Runtime;
using Silk.NET.Input;
using Silk.NET.Maths;
using VoxelEngine.Effects.Sky;
using VoxelEngine.App;
using VoxelEngine.Audio;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Effects.Tower;
using VoxelEngine.Interaction;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Player;
using VoxelEngine.Rendering;
using VoxelEngine.Saves;
using VoxelEngine.Settings;
using VoxelEngine.Startup;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Circle;
using VoxelEngine.UI.Waystone;
using VoxelEngine.VisualTest;
using VoxelEngine.WorldGen;

namespace VoxelEngine;

/// <summary>
/// Entry point and window wiring. The game boots to the main menu (<see cref="MainMenuController"/>)
/// unless a dev override is set (<see cref="LaunchMode.BypassesMenu"/>), in which case it builds a
/// storeless <see cref="World"/> straight away exactly as before. PLAY/CREATE and the pause menu's
/// third button, SAVE &amp; QUIT, are deferred one frame: the click only records the work, the next
/// render presents the loading or saving screen, and the update after that runs the blocking call.
/// </summary>
public static class Program
{
    /// <summary>Blocking work recorded by a click and run on the update after its screen was presented.</summary>
    private enum PendingWork { None, OpenWorld, SaveAndQuit, Connect, Host }

    private static WindowManager windowManager;
    private static InputManager inputManager;
    private static RenderManager renderManager;
    private static WorldAmbience? ambience;
    private static SfxManager? sfx;

    /// <summary>Plays an interface sound (a button click, the panel opening) centered; silent without an audio device.</summary>
    internal static void PlayUi(string? group)
    {
        if (group != null) sfx?.PlayUi(group);
    }
    private static AppScreen screen;
    private static World? world;
    private static WorldStore worldStore = null!;
    private static ServerStore serverStore = null!;
    private static MainMenuController menu = null!;
    private static readonly LoadingScreenView loadingView = new();
    private static LoadingCover loadingCover = null!;
    // The saved world being played; null on the menu and for a storeless dev-override world
    private static WorldInfo? currentWorld;
    private static PendingWork pending;
    private static WorldInfo? pendingWorld;
    private static bool pendingWorldIsNew;
    // Set only by OnRender once the announcing frame of the pending work was drawn, so that
    // frame can never be skipped; the blocking call then runs on the next update.
    private static bool pendingFramePresented;
    // Set by the settings page's RESTART: the game starts again once this process has closed its window
    private static bool restartRequested;
    private static VisualDirector? visualDirector;
    // The scenario's menu op; null outside a scenario run
    private static ScenarioMenus? scenarioMenus;
    private static readonly BackdropCapture backdropCapture = new();
    private static bool visualScriptFailed;
    // A "hosted" scenario, until its client is in the world and it can start
    private static VisualScenario? waitingScenario;
    private static ConnectTarget pendingConnect;
    private static HostTarget pendingHost;
    private static HostSession hosting = null!;
    private static readonly InventoryView inventoryView = new();
    private static readonly CircleScreenView circleScreenView = new();
    private static readonly WaystoneView waystoneView = new();
    private static readonly ChatView chatView = new();
    private static readonly PauseMenuView pauseMenuView = new();
    private static readonly SettingsMenuView settingsMenuView = new();
    private static DevDiagnostics diagnostics = null!;
    private static ClientSession session = null!;
    private static InventoryPanelInput panelInput = null!;
    private static ArcanaInput arcanaInput = null!;
    private static WaystoneInput waystoneInput = null!;
    private static ChatInput chatInput = null!;
    private static MenuInput menuInput = null!;
    private static GameplayInput gameplay = null!;
    private static InputEvents inputEvents = null!;
    private static LookDirector looks = null!;
    private static FieldPointer fieldPointer = null!;

    // LaunchMode.ScriptVariable (VOXEL_SCRIPT) names a scenario JSON to run a scripted visual test
    // instead of playing: teleport/walk/mine/screenshot steps drive the real update functions, then
    // the window closes. A bad path or bad script fails fast instead of trapping anyone.

    // VOXEL_TIME: seeds World.TimeOffset once after construction, so a screenshot can be taken at
    // any point of the day without waiting for the sun to get there. The World owns the lighting
    // clock from then on (World.LightingTime), and a restored world overrides this offset. A world
    // opened from the menu is rebased by the window clock at construction, so it starts at the
    // same time of day however long the menu was open: a bit past dawn unless VOXEL_TIME names one.
    private static double? timeOffset;

    // Whether the settings file held the graphics options; a first start without them takes the recommended preset
    private static bool graphicsSaved;

    /// <summary>The live world, null on the menu and while connecting. Read live by the
    /// components; only the client session sets it (it builds and drops the client world).</summary>
    internal static World? ActiveWorld
    {
        get => world;
        set => world = value;
    }

    /// <summary>The saved world being played; null on the menu, for a storeless dev-override world and for a client world.</summary>
    internal static WorldInfo? CurrentWorld => currentWorld;

    /// <summary>What the window is showing, read live by the input components.</summary>
    internal static AppScreen Screen => screen;

    public static void Main()
    {
        // PERF_TODO item 10: keep full blocking Gen2s off the frame path. SustainedLowLatency
        // defers them in favor of background collections; the startup line already logs the
        // effective latency mode via DevDiagnostics.PrintBuildDiagnostics, so a perf capture records it.
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;

        StartupContent.Begin("assets");
        GameSettings.ResetToDefaults();
        graphicsSaved = GameSettings.Load();
        GameSettings.EnsurePlayerName();
        chatView.LocalName = GameSettings.PlayerName;
        windowManager = new WindowManager();

        windowManager.Window.Load += OnLoad;
        windowManager.Window.Update += OnUpdate;
        windowManager.Window.Render += OnRender;
        windowManager.Window.Render += _ => renderManager.Present();
        windowManager.Window.Closing += OnClosing;
        windowManager.Window.FramebufferResize += OnFramebufferResize;

        windowManager.Run();
        if (restartRequested) Relaunch.Start();
    }

    private static void OnLoad()
    {
        DevDiagnostics.PrintBuildDiagnostics();
        timeOffset = DevDiagnostics.ReadTimeOffset();

        inputManager = new InputManager(windowManager.Window);
        // Before the renderer, which waits for the content: the clips need none of it
        sfx = new SfxManager();
        renderManager = new RenderManager(windowManager.Window);
        FellWarmUp.Start();
        RecommendedGraphics.Startup(renderManager.Hardware, graphicsSaved);
        DevDiagnostics.ApplyGraphicsOverride();
        StartupFiles.Clear();
        worldStore = new WorldStore(WorldStore.DefaultRoot);
        serverStore = new ServerStore(ServerStore.DefaultPath);
        menu = new MainMenuController(worldStore, serverStore, Random.Shared.Next, () => GameSettings.PlayerName, name =>
        {
            GameSettings.PlayerName = name;
            GameSettings.Save();
            chatView.LocalName = name;
        }, () => GameSettings.Look, look =>
        {
            GameSettings.Look = look;
            GameSettings.Save();
        });
        HostSession.RestoreChoices(menu.View);
        hosting = new HostSession(pauseMenuView);

        // The app's components, built once; they read the live world and screen through Program
        diagnostics = new DevDiagnostics();
        loadingCover = new LoadingCover(loadingView, renderManager);
        session = new ClientSession(windowManager, inputManager, renderManager, sfx, loadingView, chatView, diagnostics);
        panelInput = new InventoryPanelInput(inputManager, renderManager, inventoryView, pauseMenuView, session);
        arcanaInput = new ArcanaInput(inputManager, renderManager, circleScreenView, session);
        waystoneInput = new WaystoneInput(inputManager, renderManager, waystoneView, session);
        chatInput = new ChatInput(chatView, session, inputManager);
        menuInput = new MenuInput(windowManager, inputManager, renderManager, menu, pauseMenuView, settingsMenuView, panelInput, inventoryView, arcanaInput, waystoneInput);
        gameplay = new GameplayInput(inputManager, renderManager, inventoryView, chatView, pauseMenuView, panelInput, arcanaInput, waystoneInput, menuInput, session, diagnostics);
        fieldPointer = new FieldPointer(inputManager, renderManager, menu, chatView, inventoryView, pauseMenuView, waystoneView, gameplay.Sign.View, gameplay.ChestFilter.View, gameplay.Map.View, gameplay.Book.Menu, new TextFieldKeys(inputManager));
        inputEvents = new InputEvents(inputManager, renderManager, menu, inventoryView, chatView, pauseMenuView, settingsMenuView, panelInput, arcanaInput, waystoneInput, menuInput, chatInput, gameplay, fieldPointer);

        // A dev override (VOXEL_SCRIPT/SPAWN/LOOK) starts a storeless Dynamic world directly;
        // S0 uses the same terrain recipe, and no override can reach a saved world.
        var bypassMenu = LaunchMode.BypassesMenu(Environment.GetEnvironmentVariable);
        var script = Environment.GetEnvironmentVariable(LaunchMode.ScriptVariable);
        looks = new LookDirector(remembers: !bypassMenu);
        // Parsed before the world is built, since a scenario's testWorld decides where its terrain comes from
        var scenario = bypassMenu ? VisualScenario.TryLoad(script) : null;
        visualScriptFailed = bypassMenu && !string.IsNullOrWhiteSpace(script) && scenario == null;
        if (bypassMenu && scenario is not { Hosted: true })
        {
            WorldSeed.Apply(LaunchMode.Seed(Environment.GetEnvironmentVariable), WorldGenProfile.Dynamic);
            var testWorld = scenario?.TestWorld is { } layout ? new TestWorldSource(layout) : null;
            var devWorld = new World(renderManager.gl, renderManager.OpaqueChunkGeometry,
                renderManager.TranslucentChunkGeometry, renderManager.LodGeometry,
                windowManager.Window, inputManager.InputContext, sfx,
                spawn: testWorld?.SpawnEye(Camera.EyeHeight),
                worldSource: testWorld);
            if (testWorld != null) devWorld.Populations.Caps.NaturalSpawns = testWorld.Layout.NaturalMobs;
            world = devWorld;
            devWorld.Clock.TimeOffset = timeOffset ?? 0.0;
            devWorld.Player.Rig = renderManager.Players.PlayerRig;
            // Entity draws sample their light from the live chunks from here on
            renderManager.LightSource = devWorld.GetChunkManager();
            screen = AppScreen.Playing;
        }

        inputManager.Mouse?.MouseUp += (_, button) => inputEvents.OnMouseUp(button);

        inputManager.Mouse?.MouseDown += (_, button) => inputEvents.OnMouseDown(button);

        inputManager.Mouse?.Scroll += (_, wheel) => inputEvents.OnScroll(wheel);

        // Menu text input: characters through KeyChar, the four control keys through KeyDown. Both
        // act only while the main menu is showing, and ESC for the menu lives here alone (the
        // polled ESC below is world-only), so one press never makes two transitions. While a world
        // plays, the same events feed the [E] panel's search field instead.
        if (inputManager.Keyboard is { } keyboard)
        {
            keyboard.KeyChar += (_, c) => inputEvents.OnKeyChar(c);
            keyboard.KeyDown += (_, key, _) => inputEvents.OnKeyDown(key);
        }

        ambience = new WorldAmbience();

        diagnostics.DebugEnabled = Environment.GetEnvironmentVariable(DevDiagnostics.DebugVariable)?.Trim() is "1" or "true";

        if (!bypassMenu)
        {
            ShowMenu();
            return;
        }

        if (scenario == null) return;
        if (scenario.Hosted)
        {
            waitingScenario = scenario;
            pendingHost = ScriptedHost.NewTarget();
            BeginPending(PendingWork.Host, AppScreen.Loading, LoadingScreenKind.Loading, scenario.Name, "Starting the server...");
            return;
        }
        StartScenario(scenario);
    }

    private static void StartScenario(VisualScenario scenario)
    {
        scenarioMenus = new ScenarioMenus(menuInput, menu, loadingView);
        visualDirector = new VisualDirector(scenario, world!, new ScenarioUi(panelInput, arcanaInput, waystoneInput, gameplay.Forge, chatInput, gameplay.QuestBook, gameplay.Map,
            gameplay.SideConfig, gameplay.OrbTable, gameplay.Fishing, gameplay.Book, gameplay.CompassPanel, gameplay.StationTools, scenarioMenus));
    }

    /// <summary>Shows the main menu's first page with a free cursor.</summary>
    private static void ShowMenu()
    {
        screen = AppScreen.Menu;
        menu.OpenMain();
        if (inputManager.Mouse != null)
            inputManager.Mouse.Cursor.CursorMode = CursorMode.Normal;
    }

    /// <summary>Acts on what a main-menu click or key asked for.</summary>
    internal static void HandleMenuAction(MainMenuAction action)
    {
        switch (action)
        {
            case MainMenuAction.Play:
                var request = menu.TakePlayRequest();
                if (request != null)
                    RequestOpenWorld(request, menu.PlayRequestIsNew);
                break;
            case MainMenuAction.Connect:
                var target = menu.TakeConnectRequest();
                if (target is { } connect)
                    RequestConnect(connect);
                break;
            case MainMenuAction.Host when menu.TakeHostRequest() is { } host:
                pendingHost = host;
                BeginPending(PendingWork.Host, AppScreen.Loading, LoadingScreenKind.Loading, host.World.Name, "Starting the server...",
                    host.World);
                break;
            case MainMenuAction.Exit:
                windowManager.Window.Close();
                break;
        }
    }

    /// <summary>
    /// Records a server to connect to and switches to the connecting screen; the connection starts
    /// on the update after that screen was presented, exactly like a world open.
    /// </summary>
    private static void RequestConnect(ConnectTarget target)
    {
        pendingConnect = target;
        BeginPending(PendingWork.Connect, AppScreen.Loading, LoadingScreenKind.Loading, target.Name, "Connecting...");
    }

    // Records blocking work and shows the screen that announces it; the work runs once that screen was presented
    private static void BeginPending(PendingWork work, AppScreen announcing, LoadingScreenKind kind, string title, string status,
        WorldInfo? pictured = null)
    {
        pending = work;
        pendingFramePresented = false;
        loadingView.Begin(kind, title, status, WorldBackdrop.Of(pictured, System.IO.File.Exists));
        screen = announcing;
    }

    /// <summary>A failed or lost connection: back to the server list, or to the host page when this game was hosting
    /// (which stops the server and saves its world), with <paramref name="notice"/> under the list.</summary>
    internal static void AbortConnect(string notice)
    {
        // A scenario that lost its server has nothing left to run: the window closes instead of sitting on the menu
        visualScriptFailed |= waitingScenario != null || visualDirector != null;
        loadingView.Finish();
        ShowSessionList(hosting.Stop());
        menu.ShowNotice(notice);
    }

    // The menu a multiplayer session returns to: the host page after hosting, else the server list
    private static void ShowSessionList(bool wasHosting)
    {
        ShowMenu();
        if (wasHosting) menu.OpenHost();
        else menu.OpenMultiplayer();
    }

    /// <summary>
    /// Records a world to open and switches to the loading screen; the world itself is built on
    /// the update after that screen was presented (<see cref="PerformPending"/>), so the click
    /// frame never carries the construction spike.
    /// </summary>
    private static void RequestOpenWorld(WorldInfo info, bool isNew)
    {
        pendingWorld = info;
        pendingWorldIsNew = isNew;
        BeginPending(PendingWork.OpenWorld, AppScreen.Loading, LoadingScreenKind.Loading, info.Name,
            isNew ? "Generating terrain..." : "Loading world...", info);
    }

    /// <summary>
    /// SAVE &amp; QUIT: shows the saving screen first; the blocking
    /// <see cref="World.SaveAndDispose"/> runs on the update after it was presented.
    /// </summary>
    internal static void RequestSaveAndQuit()
    {
        BeginPending(PendingWork.SaveAndQuit, AppScreen.Saving, LoadingScreenKind.Saving,
            currentWorld?.Name ?? hosting.Server?.WorldName ?? "", "Saving...", currentWorld);
    }

    /// <summary>RESTART: closes the game and starts it again, after a SAVE &amp; QUIT when a world is open.</summary>
    internal static void RequestRestart()
    {
        restartRequested = true;
        if (world != null) RequestSaveAndQuit();
        else windowManager.Window.Close();
    }

    /// <summary>Runs the blocking work a click recorded, once its announcing frame is on screen.</summary>
    private static void PerformPending()
    {
        var work = pending;
        pending = PendingWork.None;
        switch (work)
        {
            case PendingWork.OpenWorld:
                OpenPendingWorld();
                break;
            case PendingWork.SaveAndQuit:
                // A save that went wrong keeps the menu, and its notice, up instead of restarting over it
                restartRequested &= SaveAndQuit();
                if (restartRequested) windowManager.Window.Close();
                break;
            case PendingWork.Connect:
                session.BeginConnect(pendingConnect);
                break;
            case PendingWork.Host:
                // The host joins its own server over loopback, like any player
                if (hosting.TryStart(pendingHost, chatView.LocalName, out var error))
                    session.BeginConnect(hosting.Connection);
                else
                    AbortConnect(error);
                break;
        }
    }

    private static void OpenPendingWorld()
    {
        var info = pendingWorld;
        pendingWorld = null;
        if (info == null)
        {
            AbortOpen(null);
            return;
        }
        if (!info.TryGetTerrainProfile(out var profile, out var profileError))
        {
            AbortOpen(profileError);
            return;
        }
        // A world that never finished tearing down keeps the worldgen statics in use; Apply
        // would throw, so the worlds page stays locked for this process.
        if (WorldSeed.WorldIsLive)
        {
            AbortOpen(null);
            menu.LockWorlds(SeedLockedNotice);
            return;
        }

        World opened;
        try
        {
            WorldSeed.Apply(info.Seed, profile);
            var store = new ChunkSaveStore(info.Directory);
            opened = new World(renderManager.gl, renderManager.OpaqueChunkGeometry,
                renderManager.TranslucentChunkGeometry, renderManager.LodGeometry,
                windowManager.Window, inputManager.InputContext, sfx, store);
        }
        catch (Exception e)
        {
            Log.Warn($"Could not open world '{info.Name}': {e.Message}");
            world = null;
            AbortOpen("Could not open the world - see the console");
            return;
        }

        world = opened;
        // Set after construction so a new world starts at the same time of day however long the menu was
        // open; a saved clock still overrides it when loading finishes.
        opened.Clock.SetLightingTime(timeOffset ?? DayCycle.NewWorldTime);
        // A fresh camera only learns the aspect from a resize event, which may never come
        var fb = windowManager.Window.FramebufferSize;
        if (fb.Y > 0)
            opened.Camera.SetAspectRatio(fb.X / (float)fb.Y);
        opened.Player.Rig = renderManager.Players.PlayerRig;
        renderManager.LightSource = opened.GetChunkManager();
        currentWorld = info;
        worldStore.TryTouchLastPlayed(info);
        ResetWorldViews();
        // The screen stays Loading until the world reports IsLoaded. The Camera constructor
        // already captured the cursor and the World holds SuppressLook until the flip.
        Log.WriteLine($"Opened world '{info.Name}' (seed {info.Seed}, {(pendingWorldIsNew ? "new" : "saved")})");
    }

    /// <summary>A failed open: back to the worlds page, with <paramref name="notice"/> under the list.</summary>
    private static void AbortOpen(string? notice)
    {
        loadingView.Finish();
        ShowMenu();
        // OpenWorlds first: it clears any notice that is not a lock notice
        menu.OpenWorlds();
        if (notice != null)
            menu.ShowNotice(notice);
    }

    private const string SeedLockedNotice = "Last world did not close cleanly - restart to play";

    // Whether the world closed cleanly
    private static bool SaveAndQuit()
    {
        // A multiplayer client leaves the server and returns to the server list (a host also stops
        // its server, saving the world, and returns to the host page); a singleplayer world saves
        // and returns to the worlds page.
        var wasMultiplayer = session.Client != null;
        session.DisconnectNetwork();
        var w = world;
        var ok = true;
        if (w != null)
        {
            if (currentWorld != null)
                worldStore.TryTouchLastPlayed(currentWorld);
            ok = w.SaveAndDispose(renderManager);
        }
        world = null;
        currentWorld = null;
        var wasHosting = hosting.Stop();
        ResetWorldViews();
        loadingView.Finish();
        // The world's snapshot may be newer than the picture the menus hold of it
        renderManager.Ui.Menu.ForgetSnapshots();
        if (wasHosting || wasMultiplayer)
        {
            ShowSessionList(wasHosting);
            return true;
        }
        ShowMenu();
        menu.OpenWorlds();
        // The lock follows WorldSeed rather than the return value: a writer timeout also returns
        // false but frees the seed, and PLAY keeps working then.
        if (WorldSeed.WorldIsLive)
            menu.LockWorlds(SeedLockedNotice);
        else if (!ok)
            menu.ShowNotice("The last save may be incomplete - see the console");
        return ok && !WorldSeed.WorldIsLive;
    }

    /// <summary>
    /// Drops every per-world view state and input edge, so nothing held or open in one world fires
    /// into or shows up in the next.
    /// </summary>
    internal static void ResetWorldViews()
    {
        pauseMenuView.Page = PauseMenuPage.Closed;
        settingsMenuView.DragRow = null;
        settingsMenuView.Prompt = null;
        inventoryView.ResetForNewWorld();
        circleScreenView.Reset();
        waystoneView.ResetForNewWorld();
        chatView.Reset();
        gameplay.ResetEdges();
    }

    private static void OnUpdate(double deltaTime)
    {
        if (visualScriptFailed)
        {
            windowManager.Window.Close();
            return;
        }

        diagnostics.ApplyGraphicsArm();
        if (visualDirector != null)
        {
            hosting.Tick(deltaTime);
            if (!UpdateSession(deltaTime)) return;
            // Drive's world calls time themselves; wrapping it in the input shell would
            // count every world section twice (item 22), so only the shell is timed here.
            visualDirector.Drive(deltaTime);
            looks.Update(world!, gameplay.MidGesture);
            // A scenario's break page runs over the scripted world as a real load's does
            if (scenarioMenus?.ShownScreen == null)
                loadingCover.Advance(deltaTime);
            FrameProfiler.Begin(ProfileSection.ProgramUpdate);
            diagnostics.LogDebugLine(deltaTime, world, renderManager);
            if (visualDirector.IsDone)
                windowManager.Window.Close();
            FrameProfiler.End(ProfileSection.ProgramUpdate);
            return;
        }

        // A click recorded blocking work: wait for its announcing frame, then run it. Nothing
        // else runs meanwhile, so no input reaches a world that is about to open or close.
        if (pending != PendingWork.None)
        {
            if (pendingFramePresented)
                PerformPending();
            return;
        }

        fieldPointer.Update();
        inputEvents.Update(deltaTime);
        // A hosted server's frame comes first, so the host's client reads what it just sent
        hosting.Tick(deltaTime);

        switch (screen)
        {
            case AppScreen.Menu:
                FrameProfiler.Begin(ProfileSection.ProgramUpdate);
                menuInput.SyncWindowSettings();
                menuInput.TrackSettingsDrag();
                menuInput.Character.Update();
                looks.UpdateMenu();
                FrameProfiler.End(ProfileSection.ProgramUpdate);
                return;
            case AppScreen.Loading:
            {
                FrameProfiler.Begin(ProfileSection.ProgramUpdate);
                menuInput.SyncWindowSettings();
                FrameProfiler.End(ProfileSection.ProgramUpdate);
                // Connecting to a server: no world exists yet; the handshake builds it.
                if (world == null)
                {
                    session.UpdateConnecting((float)deltaTime);
                    return;
                }

                // The world streams on its own raised budgets; no key, mouse, pause menu or panel
                // reaches it, so Camera.SuppressLook stays the World's until its Playing flip. A joined
                // client's world streams from its server instead, standing still until its terrain is there.
                if (!UpdateSession(deltaTime)) return;
                var loading = world;
                loading.Update((float)deltaTime, session.Client == null ? inputManager.Keyboard : null);
                var ready = loading.IsLoaded && session.UpdateJoinGate(loading, deltaTime);
                loadingView.Update(MathF.Min(loading.Streaming.LoadProgress, session.JoinProgress), false, (float)deltaTime);
                if (ready)
                {
                    screen = AppScreen.Playing;
                    hosting.AnnounceOnce(chatView);
                    if (waitingScenario is { } scenario)
                    {
                        waitingScenario = null;
                        // A scripted visit leaves no explored map and no waypoints behind
                        loading.Persistence.CloseClientCache();
                        loadingView.Finish();
                        StartScenario(scenario);
                    }
                }
                FrameProfiler.Begin(ProfileSection.DebugLog);
                diagnostics.LogDebugLine(deltaTime, world, renderManager);
                FrameProfiler.End(ProfileSection.DebugLog);
                return;
            }
        }

        if (screen != AppScreen.Playing) return;
        if (!UpdateSession(deltaTime)) return;
        var w = world!;
        loadingCover.Advance(deltaTime);

        gameplay.Update(w, deltaTime);
        looks.Update(w, gameplay.MidGesture);

        FrameProfiler.Begin(ProfileSection.DebugLog);
        diagnostics.LogDebugLine(deltaTime, world, renderManager);
        FrameProfiler.End(ProfileSection.DebugLog);
    }

    // The server connection's frame, if any: sends our state and applies what it broadcast. False when the connection
    // is gone, and the world with it
    private static bool UpdateSession(double deltaTime)
    {
        switch (session.Client)
        {
            case { Status: NetworkStatus.Handshaken } connected:
                FrameProfiler.BeginWhole(ProfileSection.ClientNetwork);
                var kept = session.UpdateNetwork(connected, (float)deltaTime);
                FrameProfiler.EndWhole(ProfileSection.ClientNetwork);
                return kept;
            case { Status: NetworkStatus.Disconnected or NetworkStatus.Failed } lost:
                lost.Dispose();
                session.DisconnectToMenu("Lost connection to the server");
                return false;
            default:
                return true;
        }
    }

    private static void OnRender(double deltaTime)
    {
        renderManager.Ui.PointerDown = panelInput.PointerHeld();
        // Menu, loading and saving frames draw no world at all: one flat UI pass into the
        // default framebuffer, no HDR target and no GPU timer frame (so none is closed either).
        // Presenting this frame is what releases pending work to the next update.
        // A scenario's menu op shows a menu page or the loading screen in place of its world
        var scenarioScreen = scenarioMenus?.ShownScreen;
        if (screen != AppScreen.Playing || scenarioScreen != null)
        {
            var shown = scenarioScreen ?? screen;
            FrameProfiler.Begin(ProfileSection.RenderShell);
            renderManager.UiPasses.RenderMenuFrame(windowManager.Window,
                shown == AppScreen.Menu ? menu.View : null, settingsMenuView,
                shown == AppScreen.Menu ? null : loadingView, windowManager.Window.Time, panelInput.PointerWindow());
            if (scenarioScreen != null)
                gameplay.CaptureScreenshotIfDue(visualDirector, windowManager.Window.FramebufferSize);
            loadingCover.Release();
            ambience?.Silence(deltaTime);
            sfx?.ClearUnderwater();
            sfx?.Update((float)deltaTime);
            if (pending != PendingWork.None)
                pendingFramePresented = true;
            FrameProfiler.End(ProfileSection.RenderShell);
            FrameProfiler.EndFrame();
            return;
        }

        var world = Program.world!;

        // Prepares this frame's GPU timers and latches the timing gate before any draw: no query is
        // opened here (each pass brackets its own), and the header's gpu figure is the sum of the
        // per-pass averages. DevDiagnostics.DebugEnabled is the live X-overlay state and this is the render thread,
        // so the gate reads it directly.
        FrameProfiler.Begin(ProfileSection.RenderShell);
        renderManager.GpuTimer.BeginGpuFrame(diagnostics.DebugEnabled);
        FrameProfiler.End(ProfileSection.RenderShell);

        FrameProfiler.Begin(ProfileSection.Lighting);
        using (TraceRecorder.Zone("light.fence"))
            renderManager.WaitForFrameSlot();
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.Lighting);
        using (TraceRecorder.Zone("light.set"))
            renderManager.Lighting.SetLighting(world.Clock.LightingTime, world.Camera, world.Explosions,
                world.Camera.IsEyeInWater, world.Camera.EyeFluid, world.FireCells, eyeCaveBiome: world.LocalPlayer.EyeCaveBiome,
                eyeCaveGlow: world.LocalPlayer.EyeCaveGlow,
                eyeSurfaceBiome: world.LocalPlayer.EyeSurfaceBiome, weather: world.WeatherNow);
        using (TraceRecorder.Zone("light.audio"))
        {
            ambience?.Update(renderManager.Lighting, deltaTime, world);
            // A scene is heard from where it is seen
            if (world.Camera.Scene is { IsViewing: true } scene) sfx?.SetListener(scene.Eye, scene.Direction);
            else sfx?.SetListener(world.Camera.Position, world.Camera.Forward);
            sfx?.SetUnderwater(world.Camera.IsEyeInWater, (float)deltaTime);
            sfx?.Update((float)deltaTime);
        }

        using (TraceRecorder.Zone("light.ripples"))
        {
            world.Ambient.UpdateRainRipples((float)deltaTime, renderManager.Lighting.Air.Weather.Rain);
            renderManager.WaterRipples.Pack(world.Ambient.Ripples.Ripples, world.Camera.RenderEye);
            renderManager.Shores.Update(world);
            renderManager.LavaStirs.Pack(world.Ambient.LavaStirs.Stirs, world.Camera.RenderEye);
            renderManager.FloraPush.Update(world, (float)deltaTime);
            renderManager.StruckForcefield = world.Shows?.DomeEffects.Film ?? ForcefieldHit.None;
            renderManager.TremblingTower = world.Shows?.DomeEffects.Tremor.Shown ?? TowerTremble.None;
        }

        using (TraceRecorder.Zone("light.beginFrame"))
            renderManager.BeginFrame(world.Camera);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.Lighting);
        FrameProfiler.End(ProfileSection.Lighting);

        world.Renderer.Render(renderManager);
        backdropCapture.Update(renderManager.gl, windowManager.Window.FramebufferSize, pauseMenuView.IsOpen,
            currentWorld != null ? WorldBackdrop.PathFor(currentWorld) : scenarioMenus != null ? ScenarioMenus.SnapshotPath : null);

        FrameProfiler.Begin(ProfileSection.RenderShell);
        diagnostics.CountFrame(deltaTime);
        FrameProfiler.End(ProfileSection.RenderShell);

        FrameProfiler.Begin(ProfileSection.UiPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.UiPass);
        // A scene plays without the HUD, which goes and comes back in the black of its cuts
        var hideHud = !gameplay.HudVisible || world.Camera.Scene.IsViewing
            || (visualDirector?.TakeScreenshot == true && visualDirector.ScreenshotHideHud);
        // Nothing behind the amount or steps popup lights up under the pointer
        inventoryView.HoverCanvas = panelInput.Amount.IsOpen || panelInput.PointerWindow() is { } at && panelInput.Steps.Covers(at) ? null : panelInput.PointerCanvas();
        renderManager.Ui.Pointer = panelInput.UiPointerCanvas();
        if (!hideHud)
            world.Renderer.RenderUI(renderManager, inventoryView,
                (float)windowManager.Window.Time, diagnostics.ShownFps, diagnostics.DebugEnabled,
                showCoordinates: true, menu: pauseMenuView, settings: settingsMenuView, circle: circleScreenView, waystone: waystoneView, forge: gameplay.Forge.View,
                mapScreen: gameplay.Map.View, sideConfig: gameplay.SideConfig.View,
                baitMenu: gameplay.Fishing.Menu, sign: gameplay.Sign.View, chestFilter: gameplay.ChestFilter.View, orbTable: gameplay.OrbTable.View,
                compassPanel: gameplay.CompassPanel.View, stationTools: gameplay.StationTools.View);
        renderManager.UiPasses.RenderBook(windowManager.Window, world.Scans, gameplay.Book.Menu, world.Inventory, world.Ghost, !hideHud,
            !gameplay.PanelOpen && !pauseMenuView.IsOpen, windowManager.Window.Time, world.Circles.Flourish);
        // The quest book covers the world and the HUD; its toast card rides the HUD's corner
        if (!hideHud)
            renderManager.UiPasses.RenderQuests(windowManager.Window, gameplay.QuestBook.View, world.LocalPlayer.Quests,
                world.LocalPlayer.QuestToasts, world.LocalPlayer.QuestView, !gameplay.Map.View.IsOpen, windowManager.Window.Time);
        // The chat log and input draw over the HUD; hidden with the HUD and behind the pause menu.
        if (!hideHud && !pauseMenuView.IsOpen)
        {
            chatInput.SyncCompletion();
            renderManager.UiPasses.RenderChat(windowManager.Window, chatView, windowManager.Window.Time);
        }
        // The Tab player list rides over the HUD while the key is held (a server session only)
        if (!hideHud && !pauseMenuView.IsOpen && gameplay.TabHeld && session.Client != null)
            renderManager.UiPasses.RenderPlayerList(windowManager.Window, chatInput.PlayerListNames());
        // A hover tooltip over the [E] panel's rows and the hotbar slots
        if (!hideHud && !pauseMenuView.IsOpen)
            renderManager.UiPasses.RenderTooltip(windowManager.Window, panelInput.HoveredTooltip(), (float)windowManager.Window.Time);
        // The death screen covers the HUD and the world until the player asks to respawn; a
        // client's line comes with the server's status
        if (!hideHud && gameplay.DeathScreenUp(world))
            renderManager.UiPasses.RenderDeathScreen(windowManager.Window,
                session.Client == null ? world.LocalPlayer.DeathLine : session.DeathLine);
        renderManager.UiPasses.RenderSceneBars(windowManager.Window, world.Camera.Scene);
        // The loading screen covers the world's first playing frames, then breaks apart over them
        loadingCover.Draw(windowManager.Window);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.UiPass);
        FrameProfiler.End(ProfileSection.UiPass);

        // Timed even when no screenshot is due, so the pairing stays obvious; an empty span
        // costs one Stopwatch read.
        FrameProfiler.Begin(ProfileSection.Screenshot);
        gameplay.CaptureScreenshotIfDue(visualDirector, windowManager.Window.FramebufferSize);
        FrameProfiler.End(ProfileSection.Screenshot);

        FrameProfiler.Begin(ProfileSection.RenderShell);
        renderManager.GpuTimer.EndGpuFrame();
        FrameProfiler.End(ProfileSection.RenderShell);
        FrameProfiler.EndFrame();
    }

    private static void OnFramebufferResize(Vector2D<int> size)
    {
        // A minimized window has no size: the targets keep the one it comes back to. And the window takes its mode before
        // the renderer, which starts at the window's size, is there.
        if (size is { X: > 0, Y: > 0 }) renderManager?.SetViewport(size);
    }

    private static void OnClosing()
    {
        // A multiplayer client drops its connection; the server owns the save, not the client. A
        // world this game hosts is that server: it saves here.
        session?.DisconnectNetwork();
        hosting?.Stop();
        // A saved world is saved on close exactly like SAVE & QUIT (no frame to announce it;
        // GL is still current here). A storeless dev-override world is left to process exit.
        if (world != null && currentWorld != null)
        {
            worldStore.TryTouchLastPlayed(currentWorld);
            world.SaveAndDispose(renderManager);
            world = null;
            currentWorld = null;
        }

        ambience?.Dispose();
        sfx?.Dispose();
        // The last scripted step is usually a screenshot whose encode is still on a
        // worker; drain it before tearing down GL and the log queue.
        VisualCapture.WaitForPending();
        renderManager?.Dispose();
        inputManager?.Dispose();
        TraceRecorder.Flush();
        FrameLog.Flush(windowManager.Window.Size.X, windowManager.Window.Size.Y);
        Log.Shutdown();
    }
}
