using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Player.Riding;

/// <summary>
/// Who rides what, for one world. A mount has a seat per saddle (<see cref="MountSpec.Seats"/>), one rider each, and only
/// the front rider steers (<see cref="Taming.SeatFor"/> picks the seat). Singleplayer seats its own player
/// (<see cref="TryMount"/>, from the right-click on a saddled mount) and runs the ride as a <see cref="RideSession"/> on
/// the camera; a server seats a connected player, judges the front rider's states on the mount (<see cref="JudgeState"/>;
/// a rider behind is held on its seat) and stands a rider beside the mount on a <see cref="NetIntentKind.Dismount"/>,
/// the others staying where they sit; a client starts and ends its own session from the mirrored bond (the seat whose
/// rider is this client), and pins every other rider to its seat. Every ride ends cleanly, the rider stood on a
/// free spot beside the mount (<see cref="StandingSpot"/>, or on its back when there is none): on a sneak, when the mount
/// dies or is gone, when the rider dies, is teleported or leaves. Main thread only.
/// </summary>
internal sealed class Rides(World world, bool clientMode, bool serverMode)
{
    // How far a camera may be found from where its ride put it before it counts as moved by something else
    private const float TeleportBlocks = 4f;
    // How long a client ignores the mirror still naming it the rider of a mount it just got off
    private const float LeaveGraceSeconds = 2f;
    // How long a server waits for a newly seated rider's states to come from the seat before it gives up the ride
    private const float SeatSyncSeconds = 4f;
    private static readonly Vector3 StandingHalf = new(PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight * 0.5f,
        PlayerPhysics.PlayerRadius);

    private readonly Dictionary<int, ServerRide> _serverRides = new();
    private readonly List<int> _ended = [];
    private Animal? _justLeft;
    private float _justLeftSeconds;

    private Camera Camera => world.Camera;

    /// <summary>Whether the local player rides.</summary>
    public bool LocalRiding => Camera.Ride != null;

    /// <summary>
    /// Seats the player of <paramref name="player"/> on <paramref name="animal"/> (singleplayer or a server's replay;
    /// a client only asks), in reach, in the seat <see cref="Taming.SeatFor"/> gives it (its owner and their group the
    /// front when free, anybody a free seat behind whoever steers). False when it cannot get on now
    /// (flying, dead, already on a mount or in a cart).
    /// </summary>
    public bool TryMount(Animal animal, PlayerContext player)
    {
        if (clientMode || animal.Type.Mount is not { } spec || animal.Bond is not { Saddled: true } bond) return false;
        var seat = Taming.SeatFor(bond, spec, world.RightClick.Taming.MaySteer(bond, player));
        if (seat < 0) return false;
        var start = new RideStart(animal.Position, player.Eye);
        if (Vector3.Distance(player.Eye, animal.Position) > TamingConfig.MountReachBlocks + animal.BodyHalfExtent) return false;
        if (player.Camera is { } camera)
        {
            if (camera.Ride != null || camera.Seat != null || camera.IsFlying) return false;
            bond.Seat(seat, 0);
            Begin(camera, animal, spec, seat);
        }
        else
        {
            var rider = ServerPlayer(player.PlayerId);
            if (rider == null || rider.IsDead || rider.Riding) return false;
            bond.Seat(seat, rider.Id);
            _serverRides[rider.Id] = new ServerRide(animal, spec, seat);
            rider.Riding = true;
            rider.Position = MountMotion.SeatEye(spec, seat, animal.Feet, animal.Facing);
            rider.ResetFall();
        }
        if (spec.Glides && seat == 0) animal.RideStart = start;
        world.Sounds.PlayAt("swoosh", animal.Position);
        player.Quests?.OnRode(animal.Type.Name);
        return true;
    }

    // --- The local player (singleplayer and a client) ---

