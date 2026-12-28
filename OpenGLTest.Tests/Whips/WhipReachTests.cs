using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Whips;
using Xunit;

namespace VoxelEngine.Tests.Whips;

/// <summary>The drawn lash against the range its blow has.</summary>
public sealed class WhipReachTests
{
    [Theory]
    [InlineData("hide_whip")]
    [InlineData("rimesteel_whip")]
    [InlineData("stormlash")]
    public void TheDrawnLashEndsWhereTheBlowReachesAndNeverPastIt(string id)
    {
        TestContent.EnsureLoaded();
        const float dt = 1f / 60f, yaw = -90f, slack = 0.05f;
        var item = ContentRegistry.RequireItem(id);
        var whip = item.Whip!;
        var eye = new Vector3(0f, 100f, 0f);
        var pieces = new List<WhipPiece>();
        foreach (var firstPerson in new[] { true, false })
        foreach (var pitch in new[] { -60f, 0f, 30f })
        {
            var player = new PlayerModel { HoldingItem = true };
            var chain = new WhipChain();
            var end = eye + Vector3Utils.FromYawPitch(yaw, pitch) * whip.Range;
            var cracked = false;
            player.Whip.Raise(whip);
            for (var t = 0f; t < whip.CycleSeconds + WhipConfig.GatherSeconds; t += dt)
            {
                if (t >= whip.FullSeconds && player.Whip.Phase == WhipPhase.Raised) player.Whip.Lash(whip);
                player.Update(dt, 0f);
                var back = firstPerson ? player.FirstPersonBack : 0f;
                var hold = WhipLash.HoldOf(item, HeldItemPose.SpriteMatrix(player, item, eye, yaw, pitch, back),
                    player.GetHandAnchorMatrix(eye, yaw, back, pitch).Translation, eye, player.DrawnBodyYaw(yaw),
                    firstPerson ? 1f : 0f);
                var cue = chain.Update(dt, player.Whip, whip, hold, end, null);
                WhipShape.Lay(chain.Points, whip, eye, pieces);
                // The tip's model is drawn at its own scale, its point toward +Y
                var tip = Vector3.Transform(new Vector3(0f, whip.TipLength / WhipShape.FittingScale, 0f), pieces[^1].Frame);
                Assert.InRange(Vector3.Distance(eye, tip), 0f, whip.Range + slack);
                foreach (var point in chain.Points)
                    Assert.InRange(Vector3.Distance(eye, point), 0f, whip.Range + slack);
                if (cue != WhipCue.Crack) continue;
                cracked = true;
                Assert.InRange(Vector3.Distance(end, tip), 0f, 0.2f);
            }
            Assert.True(cracked);
        }
    }
}
