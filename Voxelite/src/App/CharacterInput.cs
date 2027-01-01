using System.Numerics;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Menus.Character;

namespace VoxelEngine.App;

/// <summary>The mouse on the main menu's character page: presses, drags, releases and the wheel, carried from the window to
/// the canvas and handed to its <see cref="CharacterController"/>. Its hex field is typed in like every menu field
/// (<see cref="InputEvents"/>, <see cref="FieldPointer"/>). Built by <see cref="MenuInput"/>; main thread only.</summary>
internal sealed class CharacterInput(InputManager inputManager, RenderManager renderManager, MainMenuController menu)
{
    internal bool IsOpen => Program.Screen == AppScreen.Menu && menu.View.Page == MainMenuPage.Character;

    private Vector2 Canvas => renderManager.Ui.ScreenSize;

    internal bool OverButton(Vector2 windowPoint) => HitAt(windowPoint).IsButton;

    internal void HandlePress(Vector2 windowPoint) =>
        menu.Character.Press(HitAt(windowPoint), renderManager.Ui.ToCanvas(windowPoint), Canvas);

    /// <summary>A released button ends a drag, or else is a click.</summary>
    internal void HandleRelease(Vector2 windowPoint)
    {
        if (!menu.Character.Release()) menu.ClickCharacter(HitAt(windowPoint));
    }

    internal void HandleScroll(Vector2 windowPoint, float notches) =>
        menu.Character.Wheel(notches, renderManager.Ui.ToCanvas(windowPoint), Canvas);

    /// <summary>Scrolls the tiles by <paramref name="rows"/>, for a scenario.</summary>
    internal void Scroll(float rows) => menu.Character.Scroll(rows, Canvas);

    /// <summary>Every frame of the menu: a drag follows the pointer, and a color typed in the hex field is taken.</summary>
    internal void Update()
    {
        if (!IsOpen) return;
        if (inputManager.Mouse is { } mouse) menu.Character.DragTo(renderManager.Ui.ToCanvas(mouse.Position), Canvas);
        menu.Character.ReadHex();
    }

    private CharacterHit HitAt(Vector2 windowPoint) =>
        CharacterLayout.HitAt(renderManager.Ui.ToCanvas(windowPoint), Canvas, menu.View.Character);
}