    /// <summary>
    /// The local rider's frame, before the camera's update: it ends the ride when the mount is dying or gone, when the
    /// player died or was moved away from the seat, and on a sneak (standing it beside the mount; a client tells the
    /// server). A client also starts the ride the server granted it and ends the one the server ended.
    /// </summary>
    public void UpdateLocal(float deltaTime, bool playerDead)
    {
        _justLeftSeconds -= deltaTime;
        if (clientMode) FollowServer();
        if (Camera.Ride is not { } ride) return;

        var mountGone = ride.Mount.IsDying || ride.Mount.IsDead || !Contains(world.Mobs, ride.Mount);
        if (playerDead || mountGone || Vector3.Distance(Camera.Position, ride.LastEye) > TeleportBlocks)
        {
            // A teleport or a death keeps the camera where it was put; anything else stands it beside the mount
            End(ride, place: !playerDead && Vector3.Distance(Camera.Position, ride.LastEye) <= TeleportBlocks, force: true);
            return;
        }
        if (!ride.WantsOff) return;
        ride.WantsOff = false;
        if (!End(ride, place: true, force: false))
            world.Hud.Toast.Show(ride.Spec.Glides ? "No ground here to get off onto" : "No room to get off here");
    }

    /// <summary>
    /// The local player's attack from the front seat of a mount that rams (<see cref="Animal.CanRam"/>): it rams
    /// (<see cref="RideSession.Ram"/>), here in singleplayer, by the server for a client. True when the click is the mount's,
    /// even while it is not ready to ram again, so nothing in the rider's hand swings instead.
    /// </summary>
    public bool TryRamLocal()
    {
        if (Camera.Ride is not { Steers: true, Mount: { CanRam: true } mount } ride) return false;
        if (!ride.Ram()) return true;
        if (clientMode) world.Intents.RaiseIntent(WorldIntent.MountRam(Camera.Position, Camera.GetForwardVector()));
        else mount.TryRam();
        return true;
    }

    /// <summary>A server's connected player <paramref name="playerId"/> asks its mount to ram: only the front rider may.</summary>
    public bool RamAsked(int playerId) =>
        _serverRides.TryGetValue(playerId, out var ride) && ride.Seat == 0 && ride.Mount.TryRam();

    /// <summary>The blow of a ridden <paramref name="mount"/>'s ram on <paramref name="victim"/>, dealt as its front rider's:
    /// their fight, and their kill.</summary>
    public void StrikeForRider(Animal mount, Mob victim)
    {
        PlayerHealth? rider = Camera.Ride is { Steers: true } ride && ReferenceEquals(ride.Mount, mount)
            ? world.LocalPlayer.LocalContext().Health
            : null;
        foreach (var (id, seated) in _serverRides)
            if (seated.Seat == 0 && ReferenceEquals(seated.Mount, mount))
                rider = ServerPlayer(id)?.Status;
        world.Strikes.StrikeMob(victim, mount.StrikeDamage, mount.Position, rider, mount.StrikeKnockbackSpeed);
    }

    /// <summary>Takes the local player off its mount where it sits, for a move somewhere else; nothing on foot.</summary>
    internal void LeaveLocal()
    {
        if (Camera.Ride is { } ride) End(ride, place: false, force: true);
    }

    /// <summary>A client's correction from the server: on the mount (near the seat) it moves the mount; anywhere else it
    /// is a teleport, which ends the ride at the next frame.</summary>
    public void ApplyCorrection(Vector3 eye)
    {
        if (Camera.Ride is { } ride
            && Vector3.Distance(eye, ride.LastEye) <= TeleportBlocks + ride.Spec.Speed * TamingConfig.CorrectionSeconds)
        {
            ride.Correct(Camera, eye);
            return;
        }
        Camera.TestTeleport(eye, Camera.Yaw, Camera.Pitch);
    }

    /// <summary>Where the local player is saved: its eye, or for a rider a free spot beside the mount (the ride itself
    /// is not saved, so a world opened again finds the player on its feet), and over the open void where it got on.</summary>
    public Vector3 StandingEye() =>
        Camera.Ride is { } ride ? StandingEye(ride.Mount, ride.Spec) : Camera.Position;

