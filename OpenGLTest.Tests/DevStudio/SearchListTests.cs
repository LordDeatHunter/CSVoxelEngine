using VoxelEngine.DevStudio.Widgets;
using Xunit;

namespace VoxelEngine.Tests.DevStudio;

/// <summary>The search behind every section's list (<see cref="SearchList"/>): a query matches a display name or a content
/// key ignoring case, and what stays visible still says which entry it is.</summary>
public sealed class SearchListTests
{
    private static SearchList List() => new([("Oak Log", "oak_log"), ("Stamp Mill", "stamp_mill"), ("Old Oak", "elder")]);

    [Fact]
    public void AQueryMatchesTheNameOrTheKeyIgnoringCaseAndKeepsTheEntriesIndices()
    {
        var list = List();
        list.SetQuery("OAK");
        Assert.Equal([0, 2], list.Visible);
        list.SetQuery("stamp_");
        Assert.Equal([1], list.Visible);
        list.SetQuery("eld");
        Assert.Equal([2], list.Visible);
    }

    [Fact]
    public void ABlankQueryShowsEverythingAndAnUnknownOneNothing()
    {
        var list = List();
        list.SetQuery("no such thing");
        Assert.Empty(list.Visible);
        list.SetQuery("   ");
        Assert.Equal([0, 1, 2], list.Visible);
        Assert.Equal("", list.Query);
    }
}
