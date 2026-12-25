using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Magic;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Tests.Magic;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The Lost Garden's rewards over the wire, on a loopback server: the vine whip's strike is the server's to deal (worn,
/// paced, poisoning), an open glider is the server's to accept (worn, holding the fall and the hands, shown to the
/// others), one shot of the antler bow costs one arrow and flies as many as the bow says, and the living staff casts its
/// favorite aspect at its own price.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenRewardServerTests : IDisposable
{
    private const float Step = (float)NetworkConfig.NetPlayerStateSeconds;
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    private static ushort Wear(ServerPlayer player, string item)
    {
        var id = ContentRegistry.RequireItem(item).Id;
        Assert.True(player.Inventory.Add(id));
        Assert.True(player.Inventory.Equipment.TryEquipAuto(
            player.Inventory.GearEntries().Last(entry => entry.ItemId == id).InstanceId));
        return id;
    }

    private static void SendState(NetworkClient client, Vector3 eye, bool gliding)
    {
        using var writer = new PacketWriter(NetMessage.PlayerState);
        writer.Write(eye).Write(0f).Write(0f).Write((byte)NetPlayerFlags.Airborne).Write(0).Write((byte)0).Write(float.NaN)
            .Write((byte)0);
        GrappleNetCodec.Write(writer, GrappleLook.None);
        writer.Write((byte)(gliding ? 1 : 0));
        client.Send(writer.ToArray());
    }

    private bool Answer(NetworkClient client, WorldIntent intent)
    {
        _server.Send(client, intent);
        var inbox = _server.InboxOf(client);
        var seq = inbox.Seq;
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), $"no answer to {intent.Kind}");
        return inbox.Results[seq];
    }

    // Puts the player in the open air over the floor, its client reporting it there
    private Vector3 Lift(NetworkClient client, ServerPlayer player, float blocks)
    {
        var eye = new Vector3(player.Position.X, _server.FloorY + 1f + Camera.EyeHeight + blocks, player.Position.Z);
        var chunks = _server.World.GetChunkManager();
        _server.TickUntil(() => PlayerBodyProbe.IsKnown(eye, chunks), "the air over the floor to load");
        SendState(client, player.Position, false);
        _server.Tick(Step);
        player.Teleport(eye);
        return eye;
    }

    // Reports the eye, the glider open or not, and waits until the server has taken it. The wait barely moves the server's
    // clock, so a packet that takes a while never reads as a client gone silent
    private void Report(NetworkClient client, ServerPlayer player, Vector3 eye, bool gliding)
    {
        SendState(client, eye, gliding);
        _server.Tick(Step);
        var waited = Stopwatch.StartNew();
        while (player.Position != eye && waited.Elapsed.TotalSeconds < 10) _server.Tick(0.0005);
        Assert.Equal(eye, player.Position);
    }

    [Fact]
    public void TheWhipsStrikeIsTheServersToDealToTheMobOnItsLineAndIsPaced()
    {
        var (client, player) = _server.Mage("Reaver");
        _server.ClearMobs();
        var mob = _server.Spawn(player, 6f, entity: "yeti");
        WorldIntent Strike() => WorldIntent.HookStrike(player.Position,
            Vector3.Normalize(mob.Position - GrappleRules.Hand(player.Position)));

        var before = mob.Health;
        Assert.False(Answer(client, Strike()), "a strike without the whip");
        Wear(player, "grappling_hook");
        Assert.False(Answer(client, Strike()), "a plain hook struck");
        Assert.Equal(before, mob.Health);

        Assert.True(player.Inventory.Equipment.TryEquipAuto(AddWhip(player)));
        Assert.True(Answer(client, Strike()));
        Assert.True(mob.Health < before);
        Assert.True(mob.Effects.IsActive(StatusEffectRegistry.Require("poison")));
        // The next blow has to wait for the next throw
        Assert.False(Answer(client, Strike()), "a second strike at once");
    }

    private static int AddWhip(ServerPlayer player)
    {
        var id = ContentRegistry.RequireItem("vine_whip").Id;
        Assert.True(player.Inventory.Add(id));
        return player.Inventory.GearEntries().Last(entry => entry.ItemId == id).InstanceId;
    }

    [Fact]
    public void AWornGliderIsAcceptedShownToTheOthersAndTakesTheHands()
    {
        var (client, pilot) = _server.Mage("Pilot");
        var watcher = _server.InboxOf(_server.Connect("Watcher"));
        var glider = Wear(pilot, "leaf_glider");
        var eye = Lift(client, pilot, 12f);
        for (var i = 0; i < 20; i++)
        {
            eye += new Vector3(12f, -3f, 0f) * Step;
            Report(client, pilot, eye, gliding: true);
        }
        Assert.True(pilot.Glide.IsOpen);
        Assert.Equal(0, _server.InboxOf(client).GlideRefusals);
        SendState(client, eye, true);
        _server.TickUntil(() => watcher.ListedGlider.GetValueOrDefault("Pilot") == glider, "the watcher to see the glider", 10);
        Assert.False(Answer(client, WorldIntent.Throw(pilot.Position, Vector3.UnitX, 1f)), "a throw from taken hands");

        SendState(client, pilot.Position, false);
        _server.TickUntil(() => watcher.ListedGlider.GetValueOrDefault("Pilot") == 0, "the watcher to see it folded", 10);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyAGliderThatIsWornHoldsTheFall(bool worn)
    {
        var (client, pilot) = _server.Mage("Pilot");
        if (worn) Wear(pilot, "leaf_glider");
        var eye = Lift(client, pilot, 14f);
        Report(client, pilot, eye - new Vector3(0f, 0.1f, 0f), gliding: true);
        var health = pilot.Status.Health;
        var ground = _server.FloorY + 1f + Camera.EyeHeight;
        eye.Y -= 0.1f;
        while (eye.Y > ground)
        {
            eye.Y = MathF.Max(ground, eye.Y - 12f * Step);
            Report(client, pilot, eye, gliding: eye.Y > ground);
        }
        Assert.Equal(worn, pilot.Status.Health >= health);
        if (worn) Assert.Equal(0, _server.InboxOf(client).GlideRefusals);
        else _server.TickUntil(() => _server.InboxOf(client).GlideRefusals > 0, "the refusal to arrive", 10);
    }

    [Fact]
    public void TheServerChargesTheLivingStaffLessForItsFavoriteThanAPlainStaff()
    {
        var (_, mage) = _server.SurvivalMage("Mage");
        var favorite = StaffFixture.Staff("living_staff").Arcana!.Favorite!;
        float Price()
        {
            CastingServer.Bind(mage, favorite + ":_,_,_,_");
            mage.Status.Mana.Restore(10000f);
            var before = mage.Status.Mana.Current;
            Assert.Equal(CastVerdict.Cast, _server.Cast(mage, _server.Ahead(mage, 6f)));
            return before - mage.Status.Mana.Current;
        }

        var plain = Price();
        StaffFixture.Hold(mage.Inventory, "living_staff", out _, out _);
        var favored = Price();
        Assert.True(favored > 0f, "the favorite cost nothing");
        Assert.True(favored < plain, $"the favorite cost {favored}, elsewhere {plain}");
    }

    [Fact]
    public void OneShotOfTheAntlerBowCostsOneArrowAndFliesTheWholeVolley()
    {
        var (client, archer) = _server.Mage("Archer");
        archer.Creative = false;
        var bow = ContentRegistry.RequireItem("antler_bow");
        var inventory = archer.Inventory;
        Assert.True(inventory.Add(bow.Id));
        Assert.True(inventory.PickBlock(bow.Id));
        var volley = bow.Bow!;
        var arrow = volley.AmmoId;
        Assert.True(inventory.Add(arrow));
        Assert.True(Answer(client, WorldIntent.Shoot(archer.Position, Vector3.UnitY, 1f, offhand: false)));
        Assert.Equal(0, inventory.CountFor(arrow));
        var inbox = _server.InboxOf(client);
        _server.TickUntil(() => inbox.Entities.Count(e => e.Kind == NetEntityKind.Projectile && e.ItemId == arrow)
                                == volley.Arrows, "both arrows in the archer's own snapshot", 5);
    }
}