    /// <summary>Where connected player <paramref name="player"/> is saved: like <see cref="StandingEye()"/>.</summary>
    public Vector3 StandingEye(ServerPlayer player) =>
        _serverRides.TryGetValue(player.Id, out var ride) ? StandingEye(ride.Mount, ride.Spec) : player.Position;

    private Vector3 StandingEye(Animal mount, MountSpec spec) =>
        FindSpot(mount, spec) ?? mount.RideStart?.Eye ?? OnTop(mount, spec);

    /// <summary>Where <paramref name="animal"/> is saved: where it is, or where its ride began for one that flew out over
    /// the void, where nobody could reach it again.</summary>
    public Vector3 SavedCenter(Animal animal) =>
        animal is { RideStart: { } start, Type.Mount: { } spec } && FindSpot(animal, spec) == null ? start.Center : animal.Position;

    private void Begin(Camera camera, Animal animal, MountSpec spec, int seat)
    {
        camera.ResetMotion();
        camera.SetSneaking(false);
        camera.Ride = new RideSession(animal, spec, seat);
        camera.SetPosition(camera.Ride.LastEye);
        // A client moves the mount itself only from the front seat; behind, it shows the server's
        animal.IsCarriedHere = clientMode && seat == 0;
        world.Hud.Toast.Show(seat != 0 ? "Riding behind   Ctrl: get off"
            : spec.Flies ? "Space: climb   Shift: dive   Ctrl: get off"
            : animal.CanRam ? "Shift: run   Space: jump   Left click: ram   Ctrl: get off"
            : "Shift: run   Space: jump   Ctrl: get off");
    }

    // Takes the local player off: stood beside the mount when place is set (false and still riding when there is no
    // room, unless forced, which puts it on the mount's back), the bond freed on an authoritative side, the server told
    private bool End(RideSession ride, bool place, bool force)
    {
        var mount = ride.Mount;
        if (place)
        {
            if (FindSpot(mount, ride.Spec) is { } spot)
            {
                Camera.SetPosition(spot);
                mount.RideStart = null;
            }
            else if (!force) return false;
            else Camera.SetPosition(OnTop(mount, ride.Spec));
        }
        Camera.Ride = null;
        Camera.ResetMotion();
        if (ride.Steers) mount.IsCarriedHere = false;
        if (clientMode)
        {
            _justLeft = mount;
            _justLeftSeconds = LeaveGraceSeconds;
            world.Intents.RaiseIntent(WorldIntent.Dismount(Camera.Position, Camera.GetForwardVector()));
        }
        else mount.Bond?.Unseat(ride.Seat);
        return true;
    }

    // A client takes its ride from the mirrors: a seat whose rider is this client starts one, a ride the server
    // ended (or moved to another seat, or whose mount left the mirrors) ends here too
    private void FollowServer()
    {
        var self = world.ClientMirror.SelfId;
        if (Camera.Ride is { } ride)
        {
            if (ride.Mount.Bond is { } bond && bond.SeatOf(self) == ride.Seat) return;
            // The server stood the rider somewhere already (its correction): only the ride ends here
            End(ride, place: true, force: true);
            return;
        }
        if (_justLeftSeconds <= 0f) _justLeft = null;
        if (self == 0) return;
        foreach (var mob in world.Mobs)
        {
            if (mob is not Animal { Bond: { } bond } animal || bond.SeatOf(self) is not (>= 0 and var seat)) continue;
            if (animal == _justLeft || animal.Type.Mount is not { } spec) continue;
            Begin(Camera, animal, spec, seat);
            return;
        }
    }

    /// <summary>
    /// A client pins each other player that rides to its mount's seat (the mount as this client shows it), so the two
    /// move as one, and tells its model which mount it sits on; a rider on no mount is let go.
    /// </summary>
    public void PinRemoteRiders(IReadOnlyList<RemotePlayer> remotes)
    {
        foreach (var remote in remotes)
        {
            var mount = MountOf(remote.Id, out var seat);
            remote.Ride(mount is { Type.Mount: { } spec }
                ? (MountMotion.SeatEye(spec, seat, mount.Feet, mount.Facing), spec.Pose, RidePose.YawOf(mount.Facing),
                    MountSway.SeatOffset(mount, spec, seat, out var tilt), tilt)
                : null);
        }
    }

