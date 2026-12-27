using System.IO;
using System.Text.Json.Nodes;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Settings;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI;

[Collection("Game settings")]
public sealed class GameSettingsTests
{
    [Fact]
    public void SaveLoadRoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        try
        {
            GameSettings.ResetToDefaults();
            GameSettings.WaterWaves = 3.5f;
            GameSettings.Shadows = !GameSettings.Shadows;
            GameSettings.SunGlow = 1.25f;
            GameSettings.ResolutionIndex = 0;
            GameSettings.MouseSensitivity = 0.42f;
            GameSettings.SfxVolume = 0.31f;
            GameSettings.GuiScaleIndex = 3;
            GameSettings.ShadowQuality = ShadowQualities.Medium;
            GameSettings.RenderScale = RenderScales.Auto;
            GameSettings.FarDistance = FarDistances.Farthest;
            GameSettings.HideBodyInFirstPerson = true;
            GameSettings.Renderer = RendererKind.Vulkan;
            GameSettings.Save(path);

            GameSettings.ResetToDefaults();
            Assert.Equal(WaterRenderConfig.WaterNormalScale, GameSettings.WaterWaves);
            GameSettings.Load(path);

            Assert.Equal(3.5f, GameSettings.WaterWaves);
            Assert.Equal(RendererKind.Vulkan, GameSettings.Renderer);
            Assert.Equal(!LightingConfig.ShadowsEnabled, GameSettings.Shadows);
            Assert.Equal(1.25f, GameSettings.SunGlow);
            Assert.Equal(0, GameSettings.ResolutionIndex);
            Assert.Equal(0.42f, GameSettings.MouseSensitivity);
            Assert.Equal(0.31f, GameSettings.SfxVolume);
            Assert.Equal(3, GameSettings.GuiScaleIndex);
            Assert.Equal(ShadowQualities.Medium, GameSettings.ShadowQuality);
            Assert.Equal(RenderScales.Auto, GameSettings.RenderScale);
            Assert.Equal(FarDistances.Farthest, GameSettings.FarDistance);
            Assert.True(GameSettings.HideBodyInFirstPerson);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            GameSettings.ResetToDefaults();
        }
    }

    [Theory]
    [InlineData(LeafStyle.Fast)]
    [InlineData(LeafStyle.Balanced)]
    [InlineData(LeafStyle.Fancy)]
    public void EveryLeafStyleSurvivesASave(int style)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        try
        {
            GameSettings.ResetToDefaults();
            GameSettings.Leaves = style;
            GameSettings.Save(path);
            Assert.False(JsonNode.Parse(File.ReadAllText(path))!.AsObject().ContainsKey("FancyLeaves"));

            GameSettings.Leaves = style == LeafStyle.Fast ? LeafStyle.Fancy : LeafStyle.Fast;
            GameSettings.Load(path);
            Assert.Equal(style, GameSettings.Leaves);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            GameSettings.ResetToDefaults();
        }
    }

    [Theory]
    [InlineData(true, LeafStyle.Fancy)]
    [InlineData(false, LeafStyle.Fast)]
    public void AFileWithTheOldFancyLeavesSwitchLoadsTheMatchingStyle(bool fancy, int style)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        try
        {
            GameSettings.ResetToDefaults();
            // Off the preset, so the file holds a Custom selector and its own options count
            GameSettings.Bloom += 0.1f;
            GameSettings.Save(path);
            var file = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            file.Remove("Leaves");
            file["FancyLeaves"] = fancy;
            File.WriteAllText(path, file.ToJsonString());

            GameSettings.Leaves = LeafStyle.Balanced;
            Assert.True(GameSettings.Load(path));
            Assert.Equal(style, GameSettings.Leaves);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            GameSettings.ResetToDefaults();
        }
    }

    [Fact]
    public void TheClocksFaceRoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        try
        {
            GameSettings.ResetToDefaults();
            GameSettings.ClockShowsDisc = !GameSettings.ClockShowsDisc;
            var picked = GameSettings.ClockShowsDisc;
            GameSettings.Save(path);

            GameSettings.ResetToDefaults();
            Assert.NotEqual(picked, GameSettings.ClockShowsDisc);
            GameSettings.Load(path);
            Assert.Equal(picked, GameSettings.ClockShowsDisc);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            GameSettings.ResetToDefaults();
        }
    }

    [Fact]
    public void TheHiddenCompassKindsRoundTripAndAFileWithoutThemHidesNoMore()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        try
        {
            GameSettings.ResetToDefaults();
            GameSettings.ToggleCompassKind("waystone");
            GameSettings.ToggleCompassKind("death");
            GameSettings.Save(path);

            GameSettings.ResetToDefaults();
            Assert.Empty(GameSettings.HiddenCompassKinds);
            GameSettings.Load(path);
            Assert.True(GameSettings.HiddenCompassKinds.SetEquals(["waystone", "death"]));

            // A settings file from before the choice existed
            File.WriteAllText(path, "{}");
            GameSettings.ResetToDefaults();
            GameSettings.Load(path);
            Assert.Empty(GameSettings.HiddenCompassKinds);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            GameSettings.ResetToDefaults();
        }
    }

    [Fact]
    public void BrokenFileKeepsCurrentValues()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        try
        {
            File.WriteAllText(path, "{ not json");
            GameSettings.ResetToDefaults();
            GameSettings.WaterCaustics = 0.9f;
            GameSettings.Load(path);
            Assert.Equal(0.9f, GameSettings.WaterCaustics);

            GameSettings.Load(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json"));
            Assert.Equal(0.9f, GameSettings.WaterCaustics);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            GameSettings.ResetToDefaults();
        }
    }

    [Fact]
    public void OutOfRangeValuesClampOnLoad()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        try
        {
            GameSettings.ResetToDefaults();
            GameSettings.SunSize = -1000f;
            GameSettings.WaterCaustics = 1e9f;
            GameSettings.ResolutionIndex = 99;
            GameSettings.GuiScaleIndex = 99;
            GameSettings.ShadowQuality = 99;
            GameSettings.RenderScale = 99;
            GameSettings.FarDistance = 99;
            GameSettings.FloraPush = 99;
            GameSettings.Save(path);

            GameSettings.ResetToDefaults();
            GameSettings.Load(path);

            Assert.Equal(SettingsRows.SunSizeMin, GameSettings.SunSize);
            Assert.Equal(SettingsRows.WaterCausticsMax, GameSettings.WaterCaustics);
            Assert.Equal(GameSettings.Resolutions.Length - 1, GameSettings.ResolutionIndex);
            // Index 0 is Auto, so the last fixed entry is GuiScales.Length, not Length - 1.
            Assert.Equal(GameSettings.GuiScales.Length, GameSettings.GuiScaleIndex);
            Assert.Equal(GameSettings.GuiScales[^1], GameSettings.RequestedGuiScale);
            Assert.Equal(ShadowQualities.Ultra, GameSettings.ShadowQuality);
            Assert.Equal(RenderScales.Full, GameSettings.RenderScale);
            Assert.Equal(FarDistances.Farthest, GameSettings.FarDistance);
            Assert.Equal(FloraPushLevels.AllMobs, GameSettings.FloraPush);

            GameSettings.GuiScaleIndex = -5;
            GameSettings.Save(path);
            GameSettings.ResetToDefaults();
            GameSettings.GuiScaleIndex = 2;
            GameSettings.Load(path);
            Assert.Equal(0, GameSettings.GuiScaleIndex);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            GameSettings.ResetToDefaults();
        }
    }

    [Fact]
    public void RowsAreWellFormed()
    {
        Assert.NotEmpty(SettingsRows.All);
        foreach (var row in SettingsRows.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(row.Label));
            Assert.False(string.IsNullOrWhiteSpace(row.Section));
            switch (row)
            {
                case SliderRow s:
                    Assert.True(s.Min < s.Max);
                    break;
                case OptionsRow o:
                    Assert.NotEmpty(o.Options);
                    // Only a row with an unmatched label (the preset selector's Custom) may read -1
                    Assert.InRange(o.Get(), o.Unmatched == null ? 0 : -1, o.Options.Length - 1);
                    break;
            }
            Assert.False(string.IsNullOrWhiteSpace(SettingsRows.FormatValue(row)));
        }
    }
}
