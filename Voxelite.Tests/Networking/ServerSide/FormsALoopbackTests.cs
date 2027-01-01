using System;
using System.Diagnostics;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The spell forms of forms-a over a loopback server with two clients.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FormsALoopbackTests : IDisposable
{
    private readonly CastingServer _s = new();

    public void Dispose() => _s.Dispose();

    private static Vector3 AimAt(ServerPlayer player, Mob mob) =>
        Vector3.Normalize(mob.Position + new Vector3(0f, 0.3f, 0f) - player.Position);

    // Sends the cast intent, as a held button does, until `done`
    private void CastUntil(NetworkClient client, ServerPlayer player, Mob target, Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 60)
        {
            _s.Send(client, WorldIntent.Cast(player.Position, AimAt(player, target), 0));
            _s.Tick();
        }
        Assert.True(done(), what);
    }

    [Theory]
    [InlineData("metal:_,_,_,_", SpellBodyShape.Shard)]
    [InlineData("frost:_,_,_,_", SpellBodyShape.Spike)]
    public void AFormCastOnceHurtsAMobOnTheServerAndTheWatcherIsShownItsBodies(string circle, SpellBodyShape shape)
    {
        using var watcher = _s.Connect("Watcher");
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        var reading = CastingServer.Bind(mage, circle);
        var slime = _s.Spawn(mage, 4f, size: 6);
        var health = slime.Health;
        var watching = _s.InboxOf(watcher);

        CastUntil(client, mage, slime, () => slime.Health < health, "the form never hurt the slime");
        // What the watcher draws them with is the spell's own look
        SpellBodyView shown = default;
        CastUntil(client, mage, slime, () =>
        {
            var at = watching.Bodies.FindIndex(b => b.Shape == shape);
            if (at >= 0) shown = watching.Bodies[at];
            return at >= 0;
        }, $"the watcher was never shown a {shape}");
        Assert.Equal(SpellLook.SpriteOf(reading), shown.Sprite);
        Assert.True(Vector3.Distance(SpellLook.ColorOf(reading), shown.ColorSrgb) < 0.01f);
        Assert.True(shown.Radius > 0f);

        // And they go again for it when the casting stops
        _s.TickUntil(() => watching.Bodies.Count == 0, "the watcher still holds bodies after the casting stopped", 30);
    }
}
