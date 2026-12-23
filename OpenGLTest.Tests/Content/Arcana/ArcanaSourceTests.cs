using VoxelEngine.Tests.Support;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Content.Arcana;

public class ArcanaSourceTests(ITestOutputHelper output)
{
    [Fact]
    public void Coverage_report()
    {
        TestContent.EnsureLoaded();
        output.WriteLine(ArcanaCoverageReport.Build());
    }
}
