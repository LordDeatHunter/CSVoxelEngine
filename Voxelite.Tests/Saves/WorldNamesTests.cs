using System;
using System.IO;
using VoxelEngine.Saves;
using Xunit;

namespace VoxelEngine.Tests.Saves;

public sealed class WorldNamesTests
{
    [Fact]
    public void FreeNameIsReturnedUnchangedAndTakenNameNeverCollides()
    {
        Assert.Equal("Alpha", WorldNames.Unique("Alpha", ["Beta"]));

        string[] existing = ["Alpha"];
        var result = WorldNames.Unique("alpha", existing);
        Assert.DoesNotContain(existing, e => string.Equals(e, result, StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith("alpha", result, StringComparison.Ordinal);
    }

    [Fact]
    public void SlugIsAlwaysAValidSingleFolderName()
    {
        string[] inputs = ["../..\\evil:name?", "", "   ", "Ünïcode World", new string('a', 200)];
        var invalid = Path.GetInvalidFileNameChars();
        foreach (var input in inputs)
        {
            var slug = WorldNames.Slug(input);
            Assert.False(string.IsNullOrEmpty(slug), $"empty slug for '{input}'");
            Assert.True(slug.IndexOfAny(invalid) < 0, $"invalid file-name char in '{slug}'");
            Assert.DoesNotContain('/', slug);
            Assert.DoesNotContain('\\', slug);
            Assert.DoesNotContain("..", slug);
            Assert.True(slug.Length <= WorldNames.MaxSlugLength, $"'{slug}' is too long");

            var plain = slug;
            var unique = WorldNames.UniqueSlug(input, s => s == plain);
            Assert.NotEqual(plain, unique);
            Assert.True(unique.IndexOfAny(invalid) < 0);
        }
    }
}
