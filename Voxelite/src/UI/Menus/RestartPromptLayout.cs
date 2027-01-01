using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// The geometry of the <see cref="RestartPrompt"/> popup (no GL), the main menu's confirmation box with its two buttons, or
/// one in the middle when there is nothing to restart for. It takes every click while it is up. Canvas units, Y down.
/// </summary>
public static class RestartPromptLayout
{
    public static UiRect Box(Vector2 screenSize) => new(MainMenuLayout.ConfirmBoxCenter(screenSize), MainMenuLayout.ConfirmBoxSize);

    public static UiRect MessageRect(Vector2 screenSize) => MainMenuLayout.ConfirmNameRect(screenSize);

    public static UiRect RestartButton(Vector2 screenSize) =>
        new(MainMenuLayout.ConfirmYesCenter(screenSize), MainMenuLayout.ConfirmButtonSize);

    /// <summary>LATER beside RESTART, or OK alone.</summary>
    public static UiRect DismissButton(Vector2 screenSize, bool canRestart)
    {
        var beside = MainMenuLayout.ConfirmNoCenter(screenSize);
        return new UiRect(canRestart ? beside : beside with { X = screenSize.X * 0.5f }, MainMenuLayout.ConfirmButtonSize);
    }

    public static SettingsHit HitAt(Vector2 point, Vector2 screenSize, RestartPrompt prompt)
    {
        if (prompt.CanRestart && RestartButton(screenSize).Contains(point)) return new SettingsHit(SettingsHitKind.Restart);
        return new SettingsHit(DismissButton(screenSize, prompt.CanRestart).Contains(point) ? SettingsHitKind.DismissPrompt : SettingsHitKind.None);
    }
}
