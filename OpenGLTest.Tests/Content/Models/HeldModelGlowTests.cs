using System;
using System.Collections.Generic;
using System.IO;
using VoxelEngine.Content.Models;
using Xunit;

namespace VoxelEngine.Tests.Content.Models;

/// <summary>What of a held model glows: its own mask file when it has one, else its skin's bright texels.</summary>
public sealed class HeldModelGlowTests : IDisposable
{
    private const string Items = "assets/models/item/";
    private readonly string _folder = Directory.CreateTempSubdirectory("held-model-glow").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private string Copy(string model, string? glowFrom)
    {
        var path = Path.Combine(_folder, "model.bbmodel");
        File.Copy(Items + model, path);
        if (glowFrom != null) File.Copy(glowFrom, Path.Combine(_folder, "model" + HeldModel.GlowMaskExtension));
        return path;
    }

    [Fact]
    public void AMaskFileDecidesWhatGlowsHoweverBrightTheSkinIs()
    {
        var bySkin = HeldModel.Load(Copy("crystal_staff.bbmodel", null));
        var byMask = HeldModel.Load(Items + "crystal_staff.bbmodel");

        Assert.Equal(bySkin.TexturePixels, byMask.TexturePixels);
        // Bright metal glows by brightness alone, and stays dark once the mask leaves it out
        Assert.Contains(Texels(bySkin), i => bySkin.GlowMask[i] > 128 && byMask.GlowMask[i] == 0);
        Assert.Contains(Texels(byMask), i => byMask.GlowMask[i] > 128);
    }

    [Fact]
    public void AMaskThatDoesNotFitTheSkinIsRefused()
    {
        var path = Copy("crystal_staff.bbmodel", "assets/textures/items/crystal_staff.png");

        Assert.Throws<InvalidOperationException>(() => HeldModel.Load(path));
    }

    private static IEnumerable<int> Texels(HeldModel model)
    {
        for (var i = 0; i < model.GlowMask.Length; i += 4) yield return i;
    }
}
