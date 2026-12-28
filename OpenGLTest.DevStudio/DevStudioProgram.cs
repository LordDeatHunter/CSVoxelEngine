using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using VoxelEngine.App;
using VoxelEngine.Content.Blocks;
using VoxelEngine.DevStudio.Machines;
using VoxelEngine.DevStudio.Widgets;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Particles;
using VoxelEngine.Platform;
using VoxelEngine.Player;
using VoxelEngine.UI;
using VoxelEngine.VisualTest;
using VoxelEngine.Whips;

namespace VoxelEngine.DevStudio;

/// <summary>
/// Standalone dev-studio entrypoint: a window showing what the open section previews (<see cref="StudioSections"/>) under
/// the studio's panels (<see cref="DevStudioUi"/>). Left-drag orbits the camera (<see cref="StudioCamera"/>), right-drag
/// moves the model, middle-drag pans, the wheel zooms or scrolls the list under it. ITEMS poses the player
/// holding the selected item and edits the item's display transform, ENTITIES previews an entity's Blockbench clips
/// (<see cref="EntityPreviewState"/>), TREES grows a species pulse by pulse (<see cref="TreePreviewState"/>), framed on the
/// tree's bounds, MACHINES moves a power block's parts, an alembic's gas or lights a multiblock
/// (<see cref="MachineSection"/>), STATUES poses a garden statue (<see cref="StatuePreviewState"/>) and QUESTS edits the
/// quest graphs under <c>assets/data/quests</c> (<see cref="QuestEditorPage"/>) and saves them back. The
/// <c>DEV_STUDIO_*</c> variables set it up for a scripted capture (<see cref="StudioLaunch"/>).
/// </summary>
public static class DevStudioProgram
{
    private static IWindow _window = null!;
    private static GL _gl = null!;
    private static InputManager _input = null!;
    private static DebugSceneRenderer _scene = null!;
    private static DevStudioUi _ui = null!;
    private static TextFieldKeys _keys = null!;
    private static EntityPortraits _portraits = null!;
    private static readonly StudioTooltip Tooltip = new();
    private static readonly StudioCamera View = new();
    // No initializer: it snapshots the registries, so it is built in OnLoad once the scene renderer has loaded the
    // content; a static initializer would see empty ones.
    private static StudioSections _sections = null!;
    // Built in OnLoad too: the quest editor compiles against the loaded blocks, items and entities.
    private static QuestEditorPage _quests = null!;

    // The MACHINES tab orbits a one-cell block from this share of the orbit distance, so it fills the view
    private const float MachineViewShare = 0.36f;
    // The STATUES tab orbits the figure on its plinth from this share of it, about its middle
    private const float StatueViewShare = 0.75f;
    private const float StatueMiddle = 1.1f;
    internal const float BodyYaw = -90f;
    // Orbit targets: the player's chest, and roughly the middle of a goblin-sized entity.
    private static readonly Vector3 PlayerOrbitTarget = new(0f, 0.95f, 0f);
    private static readonly Vector3 EntityOrbitTarget = new(0f, 0.65f, 0f);
    private static Vector2 _mouseDelta;
    private static Vector2 _lastMouse;
    private static bool _haveMouse;
    private static bool _captured;
    private static bool _leftDrag;
    private static bool _rightDrag;
    private static bool _middleDrag;
    private static string? _dragSlider;
    // Where a scripted capture holds the pointer, or null to follow the mouse
    private static Vector2? _heldPointer;

    private static double _time;

    // The window the studio's layout was authored against: the UI is drawn on a canvas scaled to fit it
    // (UiCanvas.ScaleFor, the game's Auto GUI scale), so a larger window gets a larger UI instead of a lost one.
    private static readonly Vector2 ReferenceSize = new(1600f, 900f);

    // A PNG path (DEV_STUDIO_SHOT) to render a few frames, save one screenshot and quit. Used for
    // scripted verification of the tool without a human at the window.
    private static string? _screenshotPath;
    // Seconds of simulated animation to run before the screenshot (DEV_STUDIO_SHOT_AT); null = the
    // usual early frame.
    private static double? _shotAt;
    private static double _simulated;
    private static int _frameCount;
    private static bool _closing;

