using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Magic;
using VoxelEngine.Player;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// A right-click on an animal (<see cref="Taming.Decide"/>): feeding it its food, putting a saddle on or taking it off,
/// telling a pet to stay or follow, and getting on a saddled mount. It runs first in the right-click chain, for the
/// animal under the crosshair within <see cref="TamingConfig.MountReachBlocks"/>. Singleplayer and the server apply it;
/// a client only predicts the item it spends and shows its own refusals, and the server's replay of the
/// <see cref="Networking.NetIntentKind.Use"/> it raises decides (the roll that tames, the bond, the seat). Main thread.
/// </summary>
internal sealed class TamingInteraction(World world, bool clientMode)
{
    // The colors of a tame (a pink ring of hearts) and of a feeding that did not take (a small gray puff)
    private static readonly Vector3 TamedColor = new(1f, 0.45f, 0.6f);
    private static readonly Vector3 FedColor = new(0.7f, 0.7f, 0.7f);
    private const float TamedRingRadius = 0.9f;

    private readonly Random _roll = new();
    private ushort _saddleId;

    /// <summary>Gets on a mount the player is allowed to ride (set by the riding side; null refuses every mount).</summary>
    public Func<Animal, PlayerContext, bool>? Mount { get; set; }

    /// <summary>
    /// Runs the click on the animal <paramref name="player"/> aims at, if any: true when it claimed the click (the rest
    /// of the right-click chain is skipped, even for a refusal, so a date is not eaten while shown to a wild dragonfly).
    /// </summary>
    public bool TryUse(PlayerContext player, float maxDistance)
    {
        var animal = Aimed(player, MathF.Min(maxDistance, TamingConfig.MountReachBlocks));
        if (animal == null) return false;
        var held = player.Inventory.SelectedCount > 0 ? player.Inventory.SelectedBlockId : (ushort)0;
        // A client judges with the key its mirrors know it by, so it predicts the server's verdict
        var key = clientMode ? TameBond.MirrorKey(world.ClientMirror.SelfId) : player.Name;
        var kind = Taming.Decide(animal, held, held != 0 && held == SaddleId, player.IsSneaking, key);
        switch (kind)
        {
            case MobUseKind.None:
                return false;
            case MobUseKind.RefuseUntamed:
                Refuse(player, "It is not tame enough to wear a saddle");
                return true;
            case MobUseKind.RefuseNotYours:
                Refuse(player, "That animal answers to someone else");
                return true;
            case MobUseKind.Feed:
                SpendHeld(player.Inventory, player);
                if (!clientMode) Feed(animal, player);
                return true;
            case MobUseKind.Saddle:
                SpendHeld(player.Inventory, player);
                if (clientMode) return true;
                animal.Bond!.Saddled = true;
                world.Sounds.PlayAt("equip", animal.Position);
                return true;
            case MobUseKind.Unsaddle:
                // The client's copy gains the saddle with the server's inventory snapshot
                if (clientMode) return true;
                if (!player.Inventory.Add(SaddleId)) world.DropSpawner.SpawnAt(SaddleId, animal.Position);
                animal.Bond!.Saddled = false;
                world.Sounds.PlayAt("equip", animal.Position);
                return true;
            case MobUseKind.ToggleStay:
                if (clientMode)
                {
                    if (player.Camera != null) world.Toast.Show(animal.Bond!.Staying ? "Following you" : "Staying here");
                    return true;
                }
                animal.Bond!.Staying = !animal.Bond.Staying;
                if (player.Camera != null) world.Toast.Show(animal.Bond.Staying ? "Staying here" : "Following you");
                return true;
            case MobUseKind.Mount:
                return clientMode || Mount?.Invoke(animal, player) == true;
            default:
                return false;
        }
    }

    // A feeding on the authoritative side: the roll that tames, its feedback for everyone
    private void Feed(Animal animal, PlayerContext player)
    {
        var head = animal.Position + new Vector3(0f, animal.BodyHalfHeight, 0f);
        world.Sounds.PlayAt("eat", head);
        switch (Taming.Feed(animal, _roll.NextSingle(), player.Name))
        {
            case FeedResult.Tamed:
                world.SpellFx.Emit(SpellFx.Ring(head, TamedRingRadius, TamedColor));
                world.SpellFx.Emit(SpellFx.Impact(head, TamedColor));
                if (player.Camera != null) world.Toast.Show($"Tamed the {animal.LabelName}");
                break;
            case FeedResult.Mended:
                world.SpellFx.Emit(SpellFx.Impact(head, TamedColor));
                break;
            default:
                world.SpellFx.Emit(SpellFx.Impact(head, FedColor));
                break;
        }
    }

    // A refusal: only the clicking player hears of it (a client shows its own, the server's replay shows nothing)
    private void Refuse(PlayerContext player, string text)
    {
        if (player.Camera != null) world.Toast.Show(text);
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
        var picked = EntityLookLabel.Pick(Tameable(world.Mobs), player.Eye, player.ViewDirection, reach,
            world.GetChunkManager());
        return picked as Animal;
    }

    private readonly List<Mob> _tameable = [];

    private List<Mob> Tameable(IReadOnlyList<Mob> mobs)
    {
        _tameable.Clear();
        for (var i = 0; i < mobs.Count; i++)
            if (mobs[i] is Animal { IsDying: false } animal && animal.Type.Tame != null && !animal.IsRidden)
                _tameable.Add(animal);
        return _tameable;
    }
}