    // The mirrored mount ridden by connected player id, and the seat it sits in
    private Animal? MountOf(int playerId, out int seat)
    {
        foreach (var mob in world.Mobs)
            if (mob is Animal { Bond: { Ridden: true } bond } animal && (seat = bond.SeatOf(playerId)) >= 0)
                return animal;
        seat = -1;
        return null;
    }

    // --- A server's riders ---

    /// <summary>The mount connected player <paramref name="playerId"/> rides (in any seat), with its spec, or false on foot.</summary>
    public bool TryGetMount(int playerId, out Animal mount, out MountSpec spec)
    {
        if (_serverRides.TryGetValue(playerId, out var ride))
        {
            mount = ride.Mount;
            spec = ride.Spec;
            return true;
        }
        mount = null!;
        spec = null!;
        return false;
    }

    /// <summary>
    /// Judges a front rider's reported <paramref name="eye"/> (<see cref="MountMoveRules"/>) and, when it passes, moves
    /// the mount under it. Until the rider's states come from the seat (its client has not seen the seat yet) they are
    /// ignored; a rider whose client never sits down in time is let off. A rider behind moves nothing: it is held on its
    /// seat wherever the mount is. Returns the verdict and the eye the server holds the rider at.
    /// </summary>
    public MoveVerdict JudgeState(ServerPlayer rider, Vector3 eye, float yaw, float gapSeconds, ChunkManager chunks,
        out Vector3 accepted)
    {
        var ride = _serverRides[rider.Id];
        var mount = ride.Mount;
        if (ride.Seat != 0)
        {
            accepted = MountMotion.SeatEye(ride.Spec, ride.Seat, mount.Feet, mount.Facing);
            return MoveVerdict.Accepted;
        }
        var eyeOver = new Vector3(0f, MountMotion.EyeOverFeet(ride.Spec), 0f);
        var feet = eye - eyeOver;
        accepted = mount.Feet + eyeOver;
        if (!ride.Synced)
        {
            ride.WaitSeconds += gapSeconds;
            if (Vector3.Distance(feet, mount.Feet) > 1f)
            {
                if (ride.WaitSeconds > SeatSyncSeconds) Dismount(rider.Id);
                return MoveVerdict.Accepted;
            }
            ride.Synced = true;
        }

        var verdict = MountMoveRules.Judge(mount.Feet, feet, gapSeconds, ride.Spec, mount.BodyHalfExtent, chunks, ride.Judge);
        if (verdict == MoveVerdict.Rejected) return verdict;
        var step = feet - mount.Feet;
        var velocity = gapSeconds > 1e-3f ? step / gapSeconds : Vector3.Zero;
        var look = Vector3Utils.FromYawPitch(yaw, 0f);
        var backing = !ride.Spec.Glides && velocity.X * look.X + velocity.Z * look.Z < -0.1f;
        var facing = MountMotion.FacingAfter(mount.Facing, new Vector2(velocity.X, velocity.Z), backing);
        mount.Carry(feet + new Vector3(0f, mount.BodyHeight * 0.5f, 0f), velocity, facing,
            MountMoveRules.Stands(ride.Spec, mount.BodyHalfExtent, feet, chunks));
        accepted = eye;
        return verdict;
    }

    /// <summary>
    /// The stamina the front rider <paramref name="playerId"/>'s client reports for its mount (its side simulates the
    /// ride, like a player's own stamina): the server takes it, so every other client mirrors it. A rider behind, or a
    /// player on foot, reports nothing that counts.
    /// </summary>
    public void ReportStamina(int playerId, float fraction, bool exhausted)
    {
        if (!_serverRides.TryGetValue(playerId, out var ride) || ride.Seat != 0 || !float.IsFinite(fraction)) return;
        ride.Mount.Stamina?.Mirror(fraction, exhausted);
    }

