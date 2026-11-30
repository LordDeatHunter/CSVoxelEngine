using System.Linq;
using System.Reflection;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI;

/// <summary>The header icon table names content that exists, so no header silently loses its icon to a rename.</summary>
public sealed class HeaderIconsTests
{
    public HeaderIconsTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryHeaderIconNamesARegisteredBlockOrItem()
    {
        var names = typeof(HeaderIcons).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Concat(HeaderIcons.Sections.Values);
        foreach (var name in names)
            Assert.NotEqual(0, HeaderIcons.IdOf(name));
    }

    [Fact]
    public void EverySettingsSectionHasAnIcon()
    {
        foreach (var section in SettingsRows.Columns.SelectMany(c => c))
            Assert.True(HeaderIcons.Sections.ContainsKey(section), section);
    }
}
