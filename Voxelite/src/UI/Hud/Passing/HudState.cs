using VoxelEngine.Entities;


namespace VoxelEngine.UI.Hud.Passing;

/// <summary>
/// Everything the HUD shows for a while and then lets go: the hotbar's name and pops, the toast line, the pickup rows, the
/// damage numbers and the hit marker. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class HudState
{
    private readonly World _world;

    /// <summary>The selected item's name over the hotbar, fed from the inventory's selection every frame.</summary>
    internal HotbarNameFade HotbarName { get; } = new();

    /// <summary>The hotbar's pickup pops and flying pickup icons, fed by <see cref="Simulation.DropPickup"/>.</summary>
    internal HotbarPickupPop HotbarPops { get; } = new();

    /// <summary>The floating damage numbers over struck mobs (see <see cref="DamageNumberPool"/>): from
    /// landed hits in singleplayer, from snapshot health drops on a client.</summary>
    internal DamageNumberPool DamageNumbers { get; } = new(MobConfig.DamageNumberCapacity);

    /// <summary>The HUD toast line (the day change, a first pickup, a full inventory), drawn while
    /// its alpha is above zero.</summary>
    public HudToast Toast { get; } = new();

    /// <summary>Tells the player what is new in their Field Guide.</summary>
    internal UI.Guide.DiscoveryNotices Discoveries { get; } = new();

    /// <summary>The bottom-right "+N (total)" rows of recent pickups.</summary>
    public PickupFeed PickupFeed { get; } = new();

    /// <summary>The crosshair's hit marker, shown where the hit-stop is requested
    /// (<see cref="Interaction.LeftClickAction"/>).</summary>
    internal HitMarker HitMarker { get; } = new();

    internal HudState(World world) => _world = world;

    /// <summary>Ages everything the HUD shows for a while; the singleplayer frame and a client's share it, so nothing fades
    /// in one and stays up in the other.</summary>
    internal void Update(float deltaTime)
    {
        HotbarPops.Update(_world.Inventory, deltaTime);
        HotbarName.Update(_world.Inventory, deltaTime);
        DamageNumbers.Update(deltaTime);
        if (Discoveries.Update(_world.Inventory) is { } found) Toast.Show(found);
        Toast.Update(deltaTime);
        PickupFeed.Update(deltaTime);
        _world.LocalPlayer.UpdateQuestToasts(deltaTime);
        HitMarker.Update(deltaTime);
    }
}
