using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Particles;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Player.Guard;

/// <summary>
/// The local player's side of the guard: a held right-click raises it (<see cref="Begin"/>, from the input when
/// nothing in the main hand claimed the click) and letting go lowers it (<see cref="End"/>); each frame it follows what
/// is in hand (<see cref="Update"/>) and plays every block the guard counted once: the item's sound, sparks off the
/// guard, a jolt of the view and, where the world is authoritative (singleplayer), the guarding item's wear. A client's
/// blocks are its server's, mirrored into the same guard (<see cref="PlayerGuard.MirrorBlock"/>), so they play here
/// too; the server wears the item there. Owned by <see cref="LocalPlayer"/>.
/// </summary>
internal sealed class LocalGuard(World world, PlayerHealth health, BlockDebrisSystem debris, bool authoritative)
{
    private int _blocksPlayed;
    private bool _wasRaised;
    private bool _wasBroken;

    private PlayerGuard Guard => health.Guard;
    private Inventory Inventory => world.Inventory;
    private Camera Camera => world.Camera;

    /// <summary>Whether the button holds the guard (raised, coming up, or spent until the button is released).</summary>
    internal bool Held => Guard.State != GuardState.Lowered;

    /// <summary>Whether the free modes (creative, flight) pay nothing for the guard.</summary>
    private bool Free => Camera.IsCreative || Camera.IsFlying;

    /// <summary>A right-click press nothing else claimed: raises whatever guards (a shield first, else a sword).</summary>
    internal void Begin()
    {
        if (GuardRules.SourceOf(Inventory, out var offhand) is not { } source) return;
        Guard.Raise(source, offhand, health.Stamina, Free);
    }

    /// <summary>The button came up, or a panel or menu took the input: the guard drops.</summary>
    internal void End() => Guard.Lower();

    /// <summary>Follows what is in hand and plays each new block once.</summary>
    internal void Update(float deltaTime)
    {
        Guard.Update(deltaTime, GuardRules.SourceOf(Inventory, out _));
        // A guard that just broke (the pool ran out under it) jolts the view harder, so it is felt, not guessed
        var broken = Guard.State == GuardState.Spent;
        if (broken && !_wasBroken && _wasRaised) Camera.AddShake(CombatConfig.GuardBreakShake);
        _wasBroken = broken;
        _wasRaised = Guard.IsRaised;
        if (Guard.Blocks == _blocksPlayed) return;
        _blocksPlayed = Guard.Blocks;
        PlayBlock();
    }

    private void PlayBlock()
    {
        var profile = Guard.Profile;
        if (profile != null) world.Sounds.Play(profile.Sound);
        var forward = Camera.Forward with { Y = 0f };
        if (forward.LengthSquared() > 1e-6f) forward = Vector3.Normalize(forward);
        var contact = Camera.Position + forward * 0.6f - new Vector3(0f, 0.35f, 0f);
        debris.Spark(contact, JuiceConfig.HitSparkColor, 0.2f, JuiceConfig.HitSparkCount, JuiceConfig.HitSparkSpeed,
            JuiceConfig.HitSparkSize);
        Camera.AddShake(CombatConfig.GuardBlockShake);
        if (!authoritative) return;
        var instance = Guard.Offhand ? Inventory.OffhandToolInstance : Inventory.ToolInstanceAt(Inventory.SelectedIndex);
        if (instance > 0 && Inventory.DamageTool(instance, CombatConfig.GuardWearPerBlock))
            world.Sounds.Play(SfxLibrary.ToolBreakGroup);
    }
}
