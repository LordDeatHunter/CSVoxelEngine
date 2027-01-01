using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Magic;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// A right-click on an animal (<see cref="Taming.Decide"/>): feeding it its food, putting a saddle on or taking it off,
/// telling a pet to stay or follow, giving a mount chests to carry, opening them or taking them off, and getting on a
/// saddled mount (any free seat it may take, <see cref="Taming.SeatFor"/>). It runs first in the right-click chain, for the
/// animal under the crosshair within <see cref="TamingConfig.MountReachBlocks"/>. Singleplayer and the server apply it;
/// a client only predicts the item it spends and shows its own refusals, and the server's replay of the
/// <see cref="Networking.NetIntentKind.Use"/> it raises decides (the roll that tames, the bond, the seat). Main thread.
/// </summary>
internal sealed class TamingInteraction(World world, bool clientMode)
{
    // The colors of a tame (a pink ring of hearts) and of a feeding that did not take or a scare (a small gray puff)
    private static readonly Vector3 TamedColor = new(1f, 0.45f, 0.6f);
    private static readonly Vector3 FedColor = new(0.7f, 0.7f, 0.7f);
    private const float TamedRingRadius = 0.9f;

    private readonly Random _roll = new();
    private ushort _saddleId;

    /// <summary>Gets on a mount the player is allowed to ride (set by the riding side; null refuses every mount).</summary>
    public Func<Animal, PlayerContext, bool>? Mount { get; set; }

    /// <summary>Whether a player is in the group of the player called by the given name (set by a server from its groups
    /// and by a client from its own; null, as in singleplayer, is never).</summary>
    public Func<string, PlayerContext, bool>? InGroupOf { get; set; }

    /// <summary>Whether <paramref name="player"/> may steer the mount of <paramref name="bond"/>: its owner and everybody in
    /// the owner's group, online or not.</summary>
    public bool MaySteer(TameBond bond, PlayerContext player) => bond.IsOwnedBy(KeyOf(player)) || InGroup(bond, player);

    /// <summary>Whether <paramref name="player"/> may milk the animal of <paramref name="bond"/>: whoever may steer it.</summary>
    public bool MayHandle(TameBond bond, PlayerContext player) => MaySteer(bond, player);

    /// <summary>What the newest <see cref="TryUse"/> decided (<see cref="MobUseKind.None"/> when it found no animal). A
    /// held button must not repeat a saddle going on or off, or a ride: the input stops the hold on those.</summary>
    public MobUseKind LastUse { get; private set; }

    /// <summary>The chests the newest click asked to open (<see cref="TameBond.ChestId"/>), 0 for none: the local player's
    /// panel opens on them, the click itself changes nothing.</summary>
    public int ChestsClicked { get; private set; }

    /// <summary>
    /// Whether a right-click by <paramref name="player"/> now would take a saddle off (or be refused for a rider on it):
    /// a crouched click on a saddled mount comes before every other use of the button, even a held rod's or book's.
    /// </summary>
    public bool ClaimsSaddleClick(PlayerContext player, float maxDistance)
    {
        if (!player.IsSneaking) return false;
        var animal = Aimed(player, MathF.Min(maxDistance, TamingConfig.MountReachBlocks));
        return animal != null && Decide(animal, player) is MobUseKind.Unsaddle or MobUseKind.RefuseRidden
            or MobUseKind.RefuseNotYours or MobUseKind.Unpack or MobUseKind.RefusePacked;
    }

    /// <summary>
    /// Runs the click on the animal <paramref name="player"/> aims at, if any: true when it claimed the click (the rest
    /// of the right-click chain is skipped, even for a refusal, so a date is not eaten while shown to a wild dragonfly).
    /// </summary>
    public bool TryUse(PlayerContext player, float maxDistance)
    {
        LastUse = MobUseKind.None;
        ChestsClicked = 0;
        var animal = Aimed(player, MathF.Min(maxDistance, TamingConfig.MountReachBlocks));
        if (animal == null) return false;
        var kind = LastUse = Decide(animal, player);
        switch (kind)
        {
            case MobUseKind.None:
                return false;
            case MobUseKind.RefuseUntamed:
                Refuse(player, "It is not tame enough to carry anything");
                return true;
            case MobUseKind.RefuseNotYours:
                Refuse(player, "That animal answers to someone else");
                return true;
            case MobUseKind.RefuseRidden:
                Refuse(player, "Not while somebody sits on it");
                return true;
            case MobUseKind.RefuseFierce:
                Refuse(player, "It will not eat from a hand while it has any fight left");
                return true;
            case MobUseKind.RefusePacked:
                Refuse(player, "Empty the chests first");
                return true;
            case MobUseKind.OpenChests:
                ChestsClicked = animal.Bond!.ChestId;
                return true;
            case MobUseKind.Pack:
                SpendHeld(player.Inventory, player);
                if (clientMode) return true;
                animal.Bond!.Chests = new ChestState(animal.Type.Mount!.Chests!.Slots);
                world.Sounds.PlayAt("equip", animal.Position);
                return true;
            case MobUseKind.Unpack:
                // The client's copy gains the chest with the server's inventory snapshot
                if (clientMode) return true;
                animal.Bond!.Chests = null;
                GiveBack(player, animal.Type.Mount!.Chests!.Item);
                world.Sounds.PlayAt("equip", animal.Position);
                return true;
            case MobUseKind.Feed:
                SpendHeld(player.Inventory, player);
                if (!clientMode) Feed(animal, player);
                return true;
            case MobUseKind.Saddle:
                SpendHeld(player.Inventory, player);
                if (clientMode) return true;
                animal.Bond!.Saddles++;
                world.Sounds.PlayAt("equip", animal.Position);
                return true;
            case MobUseKind.Unsaddle:
                // The client's copy gains it with the server's inventory snapshot
                if (clientMode) return true;
                GiveBack(player, SaddleId);
                animal.Bond!.Saddles--;
                world.Sounds.PlayAt("equip", animal.Position);
                return true;
            case MobUseKind.ToggleStay:
                if (clientMode)
                {
                    if (player.Camera != null) world.Hud.Toast.Show(animal.Bond!.Staying ? "Following you" : "Staying here");
                    return true;
                }
                animal.Bond!.Staying = !animal.Bond.Staying;
                if (player.Camera != null) world.Hud.Toast.Show(animal.Bond.Staying ? "Staying here" : "Following you");
                return true;
            case MobUseKind.Mount:
                return clientMode || Mount?.Invoke(animal, player) == true;
            default:
                return false;
        }
    }

