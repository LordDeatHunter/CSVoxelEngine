using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>What is worn under everything else (<see cref="LookStyles.Underwear"/>) is always on, whatever is picked over it.</summary>
public sealed class UnderwearTests
{
    private static readonly PlayerRig Body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));

    public UnderwearTests() => TestContent.EnsureLoaded();

    // Every style of a slot, and one only a later build has
    private static IEnumerable<string> Picks(LookSlot slot) => LookStyles.In(slot).Select(style => style.Id).Append("from_the_future");

    // The texels a character's own skin shows on: those that change with its color
    private static bool[] SkinShows(PlayerLook look)
    {
        var pale = LookSkin.Paint(Body, look.With(LookColor.Skin, new Rgba(240, 220, 200)));
        var dark = LookSkin.Paint(Body, look.With(LookColor.Skin, new Rgba(70, 50, 40)));
        return [.. Enumerable.Range(0, pale.Length / 4).Select(texel => !pale.AsSpan(texel * 4, 4).SequenceEqual(dark.AsSpan(texel * 4, 4)))];
    }

    private static int[] Covered(LookStyle style) =>
        [.. Enumerable.Range(0, style.Paint!.Pixels.Length / 4).Where(texel => style.Paint.Pixels[texel * 4 + 3] == byte.MaxValue)];

    [Fact]
    public void AFemaleCharacterWearsHerTopUnderAnyShirtOrNone()
    {
        var female = PlayerLook.Default.With(BodyType.Female);
        var top = Covered(LookStyles.Underwear(female, LookSlot.Shirt)!);
        foreach (var shirt in Picks(LookSlot.Shirt))
        {
            var shows = SkinShows(female.With(LookSlot.Shirt, shirt));
            Assert.All(top, texel => Assert.False(shows[texel], $"skin shows through {shirt}"));
        }
    }

    [Theory]
    [InlineData(BodyType.Male)]
    [InlineData(BodyType.Female)]
    public void EveryoneWearsShortsUnderAnyPants(BodyType body)
    {
        var look = PlayerLook.Default.With(body);
        var shorts = Covered(LookStyles.Underwear(look, LookSlot.Pants)!);
        Assert.NotEmpty(shorts);
        foreach (var pants in Picks(LookSlot.Pants))
        {
            var shows = SkinShows(look.With(LookSlot.Pants, pants));
            Assert.All(shorts, texel => Assert.False(shows[texel], $"skin shows through {pants}"));
        }
    }

    [Fact]
    public void TheTopCoversAllOfTheBust()
    {
        var shape = new TorsoShape(BodyType.Female, PlayerLook.MaxBust);
        var torso = Body.Parts["Torso"];
        var top = LookStyles.Underwear(PlayerLook.Default.With(BodyType.Female), LookSlot.Shirt)!.Paint!;
        var full = (from cube in shape.Lay(torso).Cubes
            from face in cube.Polygons!
            from i in Enumerable.Range(0, face.Positions.Length)
            let point = face.Positions[i] + torso.Pivot
            where point.Z < 0f && shape.SwellAt(point.X, point.Y) > shape.ChestDepth / 2f
            select face.Uvs[i]).ToArray();
        Assert.NotEmpty(full);
        Assert.All(full, uv =>
            Assert.Equal(byte.MaxValue, top.Pixels[((int)(uv.Y * top.Height) * top.Width + (int)(uv.X * top.Width)) * 4 + 3]));
    }
}
