using System;
using System.IO;
using System.Linq;
using VoxelEngine.Settings;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.Settings;

/// <summary>
/// The graphics presets and the Graphics tab: picking a preset sets every option and shows it, editing any one option
/// afterwards turns the selector to Custom, the pick survives a save, a first start (no file, or a file without the
/// graphics options) takes the hardware's recommended preset while a saved one is kept, and Reset to Recommended
/// applies it.
/// </summary>
[Collection("Game settings")]
public sealed class GraphicsPresetTests : IDisposable
{
    // A machine the recommendation gives something other than the factory High
    private static readonly HardwareInfo WeakMachine = new("Intel(R) UHD Graphics 620", "Intel", null, 4, 8192);

    private readonly string _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");

    public GraphicsPresetTests() => GameSettings.ResetToDefaults();

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
        GameSettings.ResetToDefaults();
    }

    private static SettingsRow[] GraphicsTabOptions() =>
        SettingsRows.All.Where(r => SettingsRows.TabOf(r.Section) == SettingsRows.TabOf(SettingsRows.PresetRow.Section)
                                    && r is not ButtonRow && !ReferenceEquals(r, SettingsRows.PresetRow)).ToArray();

    // One edit of a row, as a click would make it: a flip, another slider value, the next option
    private static void Edit(SettingsRow row)
    {
        switch (row)
        {
            case ToggleRow toggle:
                toggle.Set(!toggle.Get());
                break;
            case SliderRow slider:
                slider.Set(Math.Abs(slider.Get() - slider.Min) < 1e-4f ? slider.Max : slider.Min);
                break;
            case OptionsRow options:
                SettingsRows.Step(options, 1);
                break;
        }
    }

    [Fact]
    public void PickingAPresetSetsEveryOptionAndShowsIt()
    {
        foreach (var from in GraphicsPresets.All)
        foreach (var to in GraphicsPresets.All)
        {
            GameSettings.ApplyPreset(from);
            SettingsRows.PresetRow.Set((int)to);
            Assert.Equal(GraphicsPresets.Of(to), GameSettings.Graphics);
            Assert.Equal((int)to, SettingsRows.PresetRow.Get());
            Assert.Equal(to.ToString(), SettingsRows.FormatValue(SettingsRows.PresetRow));
        }
        // No two presets are the same set, so each is told apart from the others
        foreach (var preset in GraphicsPresets.All)
            Assert.Equal(preset, GraphicsPresets.Matching(GraphicsPresets.Of(preset)));
    }

    [Fact]
    public void EditingAnyGraphicsOptionTurnsTheSelectorToCustom()
    {
        var rows = GraphicsTabOptions();
        Assert.NotEmpty(rows);
        foreach (var preset in GraphicsPresets.All)
        foreach (var row in rows)
        {
            GameSettings.ApplyPreset(preset);
            Edit(row);
            Assert.True(SettingsRows.PresetRow.Get() < 0, $"{row.Label} edited on {preset}");
            Assert.Equal(SettingsRows.PresetRow.Unmatched, SettingsRows.FormatValue(SettingsRows.PresetRow));
        }
    }

    [Fact]
    public void ThePickedPresetAndCustomSurviveASave()
    {
        foreach (var preset in GraphicsPresets.All)
        {
            GameSettings.ApplyPreset(preset);
            GameSettings.Save(_path);
            GameSettings.ResetToDefaults();
            Assert.True(GameSettings.Load(_path));
            Assert.Equal(preset, GameSettings.ShownPreset);
        }

        GameSettings.ApplyPreset(GraphicsPresets.All[0]);
        Edit(GraphicsTabOptions()[0]);
        GameSettings.Save(_path);
        GameSettings.ResetToDefaults();
        GameSettings.Load(_path);
        Assert.Null(GameSettings.ShownPreset);
    }

    [Fact]
    public void ASavedPresetNameTakesThePresetsCurrentOptions()
    {
        foreach (var preset in GraphicsPresets.All)
        {
            GameSettings.ApplyPreset(preset);
            GameSettings.Save(_path);
            // The preset as it was tuned when the file was written: another fringe distance than today's
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(_path))!.AsObject();
            json[nameof(GraphicsOptions.FringeDistance)] = GameSettings.FringeDistance == 0 ? 1 : 0;
            File.WriteAllText(_path, json.ToJsonString());

            GameSettings.ResetToDefaults();
            Assert.True(GameSettings.Load(_path));
            Assert.Equal(GraphicsPresets.Of(preset), GameSettings.Graphics);
            Assert.Equal(preset, GameSettings.ShownPreset);
        }
    }

    [Fact]
    public void AFileFromBeforeTheFringeDistanceTakesItFromItsPickedPreset()
    {
        foreach (var preset in GraphicsPresets.All)
        {
            GameSettings.ApplyPreset(preset);
            GameSettings.Save(_path);
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(_path))!.AsObject();
            Assert.True(json.Remove(nameof(GraphicsOptions.FringeDistance)));
            File.WriteAllText(_path, json.ToJsonString());

            // Start from another preset's level, so the load has to set it
            GameSettings.ApplyPreset(GraphicsPresets.All.ToArray().First(p => GraphicsPresets.Of(p).FringeDistance
                                                                              != GraphicsPresets.Of(preset).FringeDistance));
            Assert.True(GameSettings.Load(_path));
            Assert.Equal(GraphicsPresets.Of(preset).FringeDistance, GameSettings.FringeDistance);
            Assert.Equal(preset, GameSettings.ShownPreset);
        }
    }

    [Fact]
    public void AFirstStartTakesTheRecommendedPreset()
    {
        var recommended = PresetRecommender.Recommend(WeakMachine);
        Assert.NotEqual(GraphicsPresets.Of(recommended), GameSettings.Graphics);

        // No settings file at all
        Assert.False(GameSettings.Load(_path));
        RecommendedGraphics.Startup(WeakMachine, graphicsSaved: false, _path);
        Assert.Equal(recommended, GameSettings.ShownPreset);
        // ...and it is saved, so the next start keeps it
        GameSettings.ResetToDefaults();
        Assert.True(GameSettings.Load(_path));
        Assert.Equal(recommended, GameSettings.ShownPreset);

        // A file from before the graphics options: its other settings stay, the graphics are recommended
        File.WriteAllText(_path, """{ "SfxVolume": 0.31 }""");
        GameSettings.ResetToDefaults();
        Assert.False(GameSettings.Load(_path));
        RecommendedGraphics.Startup(WeakMachine, graphicsSaved: false, _path);
        Assert.Equal(recommended, GameSettings.ShownPreset);
        Assert.Equal(0.31f, GameSettings.SfxVolume);
    }

    [Fact]
    public void ASavedGraphicsChoiceIsKeptOnStartup()
    {
        GameSettings.ApplyPreset(GraphicsPresets.All[^1]);
        Edit(GraphicsTabOptions()[0]);
        var saved = GameSettings.Graphics;
        GameSettings.Save(_path);

        GameSettings.ResetToDefaults();
        var graphicsSaved = GameSettings.Load(_path);
        RecommendedGraphics.Startup(WeakMachine, graphicsSaved, _path);
        Assert.Equal(saved, GameSettings.Graphics);
        Assert.Null(GameSettings.ShownPreset);
    }

    [Fact]
    public void ResetToRecommendedAppliesTheDetectedMachinesPreset()
    {
        RecommendedGraphics.Startup(WeakMachine, graphicsSaved: true, _path);
        var reset = SettingsRows.All.OfType<ButtonRow>()
            .Single(r => SettingsRows.TabOf(r.Section) == SettingsRows.TabOf(SettingsRows.PresetRow.Section));
        GameSettings.ApplyPreset(GraphicsPresets.All[^1]);
        Edit(GraphicsTabOptions()[0]);

        reset.Press();
        Assert.Equal(PresetRecommender.Recommend(WeakMachine), GameSettings.ShownPreset);
        Assert.Equal(GraphicsPresets.Of(PresetRecommender.Recommend(WeakMachine)), GameSettings.Graphics);
        Assert.Equal(PresetRecommender.Recommend(WeakMachine).ToString(), SettingsRows.FormatValue(reset));
    }
}