    public static void Main()
    {
        AssetRoot.UseAssetsDirectory();
        _screenshotPath = StudioLaunch.Value("SHOT");
        if (double.TryParse(StudioLaunch.Value("SHOT_AT"), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var shotAt) && shotAt >= 0.0)
            _shotAt = shotAt;
        Log.WriteLine($"DevStudio assets: {Directory.GetCurrentDirectory()}");

        var options = WindowOptions.Default with
        {
            Title = "Dev Studio",
            Size = new Vector2D<int>(1600, 900),
            PreferredDepthBufferBits = 24,
            API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.Default,
                new APIVersion(4, 6)),
            VSync = true,
        };

        _window = Window.Create(options);
        _window.Load += OnLoad;
        _window.Update += OnUpdate;
        _window.Render += OnRender;
        _window.Closing += OnClosing;
        _window.Run();
    }

    private static void OnLoad()
    {
        _gl = _window.CreateOpenGL();
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Lequal);

        _scene = new DebugSceneRenderer(_gl);
        _input = new InputManager(_window);
        _keys = new TextFieldKeys(_input);
        _portraits = new EntityPortraits(_gl);
        _sections = new StudioSections(new PlayerModel { Rig = _scene.Rig, HoldingItem = true });
        _sections.Player.TrailSampler = SampleTrail;
        _sections.Player.LashSampler = SampleWhip;
        _quests = new QuestEditorPage(QuestEditorState.Load(Path.Combine("assets", "data", "quests")), _keys,
            _sections.QuestIcons);
        _quests.Frame(CanvasSize);
        _ui = new DevStudioUi(_sections, _keys, _portraits, Tooltip, PickEntry);

        StudioLaunch.Apply(_sections, View, _scene, _quests, CanvasSize);
        _heldPointer = StudioLaunch.Pointer();
        if (StudioLaunch.Value("SECTIONS") == "1") _ui.List.OpenPicker();
        _ui.List.Grid.Reveal(_sections.SelectedEntry);

        if (_input.Mouse is { } mouse)
        {
            mouse.MouseDown += OnMouseDown;
            mouse.MouseUp += OnMouseUp;
            mouse.MouseMove += OnMouseMove;
            mouse.Scroll += OnScroll;
        }
        if (_input.Keyboard is { } keyboard)
        {
            keyboard.KeyDown += OnKeyDown;
            keyboard.KeyChar += (_, c) =>
            {
                if (!_ui.List.Search.KeyChar(c) && OnQuests) _quests.KeyChar(c);
            };
        }
    }

    private static bool OnQuests => _sections.Tab == StudioTab.Quests;

    // A focused search field takes the keys first, but for the quest page's save, undo and redo; then the quest page takes
    // its own; elsewhere Space pauses or resumes the open section's timeline.
    private static void OnKeyDown(IKeyboard keyboard, Key key, int scancode)
    {
        var questCommand = OnQuests && _keys.CtrlHeld && (key is Key.S or Key.Z or Key.Y);
        if (!questCommand && _ui.List.Search.KeyDown(key)) return;
        if (OnQuests)
        {
            _quests.KeyDown(key, _keys.CtrlHeld, _keys.ShiftHeld);
            return;
        }
        if (key == Key.Space && _sections.Clock is { } clock) clock.Paused = !clock.Paused;
    }

    private static Vector2 WindowSize => new(_window.Size.X, _window.Size.Y);

    private static float UiScale => UiCanvas.ScaleFor(WindowSize, ReferenceSize);

    // Window pixels -> the canvas units every studio layout and hit-test is in
    private static Vector2 ToCanvas(Vector2 windowPoint) => UiCanvas.WindowToCanvas(windowPoint, UiScale);

    private static Vector2 CanvasSize => UiCanvas.CanvasSizeFor(WindowSize, UiScale);

    // The pointer for hover looks: none while a camera drag has the cursor captured
    private static Vector2? CanvasPointer => _heldPointer ?? (_haveMouse && !_captured ? ToCanvas(_lastMouse) : null);

    private static void OnUpdate(double deltaTime)
    {
        if (_closing)
        {
            _window.Close();
            return;
        }

        // With DEV_STUDIO_SHOT_AT the simulation steps a fixed 1/60 s a frame, so a scripted capture
        // lands on the same instant of an animation every run.
        var dt = _shotAt != null ? 1.0 / 60.0 : Math.Clamp(deltaTime, 0.0, 0.05);
        _time += _shotAt != null ? dt : deltaTime;
        _simulated += dt;
        FeedPlayer();

        var motion = _mouseDelta;
        _mouseDelta = Vector2.Zero;
        var mouse = _input?.Mouse;

        if (mouse != null)
        {
            if (_leftDrag && mouse.IsButtonPressed(MouseButton.Left))
            {
                if (InFirstPerson) View.Look(motion);
                else View.Orbit(motion);
            }

            if (_rightDrag && mouse.IsButtonPressed(MouseButton.Right))
                View.MoveModel(motion, ViewDistance);

            if (_middleDrag && mouse.IsButtonPressed(MouseButton.Middle))
                View.Pan(motion, ViewDistance);

            if (_dragSlider is { } label)
            {
                var slider = _ui.Slider(label);
                if (slider != null && mouse.IsButtonPressed(MouseButton.Left))
                    slider.Set(DevStudioUi.ValueAt(slider, ToCanvas(mouse.Position).X));
                else
                    _dragSlider = null;
            }
        }

        // Dragging the progress slider scrubs: the clocks stop and the slider owns the time.
        foreach (var clock in _sections.Clocks) clock.Scrubbing = _dragSlider == DevStudioUi.ProgressSlider;
        _sections.Clock?.Update((float)dt);
    }

    // What the player's modes take from the selected item and from where the model stands
    private static void FeedPlayer()
    {
        var player = _sections.Player;
        var equipped = _sections.Editor.Type;
        player.GuardRotation = equipped?.Guard?.RaisedRotation ?? default;
        player.PickaxeGap = Mining.IsPickaxe(equipped) ? Mining.BlockHitGapSeconds(equipped) : null;
        player.EatingSeconds = equipped?.UsePose is UsePose.Eat or UsePose.Drink ? equipped.UseSeconds : null;
        player.Drinks = equipped?.UsePose == UsePose.Drink;
        player.SwordPace = Combat.SwordPace(equipped);
        if (equipped is { UsePose: UsePose.Wrap })
        {
            player.WrapItemId = equipped.Id;
            player.WrapSeconds = equipped.UseSeconds;
        }
        player.PourTarget = View.ModelOffset + PourMoldOffset;
        player.TapTarget = View.ModelOffset + TapHoleOffset;
        player.HoldsBook = VoxelEngine.Magic.Book.HeldBook.IsAny(equipped);
    }

    private static void OnRender(double deltaTime)
    {
        var size = _window.Size;
        if (size.X <= 0 || size.Y <= 0) return;

        var aspect = size.X / (float)size.Y;
        var projection = StudioCamera.Projection(aspect);
        switch (_sections.Tab)
        {
            case StudioTab.Entities:
            {
                // First person has no meaning without the player, so only the item section has it
                var entityView = View.Orbiting(EntityOrbitTarget, View.Distance, out var cameraEye);
                _scene.RenderEntity(entityView * projection, cameraEye, _sections.Entities, (float)_time, size);
                break;
            }
            case StudioTab.Trees:
                RenderTreeScene(aspect, size);
                break;
            case StudioTab.Machines:
            {
                // The block stands on the origin: orbit its middle
                var machine = _sections.Machines.Shown;
                var machineView = View.Orbiting(new Vector3(0f, machine.Height * 0.5f, 0f),
                    View.Distance * MachineViewShare * machine.Height, out var cameraEye);
                _scene.RenderMachine(machineView * projection, cameraEye, machine, (float)_time, size);
                break;
            }
            case StudioTab.Statues:
            {
                var statueView = View.Orbiting(new Vector3(0f, StatueMiddle, 0f), View.Distance * StatueViewShare,
                    out var cameraEye);
                _scene.RenderStatue(statueView * projection, cameraEye, _sections.Statues, (float)_time, size);
                break;
            }
            case StudioTab.Quests:
                // No scene: the quest canvas covers the window
                _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y);
                _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
                break;
            default:
                RenderItemScene(projection, size);
                break;
        }

        var pointer = CanvasPointer;
        _scene.Ui.Pointer = pointer;
        _scene.Ui.PointerDown = _input.Mouse?.IsButtonPressed(MouseButton.Left) == true;
        _scene.Ui.Begin(size, _window.FramebufferSize, UiScale);
        if (OnQuests)
            _quests.DrawCanvas(_scene.Ui, pointer, (float)_time);
        _ui.Draw(_scene.Ui, InFirstPerson, _quests.HighlightedIcon, (float)_time);
        if (OnQuests)
            _quests.DrawPanels(_scene.Ui, pointer, (float)_time, Tooltip);
        _ui.List.DrawOverlay(_scene.Ui, (float)_time, OnQuests && _quests.CoversIcons);
        _scene.Ui.End();
        _gl.BindVertexArray(0);

        CaptureScreenshot(size);
    }

    // Orbits the tree's framing center at the distance that fits its framing sphere in view, so a
    // baobab and a cactus both fill the frame; the far plane grows with it so the crown never clips.
    private static void RenderTreeScene(float aspect, Vector2D<int> size)
    {
        var trees = _sections.Trees;
        var distance = TreeViewDistance(aspect);
        var projection = StudioCamera.Projection(aspect,
            MathF.Max(StudioCamera.FarPlane, distance + 2f * trees.FramingRadius));
        var view = View.Orbiting(trees.FramingCenter, distance, out var eye);
        _scene.RenderTree(view * projection, eye, trees, (float)_time, size);
    }

    private static float TreeViewDistance(float aspect) =>
        TreePreviewState.FitDistance(_sections.Trees.FramingRadius, StudioCamera.FieldOfViewY, aspect) * View.TreeZoom;

    // How far the open section's camera stands off, which a drag of the camera or the model is scaled by
    private static float ViewDistance =>
        _sections.Tab == StudioTab.Trees ? TreeViewDistance(WindowAspect()) : View.Distance;

    private static bool InFirstPerson => View.FirstPerson && _sections.Tab == StudioTab.Items;

    private static float WindowAspect()
    {
        var size = _window.Size;
        return size.X > 0 && size.Y > 0 ? size.X / (float)size.Y : 1f;
    }

    private static void RenderItemScene(Matrix4x4 projection, Vector2D<int> size)
    {
        var eye = BodyEye();

        // The model stays put and the camera looks around it. The game turns the body with the camera, but with no world
        // on screen that would make the one visible thing - the hand and item - rotate in lockstep, so horizontal
        // look could never be seen.
        var cameraEye = eye;
        var view = View.FirstPerson
            ? View.Looking(eye)
            : View.Orbiting(PlayerOrbitTarget, View.Distance, out cameraEye);

        var player = _sections.Player;
        _scene.Render(view * projection, eye, BodyYaw, 0f, player.Model, _sections.Editor, (float)_time, size, View.FirstPerson);
        _scene.RenderLash(player, view * projection, cameraEye);
        _scene.RenderSliceTrail(player.Trail, player.Elapsed, view * projection, cameraEye);
    }

    // Poses the selected blade exactly as DebugSceneRenderer draws it (the editor's live display, scale
    // and grip, the same eye, body yaw and back offset), so the trail follows the sliders. False while
    // the ITEMS tab previews anything but a slicing or sword item.
    private static bool SampleTrail(PlayerModel model, out Matrix4x4 blade, out Matrix4x4 owner)
    {
        blade = owner = Matrix4x4.Identity;
        var (editor, trail) = (_sections.Editor, _sections.Player.Trail);
        if (_sections.Tab != StudioTab.Items || !editor.HasSelection || !editor.IsPureItem) return false;
        if (ItemRegistry.TryGet(editor.SelectedId) is not { Attack: AttackPattern.Slice or AttackPattern.Sword } item)
            return false;

        var eye = BodyEye();
        var back = View.FirstPerson ? PlayerModel.FirstPersonBodyBack : 0f;
        trail.Edge = item.Blade?.Edge ?? 0;
        blade = HeldItemPose.SpriteSpace(model, item, offhand: false) * HeldItemPose.Pose(model.GetHandAnchorMatrix(eye, BodyYaw, back, 0f),
            editor.DisplayMatrix(model.HeldItemRotationOffset), editor.ItemHeldScale, editor.ItemGrip);
        owner = SliceTrail.OwnerFrameAt(eye, model.DrawnBodyYaw(BodyYaw));
        trail.Color = item.TrailColorOrDefault;
        return true;
    }

    // Holds the selected whip exactly as DebugSceneRenderer draws it, for the lash that leaves its handle
    private static bool SampleWhip(PlayerModel model, out WhipProfile whip, out WhipHold hold)
    {
        (whip, hold) = (null!, default);
        var editor = _sections.Editor;
        if (_sections.Tab != StudioTab.Items || !editor.HasSelection || !editor.IsPureItem || model.HidesHeld) return false;
        if (ItemRegistry.TryGet(editor.SelectedId) is not { Whip: { } profile } item) return false;

        var eye = BodyEye();
        var hand = model.GetHandAnchorMatrix(eye, BodyYaw, View.FirstPerson ? model.FirstPersonBack : 0f, 0f);
        var sprite = HeldItemPose.SpriteSpace(model, item, offhand: false) * HeldItemPose.Pose(hand,
            editor.DisplayMatrix(model.HeldItemRotationOffset), editor.ItemHeldScale, editor.ItemGrip);
        whip = profile;
        hold = WhipLash.HoldOf(item, sprite, hand.Translation, eye, model.DrawnBodyYaw(BodyYaw),
            View.FirstPerson ? 1f : 0f);
        return true;
    }

    private static void CaptureScreenshot(Vector2D<int> size)
    {
        if (_screenshotPath is not { } path || ++_frameCount < 5) return;
        // A scripted instant: wait until that much animation has been simulated.
        if (_shotAt is { } at && _simulated < at) return;

        Console.WriteLine($"[dev-studio] capturing {size.X}x{size.Y} to {path}");
        Console.Out.Flush();
        var pixels = VisualCapture.ReadPixels(_gl, size.X, size.Y);
        VisualCapture.QueueSave(pixels, size.X, size.Y, path);
        VisualCapture.WaitForPending();
        Console.WriteLine("[dev-studio] capture done");
        Console.Out.Flush();
        _closing = true;
    }

    // The pour mode's mold surface from the feet: a little ahead of the body (facing -Z), just above the floor
    private static readonly Vector3 PourMoldOffset = new(0f, 0.15f, -1.2f);

    // The tap mode's hole from the feet: on a trunk's bark at chest height, a little ahead and to the right hand's side
    private static readonly Vector3 TapHoleOffset = new(0.25f, 1.1f, -0.6f);

    private static Vector3 BodyEye() => View.ModelOffset + new Vector3(0f, Camera.EyeHeight, 0f);

    // A slot of the left panel's list was pressed: the QUESTS grid's rides the pointer, any other selects its entry
    private static void PickEntry(int entry)
    {
        // A key typed since the last draw may have shortened the quest grid the slots were laid out over
        if (!OnQuests) _sections.Select(entry);
        else if (entry < _quests.Icons.Visible.Count)
            _quests.BeginIconDrag(_quests.Icons.Visible[entry], ToCanvas(_input.Mouse!.Position));
    }

    private static void OnMouseDown(IMouse mouse, MouseButton button)
    {
        var position = ToCanvas(mouse.Position);

        if (button == MouseButton.Left)
        {
            if (_ui.List.Press(position))
            {
                _quests.Blur();
                return;
            }
            if (_ui.ButtonAt(position) is { } debugButton)
            {
                HandleButton(debugButton.Button, debugButton.Arg);
                return;
            }
            if (_ui.SliderAt(position) is { } slider)
            {
                _dragSlider = slider.Label;
                slider.Set(DevStudioUi.ValueAt(slider, position.X));
                return;
            }
            if (OnQuests)
            {
                _quests.MouseDown(position, _time, _keys.CtrlHeld, _keys.ShiftHeld);
                return;
            }
            _leftDrag = true;
            SetCursorCaptured(true);
            return;
        }

        if (OnQuests)
        {
            if (button == MouseButton.Middle) _quests.PanDown(position);
            else if (button == MouseButton.Right) _quests.RightDown(position);
            return;
        }
        if (button == MouseButton.Right) _rightDrag = true;
        else if (button == MouseButton.Middle) _middleDrag = true;
    }

    private static void OnMouseUp(IMouse mouse, MouseButton button)
    {
        if (button == MouseButton.Left)
        {
            _quests.MouseUp(ToCanvas(mouse.Position));
            _leftDrag = false;
            _dragSlider = null;
            SetCursorCaptured(false);
        }
        else if (button == MouseButton.Right)
        {
            _quests.RightUp(ToCanvas(mouse.Position));
            _rightDrag = false;
        }
        else if (button == MouseButton.Middle)
        {
            _quests.MouseUp(ToCanvas(mouse.Position));
            _middleDrag = false;
        }
    }

    private static void OnMouseMove(IMouse mouse, Vector2 position)
    {
        if (OnQuests) _quests.MouseMove(ToCanvas(position), Held(Key.AltLeft, Key.AltRight));
        if (!_haveMouse)
        {
            _lastMouse = position;
            _haveMouse = true;
            return;
        }
        _mouseDelta += position - _lastMouse;
        _lastMouse = position;
    }

    private static void SetCursorCaptured(bool captured)
    {
        if (_captured == captured) return;
        _captured = captured;
        if (_input?.Mouse is { } mouse)
            mouse.Cursor.CursorMode = captured ? CursorMode.Disabled : CursorMode.Normal;
        // Swallow the jump the mode switch causes instead of turning it into a look.
        _haveMouse = false;
        _mouseDelta = Vector2.Zero;
    }

    private static void OnScroll(IMouse mouse, ScrollWheel wheel)
    {
        var position = ToCanvas(mouse.Position);
        if (_ui.OverList(position))
            _ui.List.Grid.ScrollBy(wheel.Y > 0 ? -1 : 1);
        else if (OnQuests)
            _quests.Scroll(position, wheel.Y);
        else if (_sections.Tab == StudioTab.Trees)
            View.ZoomTree(wheel.Y);
        else
            View.Zoom(wheel.Y);
    }

    private static void HandleButton(DebugButton button, int arg)
    {
        switch (button)
        {
            case DebugButton.StatueGift:
                _sections.Statues.NextGift();
                break;
            case DebugButton.MachineMode:
                var machine = _sections.Machines.Shown;
                if (machine.SetMode(machine.Modes[arg])) _sections.Machines.Clock.Reset();
                break;
            case DebugButton.MachineFacing:
                _sections.Machines.Shown.SetShape(_sections.Machines.Shown.Shape + 1);
                break;
            case DebugButton.TreeStepDown:
                _sections.Trees.StepBy(-1);
                break;
            case DebugButton.TreeStepUp:
                _sections.Trees.StepBy(1);
                break;
            case DebugButton.TreeMature:
                _sections.Trees.Mature();
                break;
            case DebugButton.TreeRegrow:
                _sections.Trees.Regrow();
                break;
            case DebugButton.EntityMode:
                if (_sections.Entities.SetMode(_sections.Entities.Modes[arg])) _sections.EntityClock.Reset();
                break;
            case DebugButton.PlayerMode:
                if (_sections.Player.SetMode(PlayerPreviewState.AllModes[arg])) _sections.PlayerClock.Reset();
                break;
            case DebugButton.Loop when _sections.Clock is { } clock:
                clock.Loop = !clock.Loop;
                break;
            case DebugButton.FirstPerson:
                View.ToggleFirstPerson();
                break;
            case DebugButton.ReloadDisplay:
                _sections.Editor.ReloadDisplay();
                _sections.Status = "Reloaded from JSON";
                break;
            case DebugButton.ResetPreview:
                _sections.Editor.ResetPreview();
                _sections.Status = "Preview reset";
                break;
            case DebugButton.Save:
                SaveDisplay();
                break;
        }
    }

    private static void SaveDisplay()
    {
        if (_sections.Editor.SourcePath is not { } path)
        {
            _sections.Status = "Block transforms are not saved";
            return;
        }

        try
        {
            ItemJsonDisplayWriter.Save(path, _sections.Editor.Rotation, _sections.Editor.Translation, _sections.Editor.Scale);
            _sections.Status = $"Saved {path}";
            Log.WriteLine(_sections.Status);
        }
        catch (Exception e)
        {
            _sections.Status = "Save failed: " + e.Message;
            Log.Warn(_sections.Status);
        }
    }

    private static bool Held(Key a, Key b) =>
        _input?.Keyboard is { } keyboard && (keyboard.IsKeyPressed(a) || keyboard.IsKeyPressed(b));

    private static void OnClosing()
    {
        if (_quests?.State.Dirty == true)
            Log.Warn("DevStudio closed with unsaved quest edits; they are lost.");
        _portraits?.Dispose();
        _scene?.Dispose();
        _input?.Dispose();
        Log.Shutdown();
    }
}
