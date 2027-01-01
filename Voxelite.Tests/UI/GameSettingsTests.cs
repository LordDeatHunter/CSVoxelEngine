using System.IO;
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
            GameSettings.WindowMode = WindowMode.Fullscreen;
            GameSettings.Save(path);

            GameSettings.ResetToDefaults();
            Assert.Equal(WaterRenderConfig.WaterNormalScale, GameSettings.WaterWaves);
            GameSettings.Load(path);

            Assert.Equal(3.5f, GameSettings.WaterWaves);
            Assert.Equal(RendererKind.Vulkan, GameSettings.Renderer);
            Assert.Equal(WindowMode.Fullscreen, GameSettings.WindowMode);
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
}
