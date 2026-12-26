using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Saves;
using VoxelEngine.Settings;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

/// <summary>
/// No menu label overflows or is cut: every fixed button label fits its button at full size in the display font, and
/// every settings label fits its column in the body font, measured with the game's real fonts.
/// </summary>
public sealed class MenuTextFitTests
{
    private static readonly Vector2 Screen = UiCanvas.ReferenceSize;

    // Every fixed button label and the width of the button it is drawn on
    private static IEnumerable<(string Label, float Width)> Buttons()
    {
        foreach (var l in MainMenuLayout.Labels.Main) yield return (l, PauseMenuLayout.ButtonWidth);
        foreach (var l in MainMenuLayout.Labels.WorldRow) yield return (l, MainMenuLayout.RowButtonWidth);
        foreach (var l in MainMenuLayout.Labels.ServerRow) yield return (l, MainMenuLayout.RowButtonWidth);
        yield return (MainMenuLayout.Labels.HostRow, MainMenuLayout.RowButtonWidth);
        foreach (var l in MainMenuLayout.Labels.MultiplayerBar) yield return (l, MainMenuLayout.QuadButtonSize.X);
        foreach (var l in MainMenuLayout.Labels.HostBar) yield return (l, MainMenuLayout.QuadButtonSize.X);
        foreach (var l in MainMenuLayout.Labels.BottomPair) yield return (l, PauseMenuLayout.ButtonWidth);
        foreach (var l in MainMenuLayout.Labels.Confirm) yield return (l, MainMenuLayout.ConfirmButtonSize.X);
        yield return (MainMenuLayout.Labels.SaveName, MainMenuLayout.PlayerNameSaveSize.X);
        foreach (var l in PauseMenuLayout.Labels) yield return (l, PauseMenuLayout.ButtonWidth);
        yield return (PauseMenuLayout.CloseServerLabel, PauseMenuLayout.ButtonWidth);
        yield return (DeathScreenLayout.RespawnLabel, PauseMenuLayout.ButtonWidth);
        yield return ("BACK", SettingsLayout.BackSize.X);
        foreach (var l in new[] { RestartPrompt.RestartLabel, RestartPrompt.LaterLabel, RestartPrompt.OkLabel })
            yield return (l, MainMenuLayout.ConfirmButtonSize.X);
    }

    [Fact]
    public void EveryMenuButtonLabelFitsItsButtonAtFullSize()
    {
        var scale = Support.UiFonts.CountScale;
        foreach (var (label, width) in Buttons())
            Assert.True(Support.UiFonts.DisplayWidth(label, scale) <= Support.UiFonts.ButtonLabelRoom(width),
                $"'{label}' does not fit a {width}-wide button");
    }

    [Fact]
    public void EverySettingsLabelFitsItsColumnAndEverySectionNameItsCard()
    {
        var scale = Support.UiFonts.CountScale;
        foreach (var row in SettingsRows.All)
            Assert.True(Support.UiFonts.BodyWidth(row.Label, scale) <= SettingsLayout.LabelWidth, row.Label);
        foreach (var section in SettingsRows.Sections)
            Assert.True(Support.UiFonts.DisplayWidth(section.ToUpperInvariant(), scale) <= SettingsLayout.ColumnWidth * 0.5f,
                section);
    }

    [Fact]
    public void EveryOptionValueFitsBetweenItsArrows()
    {
        var scale = Support.UiFonts.CountScale;
        var room = SettingsLayout.ControlRect(0, Screen).Size.X - 2f * (SettingsLayout.ArrowSize + UiTheme.Space.Sm);
        foreach (var options in SettingsRows.All.OfType<OptionsRow>())
        foreach (var value in options.Options)
            Assert.True(Support.UiFonts.BodyWidth(value, scale) <= room, value);
    }

    [Fact]
    public void TheConfirmQuestionsFitTheirBox()
    {
        var scale = Support.UiFonts.HeadScale;
        var restart = RestartPrompt.For(RendererKind.Vulkan, RendererKind.OpenGl, false)!.Title;
        foreach (var question in new[] { "Delete this world?", "Delete this server?", restart,
                     RestartPrompt.Unavailable(RendererKind.Vulkan, "").Title, RestartPrompt.Unavailable(RendererKind.OpenGl, "").Title })
            Assert.True(Support.UiFonts.DisplayWidth(question, scale) <= MainMenuLayout.ConfirmBoxSize.X - 64f, question);
    }

    [Fact]
    public void AListRowsNameColumnHoldsAFullLengthWorldName()
    {
        // A world name at its longest, in the body font, fits beside a worlds row's three buttons uncut
        var longest = new string('W', WorldNames.MaxNameLength);
        Assert.True(Support.UiFonts.BodyWidth(longest, Support.UiFonts.CountScale) <= MainMenuLayout.NameMaxWidth());
    }
}
