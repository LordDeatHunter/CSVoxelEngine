using System.Numerics;
using VoxelEngine.Settings;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

/// <summary>The popup a renderer change puts over the settings page.</summary>
public sealed class RestartPromptTests
{
    private static readonly Vector2 Screen = UiCanvas.ReferenceSize;

    [Fact]
    public void OnlyARendererThatIsNotRunningAsksForARestart()
    {
        Assert.NotNull(RestartPrompt.For(RendererKind.Vulkan, RendererKind.OpenGl, false));
        Assert.NotNull(RestartPrompt.For(RendererKind.OpenGl, RendererKind.Vulkan, false));
        Assert.Null(RestartPrompt.For(RendererKind.Vulkan, RendererKind.Vulkan, false));
    }

    [Fact]
    public void ItsButtonsAnswerAndThePageUnderItDoesNot()
    {
        var view = new SettingsMenuView { Prompt = RestartPrompt.For(RendererKind.Vulkan, RendererKind.OpenGl, true) };

        Assert.Equal(SettingsHitKind.Restart, SettingsLayout.HitAt(RestartPromptLayout.RestartButton(Screen).Center, Screen, view).Kind);
        Assert.Equal(SettingsHitKind.DismissPrompt,
            SettingsLayout.HitAt(RestartPromptLayout.DismissButton(Screen, true).Center, Screen, view).Kind);
        Assert.Equal(SettingsHitKind.None, SettingsLayout.HitAt(SettingsLayout.BackCenter(Screen), Screen, view).Kind);

        view.Prompt = null;
        Assert.Equal(SettingsHitKind.Back, SettingsLayout.HitAt(SettingsLayout.BackCenter(Screen), Screen, view).Kind);
    }

    [Fact]
    public void AMachineWithoutVulkanIsNotOfferedARestart()
    {
        var view = new SettingsMenuView { Prompt = RestartPrompt.Unavailable(RendererKind.Vulkan, "no driver") };

        Assert.Equal(SettingsHitKind.DismissPrompt,
            SettingsLayout.HitAt(RestartPromptLayout.DismissButton(Screen, false).Center, Screen, view).Kind);
        Assert.NotEqual(SettingsHitKind.Restart, SettingsLayout.HitAt(RestartPromptLayout.RestartButton(Screen).Center, Screen, view).Kind);
    }
}