    /// <summary>Takes connected player <paramref name="playerId"/> off its mount and stands it beside it (its intent,
    /// or the server's own end of the ride); false when it rides nothing. Whoever else sits on the mount stays. One who
    /// is <paramref name="leaving"/> the game over the open void is put back where the ride began.</summary>
    public bool Dismount(int playerId, bool leaving = false)
    {
        if (!_serverRides.Remove(playerId, out var ride)) return false;
        ride.Mount.Bond?.Unseat(ride.Seat);
        if (ServerPlayer(playerId) is not { } rider) return true;
        rider.Riding = false;
        var spot = FindSpot(ride.Mount, ride.Spec);
        if (!rider.IsDead)
            rider.Position = spot ?? (leaving ? StandingEye(ride.Mount, ride.Spec) : OnTop(ride.Mount, ride.Spec));
        if (spot != null) ride.Mount.RideStart = null;
        rider.ResetFall();
        return true;
    }

    /// <summary>A server's frame: every ride whose rider died or left, or whose mount is dying or gone, ends.</summary>
    public void UpdateServer()
    {
        if (!serverMode) return;
        _ended.Clear();
        foreach (var (id, ride) in _serverRides)
        {
            var rider = ServerPlayer(id);
            if (rider == null || rider.IsDead || ride.Mount.IsDying || ride.Mount.IsDead || !Contains(world.Mobs, ride.Mount))
                _ended.Add(id);
        }
        foreach (var id in _ended)
        {
            if (ServerPlayer(id) == null && _serverRides.Remove(id, out var left))
            {
                left.Mount.Bond?.Unseat(left.Seat);
                continue;
            }
            Dismount(id);
        }
    }

    private ServerPlayer? ServerPlayer(int id)
    {
        foreach (var player in world.ServerPlayers)
            if (player.Id == id)
                return player;
        return null;
    }

    // A free standing spot beside the mount for a player's body, as an eye
    private Vector3? FindSpot(Animal mount, MountSpec spec)
    {
        var side = new Vector3(System.MathF.Cos(mount.Facing), 0f, -System.MathF.Sin(mount.Facing));
        var chunks = world.GetChunkManager();
        var beside = mount.BodyHalfExtent + PlayerPhysics.PlayerRadius + 0.3f;
        // One that never lands sets its rider down on the ground under it too
        if (!(spec.Glides
                ? StandingSpot.TryFind(mount.Feet, beside, side, StandingHalf, chunks, out var center, TamingConfig.GlideDismountDropBlocks)
                  || StandingSpot.TryFind(mount.Feet, 0f, side, StandingHalf, chunks, out center, TamingConfig.GlideDismountDropBlocks)
                : StandingSpot.TryFind(mount.Feet, beside, side, StandingHalf, chunks, out center)))
            return null;
        return center + new Vector3(0f, Camera.EyeHeight - StandingHalf.Y, 0f);
    }

    // The eye of a body standing on the mount's back: the fall back when no spot beside it is free
    private static Vector3 OnTop(Animal mount, MountSpec spec) =>
        mount.Feet + new Vector3(0f, spec.Seat.Y + 0.05f + Camera.EyeHeight, 0f);

    private static bool Contains(IReadOnlyList<Mob> mobs, Mob mob)
    {
        for (var i = 0; i < mobs.Count; i++)
            if (ReferenceEquals(mobs[i], mob))
                return true;
        return false;
    }

    // One connected player's ride on a server
    private sealed class ServerRide(Animal mount, MountSpec spec, int seat)
    {
        public Animal Mount { get; } = mount;
        public MountSpec Spec { get; } = spec;
        public int Seat { get; } = seat;
        public MountJudgeState Judge { get; } = new();
        public bool Synced { get; set; }
        public float WaitSeconds { get; set; }
    }
}
