using System;
using System.Linq;
using VoxelEngine.UI;
using Xunit;

namespace VoxelEngine.Tests.UI;

/// <summary>The UI's overflow rule for a box of text (<see cref="TextBlock.Fit"/>): wrap, shrink, cut last.</summary>
public sealed class TextBlockTests
{
    // Width grows with length and with scale, like any real font
    private static float Mono(ReadOnlySpan<char> text, float scale) => text.Length * 10f * scale;

    private const float LineHeight = 20f;

    private static readonly string[] Texts =
    [
        "Craft", "Feed 6 more Cobblestone (0/6 fed)", "The Unreasonably Long Community Server Name",
        "Supercalifragilisticexpialidocious and then some more words to wrap", new string('x', 200),
    ];

    [Fact]
    public void TextThatFitsOnOneLineIsUntouched()
    {
        var fitted = TextBlock.Fit("Craft", 500f, 100f, 1f, LineHeight, Mono);
        Assert.Equal(["Craft"], fitted.Lines);
        Assert.Equal(1f, fitted.Scale);
        Assert.False(fitted.Truncated);
    }

    [Fact]
    public void EveryLineFitsTheWidthAndTheLinesFitTheHeight()
    {
        foreach (var text in Texts)
        foreach (var width in new[] { 60f, 150f, 400f })
        foreach (var height in new[] { 20f, 45f, 120f, float.PositiveInfinity })
        {
            var fitted = TextBlock.Fit(text, width, height, 1f, LineHeight, Mono);
            Assert.All(fitted.Lines, line => Assert.True(Mono(line, fitted.Scale) <= width + 1e-3f, line));
            if (!float.IsPositiveInfinity(height))
                Assert.True(fitted.Height <= Math.Max(height, fitted.LineHeight) + 1e-3f);
        }
    }

    [Fact]
    public void AnUnboundedBoxNeverShrinksOrCutsAndKeepsEveryCharacter()
    {
        foreach (var text in Texts)
        {
            var fitted = TextBlock.Fit(text, 150f, float.PositiveInfinity, 1f, LineHeight, Mono);
            Assert.Equal(1f, fitted.Scale);
            Assert.False(fitted.Truncated);
            Assert.Equal(text.Replace(" ", ""), string.Concat(fitted.Lines).Replace(" ", ""));
        }
    }

    [Fact]
    public void ABoxTooShortShrinksBeforeItCuts()
    {
        // Two lines at full size, but the box holds one line at full size and fits once shrunk
        var text = "abcdefgh ijkl";
        var fitted = TextBlock.Fit(text, 100f, 20f, 1f, LineHeight, Mono, minScaleShare: 0.5f);
        Assert.False(fitted.Truncated);
        Assert.True(fitted.Scale < 1f);
        Assert.True(fitted.Scale >= 0.5f);
    }

    [Fact]
    public void OnlyTheFloorCutsAndTheCutLineEndsInAnEllipsis()
    {
        var fitted = TextBlock.Fit(Texts[3], 120f, 40f, 1f, LineHeight, Mono, minScaleShare: 0.8f);
        Assert.True(fitted.Truncated);
        Assert.Equal(0.8f, fitted.Scale, 4);
        Assert.EndsWith(TextFit.Ellipsis, fitted.Lines[^1]);
        Assert.DoesNotContain(fitted.Lines.Take(fitted.Lines.Count - 1), line => line.EndsWith(TextFit.Ellipsis));
    }

    [Fact]
    public void ABoxShorterThanALineStillShowsOneLine()
    {
        var fitted = TextBlock.Fit("Some words here", 60f, 2f, 1f, LineHeight, Mono);
        Assert.Single(fitted.Lines);
    }

    [Fact]
    public void EmptyTextHasNoLines()
    {
        Assert.Empty(TextBlock.Fit("", 100f, 100f, 1f, LineHeight, Mono).Lines);
        Assert.Empty(TextBlock.Fit(null, 100f, 100f, 1f, LineHeight, Mono).Lines);
    }
}
