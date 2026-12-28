using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Quests;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Player;

/// <summary>
/// Who an interaction runs for: the eye it is aimed from, the direction it is aimed along, the
/// inventory it spends from and credits, and whether that player is creative. Every
/// <see cref="World"/> path that acts for a player (break, place, the right-click chain, throws,
/// punches and slices, the item-use tail) reads this instead of the world's own camera, so a
/// server runs exactly the singleplayer rules for each connected player
/// (<see cref="ServerPlayer.Context"/>), and singleplayer builds one from its camera.
/// <para>
/// With a <see cref="Camera"/> (the local player) raycasts follow the camera's own aiming rules,
/// third-person shoulder validation included; without one they are the first-person ray from
/// <see cref="Eye"/> along <see cref="Forward"/>, which is the same ray a client's camera
/// validated its hit with. GL-free; main thread only.
/// </para>
/// </summary>
public sealed class PlayerContext(Inventory inventory)
{
    /// <summary>What this player carries: interactions spend from and credit it.</summary>
    public Inventory Inventory { get; } = inventory;

    /// <summary>The player's name, for logs; empty for the local player.</summary>
    public string Name { get; init; } = "";

    /// <summary>The server's id of the connected player this context acts for, 0 for the local player: the one a
    /// sound its own client already predicted is not sent back to (<see cref="Audio.WorldSounds.PlayAt"/>).</summary>
    public int PlayerId { get; init; }

    /// <summary>The player's eye: where raycasts, throws and attacks leave from.</summary>
    public Vector3 Eye { get; set; }

    /// <summary>The unit aim the raycasts fire along (the head ray toward the target).</summary>
    public Vector3 Forward { get; set; } = -Vector3.UnitZ;

    /// <summary>The unit look direction: what a throw, a punch cone and a structure's facing follow.</summary>
    public Vector3 ViewDirection { get; set; } = -Vector3.UnitZ;

    /// <summary>Creative: placing and using spend nothing, breaking drops nothing.</summary>
    public bool IsCreative { get; set; }

    /// <summary>A remote player's reported sneaking flag (<see cref="ServerPlayer.Aim"/> sets it per intent); the local
    /// player's comes from its camera instead (<see cref="IsSneaking"/>).</summary>
    public bool RemoteSneaking { get; set; }

    /// <summary>Whether the player sneaks: the camera's own crouch for the local player, else
    /// <see cref="RemoteSneaking"/>. A crouched right-click takes a whole stack off an anvil.</summary>
    public bool IsSneaking => Camera?.IsSneaking ?? RemoteSneaking;

    /// <summary>Whether the player holds the use (right) button: a crucible pours into a mold only while it does
    /// (<see cref="Simulation.CastingManager"/>). The local player's input sets it every frame; a server's player
    /// takes it from its client, raised by a <see cref="Networking.NetIntentKind.Use"/> and dropped by a
    /// <see cref="Networking.NetIntentKind.UseRelease"/>.</summary>
    public bool UseHeld { get; set; }

    /// <summary>
    /// False once the player has left: anything bound to it (a pour from its crucible) pauses
    /// instead of running against an inventory nobody is holding.
    /// </summary>
    public bool Present { get; set; } = true;

    /// <summary>The player's quest log, which a break, a place or a craft for this player advances; null
    /// where nothing is authoritative (a client's mirror), so a prediction never progresses a quest.</summary>
    public QuestLog? Quests { get; init; }

    /// <summary>The channel the player holds with its staff (a held beam), if any.</summary>
    public HeldChannel Channel { get; } = new();

    /// <summary>The charge this player holds on a spell that is not held (<see cref="HeldCharge"/>).</summary>
    public HeldCharge Charge { get; } = new();

    /// <summary>When the player may next throw an item that flies as a bolt (<see cref="Items.ThrowBolt"/>), on the world's
    /// clock: a server holds its clients to the pause between two.</summary>
    internal double BoltReadyAt { get; set; }

    /// <summary>The player's health pool, which a landed blow tells the player is in combat; null when the context has none.</summary>
    public PlayerHealth? Health { get; init; }

    /// <summary>The local player's camera, whose raycasts follow its third-person rules; null for a
    /// remote player, whose raycasts are the first-person ray from <see cref="Eye"/>.</summary>
    public Camera? Camera { get; init; }

    /// <summary>
    /// The first cell this player aims at within <paramref name="maxDistance"/> (fluid sources only
    /// when <paramref name="includeFluids"/>), and the face the ray entered it through.
    /// </summary>
    public bool Raycast(float maxDistance, ChunkManager chunks, out Vector3 hit, out Vector3 normal,
        bool includeFluids = false)
    {
        if (Camera != null)
            return Camera.Raycast(maxDistance, chunks, out hit, out normal, includeFluids);
        return BlockRaycaster.Raycast(Eye, Forward, maxDistance, 0f, stopAtRange: false, chunks,
            out hit, out normal, out _, out _, includeFluids);
    }

    /// <summary>
    /// Whether a solid block in <paramref name="cell"/> would overlap the body standing under
    /// <paramref name="eye"/>. Touching a face exactly does not count, so a block under the feet or
    /// beside the body stays legal.
    /// </summary>
    public static bool BodyOverlapsCell(Vector3 eye, Vector3 cell)
    {
        var min = new Vector3(eye.X - PlayerPhysics.PlayerRadius, eye.Y - Camera.EyeHeight,
            eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(eye.X + PlayerPhysics.PlayerRadius,
            eye.Y - Camera.EyeHeight + PlayerPhysics.PlayerHeight, eye.Z + PlayerPhysics.PlayerRadius);
        var cellMin = cell.Floor();
        var cellMax = cellMin + Vector3.One;
        return cellMin.X < max.X && cellMax.X > min.X
            && cellMin.Y < max.Y && cellMax.Y > min.Y
            && cellMin.Z < max.Z && cellMax.Z > min.Z;
    }
}
