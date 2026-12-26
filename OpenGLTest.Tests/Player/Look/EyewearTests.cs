using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>What is worn before the eyes: on which side, clear of the head, and what of it shows under a cap.</summary>
public sealed class EyewearTests
{
    public EyewearTests() => TestContent.EnsureLoaded();

    private static IEnumerable<LookStyle> Pieces => LookStyles.In(LookSlot.Eyewear).Where(style => style.Model != null);

    private static Vector3[] Points(PlayerRig.RigPart part, Matrix4x4 at) =>
        [.. PlayerRig.Bake(part, at).Item1.Select(vertex => vertex.Position)];

    // The points before the face, where the eyes are, and not those of a strap round the head
    private static Vector3[] BeforeTheFace(PlayerRig.RigPart part, Matrix4x4 at) =>
        [.. Points(part, at).Where(p => p.Z < LookStyle.CapCheeks)];

    [Fact]
    public void AOneEyedPieceLiesOnTheEyeItIsWornOn()
    {
        var oneEyed = Pieces.Where(style => style.OneEye).ToArray();
        Assert.NotEmpty(oneEyed);
        foreach (var style in oneEyed)
        {
            // The right side is +X. What a cap leaves is the piece without its strap
            var piece = style.UnderCap!;
            Assert.True(BeforeTheFace(piece, Matrix4x4.Identity).Average(p => p.X) > 0f, $"{style.Id} is not on the right eye");
            Assert.True(BeforeTheFace(piece, PlayerFigures.Mirror).Average(p => p.X) < 0f, $"{style.Id} mirrored is not on the left eye");
        }
    }

    [Fact]
    public void APieceForBothEyesIsTheSameOnBothSides()
    {
        foreach (var style in Pieces.Where(style => !style.OneEye))
        {
            var front = BeforeTheFace(style.Model!.Parts["Head"], Matrix4x4.Identity);
            Assert.All(front, p => Assert.Contains(front, q => Vector3.Distance(q, p with { X = -p.X }) < 0.001f));
        }
    }

    [Fact]
    public void NoEyewearSharesAPlaneWithTheHead()
    {
        var head = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath)).Parts["Head"];
        foreach (var style in Pieces)
        {
            var faces = CoplanarFaces.Of("the head", head, Matrix4x4.Identity)
                .Concat(CoplanarFaces.Of(style.Name, style.Model!.Parts["Head"], Matrix4x4.Identity)).ToArray();
            if (CoplanarFaces.Find(faces) is var (first, second))
                Assert.Fail($"{style.Id}: a face of {first.Part} lies in the plane of one of {second.Part}");
        }
    }

    [Fact]
    public void ACapLeavesOnlyWhatIsBeforeTheFace()
    {
        foreach (var style in Pieces)
        {
            Assert.NotNull(style.UnderCap);
            Assert.All(Points(style.UnderCap, Matrix4x4.Identity), p => Assert.True(p.Y <= LookStyle.CapBrow && p.Z <= LookStyle.CapCheeks,
                $"{style.Id} comes out of a cap at {p * 16f}"));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EyewearIsPutAwayUnderACapAndGoneUnderAMask(bool mask)
    {
        var piece = ItemRegistry.All.OfType<GearItem>()
            .First(g => g.Info is { Visible: true, Slot: GearSlot.Head } && g.Info.HidesFace == mask).Id;
        var armor = ArmorLook.FromWire([piece, 0, 0, 0, 0]);

        Assert.False(PlayerFigure.Shows(LookSlot.Eyewear, "Head", armor));
        Assert.True(PlayerFigure.Shows(LookSlot.Eyewear, "Head", ArmorLook.None));
        Assert.Equal(!mask, PlayerFigure.Shows(LookSlot.Nose, "Head", armor));
    }
}