    private bool InGroup(TameBond bond, PlayerContext player) => InGroupOf?.Invoke(bond.OwnerName, player) == true;

    // A client judges with the key its mirrors know it by, so it predicts the server's verdict
    private string KeyOf(PlayerContext player) =>
        clientMode ? TameBond.MirrorKey(world.ClientMirror.SelfId) : player.Name;

    // The rules' verdict for this player's click
    private MobUseKind Decide(Animal animal, PlayerContext player)
    {
        var held = player.Inventory.SelectedCount > 0 ? player.Inventory.SelectedBlockId : (ushort)0;
        return Taming.Decide(animal, held, held != 0 && held == SaddleId, player.IsSneaking, KeyOf(player),
            animal.Bond is { } bond && InGroup(bond, player), MountChests.AimedAt(animal, player.Eye, player.ViewDirection));
    }

    // What came off the animal goes to whoever took it off, or lies at their feet when they have no room
    private void GiveBack(PlayerContext player, ushort item)
    {
        if (!player.Inventory.Add(item)) world.DropSpawner.SpawnAt(item, player.Eye - new Vector3(0f, Camera.EyeHeight, 0f));
    }

    // A feeding on the authoritative side: the roll that tames, its feedback for everyone
    private void Feed(Animal animal, PlayerContext player)
    {
        var head = animal.Position + new Vector3(0f, animal.BodyHalfHeight, 0f);
        world.Sounds.PlayAt("eat", head);
        switch (Taming.Feed(animal, _roll.NextSingle(), player.Name))
        {
            case FeedResult.Tamed:
                player.Quests?.OnTamed(animal.Type.Name);
                world.SpellFx.Emit(SpellFx.Ring(head, TamedRingRadius, TamedColor));
                world.SpellFx.Emit(SpellFx.Impact(head, TamedColor));
                if (player.Camera != null) world.Hud.Toast.Show($"Tamed the {animal.LabelName}");
                break;
            case FeedResult.Mended:
                world.SpellFx.Emit(SpellFx.Impact(head, TamedColor));
                break;
            default:
                world.SpellFx.Emit(GrayPuff(animal));
                break;
        }
    }

    /// <summary>The small gray puff over a wild animal that ate and is still wild, or that was spooked.</summary>
    internal static SpellFx GrayPuff(Animal animal) =>
        SpellFx.Impact(animal.Position + new Vector3(0f, animal.BodyHalfHeight, 0f), FedColor);

    // A refusal: only the clicking player hears of it (a client shows its own, the server's replay shows nothing)
    private void Refuse(PlayerContext player, string text)
    {
        if (player.Camera != null) world.Hud.Toast.Show(text);
    }

    // Spends the item in hand (a creative player keeps it): a stack loses one, an instance (a saddle) goes whole
    private static void SpendHeld(Inventory inventory, PlayerContext player)
    {
        if (player.IsCreative) return;
        if (inventory.SelectedToolInstance is var instance and not 0) inventory.RemoveTool(instance);
        else inventory.ConsumeSelected();
    }

    private ushort SaddleId => _saddleId != 0 ? _saddleId : _saddleId = ContentRegistry.RequireItem(MountItems.SaddleItem).Id;

    // The tameable animal the player's crosshair rests on, nearer than any block in the way
    private Animal? Aimed(PlayerContext player, float reach)
    {
        // A ridden mount has no aim point (no blow lands on it), but a click may still find it: a seat behind is free
        var picked = EntityLookLabel.Pick(Tameable(world.Mobs, player), player.Eye, player.ViewDirection, reach,
            world.GetChunkManager(), needsAimPoint: false);
        return picked as Animal;
    }

    private readonly List<Mob> _tameable = [];

    // Every tameable animal but the one the clicker sits on (a rider's crosshair would rest on its own mount)
    private List<Mob> Tameable(IReadOnlyList<Mob> mobs, PlayerContext player)
    {
        _tameable.Clear();
        var self = clientMode ? world.ClientMirror.SelfId : player.Camera != null ? 0 : player.PlayerId;
        for (var i = 0; i < mobs.Count; i++)
            if (mobs[i] is Animal { IsDying: false } animal && animal.Type.Tame != null
                && (animal.Bond is not { } bond || bond.SeatOf(self) < 0))
                _tameable.Add(animal);
        return _tameable;
    }
}
