using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Player;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Player.Glide;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Player.Ledge;
using VoxelEngine.Player.Look;
using VoxelEngine.UI.Menus;
using VoxelEngine.Status;

namespace VoxelEngine.Networking.Client;

/// <summary>One player position from a server <c>PlayerList</c> broadcast, with the cosmetic state
/// that poses their model: the movement <paramref name="Flags"/> and the last swing
/// (<paramref name="Action"/>, counted by <paramref name="ActionSeq"/> so a repeat is noticed), the armor they wear and the
/// bait on a held fishing rod's hook (<paramref name="HeldBait"/>, 0 for none), the molten metal in a held crucible
/// and how full it is (<paramref name="HeldMolten"/>, <paramref name="HeldFill"/> 0..1; <paramref name="OffhandMolten"/> and
/// <paramref name="OffhandFill"/> for the vessel in the offhand) and the mold it is pouring into
/// (<paramref name="PourCell"/>, null when it pours into none) and its ledge hold (<paramref name="Ledge"/>,
/// <c>LedgeClimb.ToWire</c>: 0 for none, else the wall's axis and the climb's progress) and its grappling hook
/// (<paramref name="Grapple"/>) and the item it is (<paramref name="HookId"/>, 0 while none is out) and the glider it holds
/// open (<paramref name="GliderId"/>, 0 for none) and the wire id of the animal they are milking
/// (<paramref name="MilkedId"/>, 0 for none).</summary>
public readonly record struct RemotePlayerSnapshot(int Id, string Name, Vector3 Eye, float Yaw, float Pitch,
    NetPlayerFlags Flags = NetPlayerFlags.None, NetPlayerAction Action = NetPlayerAction.None, byte ActionSeq = 0,
    ArmorLook? Armor = null, ushort HeldId = 0, bool HeldLit = false, ushort OffhandId = 0, bool OffhandLit = false,
    bool Dead = false, uint Effects = 0, ushort HeldBait = 0, byte HeldMolten = 0, float HeldFill = 0f,
    byte OffhandMolten = 0, float OffhandFill = 0f,
    (int X, int Y, int Z)? PourCell = null, byte Ledge = 0, StaffLook Staff = default,
    GrappleLook Grapple = default, (int X, int Y, int Z, int Face)? TapHole = null, ushort HookId = 0,
    ushort GliderId = 0, int MilkedId = 0);

/// <summary>
/// A player connected to the same server, as the client sees them: a target pose from the last
/// broadcast (smoothed toward between broadcasts) and a <see cref="PlayerModel"/> posed from what
/// the broadcast says they are doing: the walk cycle runs off the distance actually traveled, and
/// the sprint, jump, crouch and swim poses and their swings (punch, slice, sword, throw, a staff cast) come from the
/// flags and the action counter. GL-free.
/// </summary>
public sealed class RemotePlayer
{
    // The look turns smoothly between the 10 Hz broadcasts.
    private const float LookRate = 18f;

    private Vector3 _target;
    private float _targetYaw;
    private float _targetPitch;
    private NetPlayerFlags _flags;
    // The ledge hold the server reports: climb progress and the wall's yaw (null for none)
    private (float Progress, float WallYaw)? _ledge;
    // Whether a ledge hold started since the last TakeLedgeCatch
    private bool _ledgeCaught;
    private bool _hasTarget;
    private Vector3 _prev;
    private bool _hasPrev;
    private bool _hasAction;
    private byte _lastActionSeq;
    // A timed use's wind-up playing on this model: how long it lasts and how far it got (0 seconds when none plays)
    private float _useSeconds;
    private float _useElapsed;
    // What that wind-up uses, and in which hand
    private ushort _useItemId;
    private bool _useOffhand;
    // A break in progress: the held tool swings again each time the last swing has run, until the break's end
    private bool _mining;
    private float _mineSwingLeft;
    private float _mineElapsed;
    private float _prevY;

    public RemotePlayer(int id, string name, PlayerRig rig)
    {
        Id = id;
        Name = name;
        // The body trails the look, so a turning player's head leads and the body follows.
        Model = new PlayerModel { Rig = rig, BodyYawLags = true, AutoSwimStroke = true };
    }

    public int Id { get; }

    public string Name { get; set; }

    /// <summary>The armor this player wears, from the newest broadcast.</summary>
    public ArmorLook Armor { get; private set; } = ArmorLook.None;

    /// <summary>What their character looks like.</summary>
    public PlayerLook Look { get; set; } = PlayerLook.Default;

    public Vector3 Eye { get; private set; }

    /// <summary>The body's memory of the mire it is in (<see cref="Mires.MireEffects"/>); cosmetic.</summary>
    internal Mires.MireTracker MireTrack { get; } = new();

    /// <summary>The body's memory of the fluid it is in (<see cref="Particles.Splashes.BodySplashes"/>); cosmetic.</summary>
    internal Particles.WaterSplashTracker Splash { get; } = new();

    public float Yaw { get; private set; }

    /// <summary>The look pitch in degrees, smoothed.</summary>
    public float Pitch { get; private set; }

    public PlayerModel Model { get; }
    public ushort HeldId { get; private set; }

    /// <summary>What their staff shows, as the server last listed it: the spell it has ready and the channel it holds.</summary>
    public StaffLook Staff { get; private set; }

    /// <summary>Takes the listed staff look; a held channel also holds their staff out (<see cref="PlayerModel.Channeling"/>)
    /// and a charge keeps its blossom open.</summary>
    public void SetStaff(StaffLook staff)
    {
        Staff = staff;
        Model.Channeling = staff.Channel.IsHeld;
        Model.ChargingSpell = staff.Charge.IsHeld;
    }

    /// <summary>Their grappling hook as the server last listed it, a flying one flown on between broadcasts.</summary>
    public GrappleLook Grapple { get; private set; }

    /// <summary>Whether they stand on something, as their last state says.</summary>
    internal bool IsGrounded => !_flags.HasFlag(NetPlayerFlags.Airborne);

    /// <summary>What the hook they threw is, null while none is out: how it and its rope are drawn.</summary>
    public GrappleProfile? Hook { get; private set; }

    /// <summary>Takes the listed hook and the item it is, returning the state it had before (a throw or a bite since is
    /// heard).</summary>
    public GrappleState SetGrapple(GrappleLook look, ushort hookId)
    {
        var before = Grapple.State;
        Hook = (ItemRegistry.TryGet(hookId) as GearItem)?.Info.Grapple;
        // A hook still flying keeps the place it was flown on to, so a late report never pulls it back
        Grapple = look.State == GrappleState.Flying && before == GrappleState.Flying
                  && Vector3.DistanceSquared(look.Point, Eye) < Vector3.DistanceSquared(Grapple.Point, Eye)
            ? Grapple
            : look;
        return before;
    }

    // Flies a listed hook on between broadcasts: out along its line, or back to the hand
    private void AdvanceGrapple(float dt)
    {
        var hand = GrappleRules.Hand(Eye);
        var look = Grapple;
        var fromHand = look.Point - hand;
        var distance = fromHand.Length();
        if (look.State == GrappleState.Flying && distance > 1e-3f && distance < GrappleConfig.MaxDrawnFlightBlocks)
            Grapple = look with { Point = look.Point + fromHand / distance * (GrappleConfig.FlightSpeed * dt) };
        else if (look.State == GrappleState.Returning && distance > 0.3f)
            Grapple = look with { Point = look.Point - fromHand / distance * MathF.Min(distance, GrappleConfig.ReturnSpeed * dt) };
        Model.SetGrapple(Grapple.IsOut, Grapple.Point);
    }

    /// <summary>Whether they hold a glider open, as the server last listed it.</summary>
    public bool IsGliding { get; private set; }

    /// <summary>The glider they opened last, kept while it folds away; null before the first.</summary>
    public GlideProfile? Glider { get; private set; }

    // The yaw their glide flies toward, turning after the look as their own does (GlideWing.Heading)
    private float _glideHeading;

    /// <summary>Takes the listed glider (an item id, 0 for none open).</summary>
    public void SetGlider(ushort gliderId)
    {
        var glider = (ItemRegistry.TryGet(gliderId) as GearItem)?.Info.Glide;
        if (glider != null)
        {
            Glider = glider;
            if (!IsGliding) _glideHeading = _targetYaw;
        }
        IsGliding = glider != null;
    }

    // Poses the glide from the look and the way the body goes
    private void AdvanceGlide(Vector2 pace, float dt)
    {
        _glideHeading = GlideRules.Turn(_glideHeading, Yaw, dt);
        if (Glider is not { } wing) return;
        Model.SetGlide(IsGliding, wing.Parachute ? GlideRules.LeanOf(wing, pace, Yaw) : GlideRules.BankOf(_glideHeading, Yaw),
            GlideRules.SpeedShare(wing, pace.Length()), wing.Parachute);
    }

    /// <summary>The bait on the hook of the fishing rod they hold, 0 for none (or no rod).</summary>
    public ushort HeldBait { get; private set; }

    /// <summary>The molten metal in the crucible they hold (0 for none) and how full of it the crucible is, 0..1.</summary>
    public byte HeldMolten { get; private set; }
    public float HeldFill { get; private set; }

    /// <summary>The same for the vessel in their offhand, which a tap fills.</summary>
    public byte OffhandMolten { get; private set; }
    public float OffhandFill { get; private set; }

    /// <summary>The mold their crucible is pouring into, null when it pours into none.</summary>
    public Vector3? PourCell { get; private set; }

    /// <summary>The tap hole their sap extractor drains right now (cell and side), null when it drains none.</summary>
    public (int X, int Y, int Z, int Face)? TapHole { get; private set; }

    /// <summary>Adopts the tap hole the server says they drain: the right arm holds the extractor to it.</summary>
    public void SetTap((int X, int Y, int Z, int Face)? hole, ChunkManager chunks)
    {
        TapHole = hole;
        Model.SetTap(hole != null, hole is { } h
            ? Content.Shapes.TapHoles.HolePoint(h.X, h.Y, h.Z, h.Face, chunks.GetStateGlobal(h.X, h.Y, h.Z))
            : default);
    }

    /// <summary>The animal whose milk runs into their bucket right now, null for none.</summary>
    public Animal? MilkedAnimal { get; private set; }

    /// <summary>Adopts the animal the server says they are milking: the right arm holds the bucket out under it. Call after
    /// <see cref="SetTap"/>, which drives the same arm.</summary>
    public void SetMilking(Animal? animal)
    {
        MilkedAnimal = animal;
        if (animal != null) Model.SetTap(true, animal.UdderPoint());
    }

    public bool HeldLit { get; private set; }

    /// <summary>The item in this player's left hand and whether it gives off light.</summary>
    public ushort OffhandId { get; private set; }
    public bool OffhandLit { get; private set; }

    /// <summary>Adopts the latest broadcast pose; the first one snaps, later ones smooth. Returns the swing this
    /// broadcast started, <see cref="NetPlayerAction.None"/> when it started none.</summary>
    /// <summary>The player's active status effects as the server lists them (a mirror: tinted and shedding particles
    /// like an affected mob, never ticked here).</summary>
    public StatusEffectSet Effects { get; } = new();

    /// <summary>Whether this player caught a ledge since the last call, clearing it: the mirror plays the grip once.</summary>
    public bool TakeLedgeCatch()
    {
        var caught = _ledgeCaught;
        _ledgeCaught = false;
        return caught;
    }

    public NetPlayerAction SetTarget(Vector3 eye, float yaw, float pitch,
        NetPlayerFlags flags = NetPlayerFlags.None, NetPlayerAction action = NetPlayerAction.None, byte actionSeq = 0,
        ArmorLook? armor = null, ushort heldId = 0, bool heldLit = false, ushort offhandId = 0, bool offhandLit = false,
        bool dead = false, uint effects = 0, ushort heldBait = 0, byte heldMolten = 0, float heldFill = 0f, byte offhandMolten = 0, float offhandFill = 0f,
        (int X, int Y, int Z)? pourCell = null, Simulation.CastingManager? casting = null, byte ledge = 0)
    {
        var caught = LedgeClimb.FromWire(ledge);
        // A hold that starts in view is a catch the watchers hear; one already under way at the first sighting is not
        _ledgeCaught |= _hasTarget && _ledge == null && caught != null;
        _ledge = caught;
        HeldBait = heldBait;
        HeldMolten = heldMolten;
        HeldFill = heldFill;
        OffhandMolten = offhandMolten;
        OffhandFill = offhandFill;
        // Their pour, brought down over the mold the server says they pour into, onto its mirrored surface
        PourCell = null;
        var pourEnd = Vector3.Zero;
        if (pourCell is { } cell)
        {
            PourCell = new Vector3(cell.X, cell.Y, cell.Z);
            pourEnd = Simulation.Crucibles.PourView.EndOf(PourCell.Value, casting?.StateAt(cell.X, cell.Y, cell.Z));
        }
        Model.SetPour(PourCell != null, pourEnd);
        // A player first seen already dead lies where they fell; one dying in view falls over (Update)
        if (dead && !_hasTarget) Model.DeathFall = 1f;
        IsDead = dead;
        Effects.SetMirrorMask(effects);
        Armor = armor ?? ArmorLook.None;
        HeldId = heldId;
        HeldLit = heldLit;
        OffhandId = offhandId;
        OffhandLit = offhandLit;
        Model.HoldingOffhand = offhandId != 0;
        Model.HoldingOffhandLantern = Simulation.Lanterns.LanternState.IsLantern(offhandId);
        Model.HoldingItem = heldId != 0;
        Model.HoldingLantern = Simulation.Lanterns.LanternState.IsLantern(heldId);
        Model.HoldingBow = ItemRegistry.TryGet(heldId)?.Bow is not null;
        var bookInHand = Magic.Book.HeldBook.IsAny(heldId);
        Model.Book.InLeftHand = !bookInHand && Magic.Book.HeldBook.IsAny(offhandId);
        Model.Book.Holding = bookInHand || Model.Book.InLeftHand;
        if (!Model.Book.Holding) Model.Book.Scanning = false;
        if (!_hasTarget)
        {
            Eye = eye;
            Yaw = yaw;
            Pitch = pitch;
            _prev = eye;
            _prevY = eye.Y;
            _hasPrev = true;
            _hasTarget = true;
        }

        _target = eye;
        _targetYaw = yaw;
        _targetPitch = pitch;
        _flags = flags;

        // The counter moves on every swing; the first sighting only records it, so a player already
        // mid-session does not swing the moment they come into view.
        var started = _hasAction && actionSeq != _lastActionSeq ? action : NetPlayerAction.None;
        PlayAction(started);
        _lastActionSeq = actionSeq;
        _hasAction = true;
        return started;
    }

    /// <summary>The sound a swing makes for those watching, as the swinger's own client plays it: a blade's swoosh,
    /// a throw's whoosh and a bow's twang; a punch makes none (its hit is the struck block's or mob's own).</summary>
    public static string? SoundOf(NetPlayerAction action) => action switch
    {
        NetPlayerAction.Slice or NetPlayerAction.SliceReturn or NetPlayerAction.SwordCut or NetPlayerAction.SwordBackCut
            or NetPlayerAction.SwordChop or NetPlayerAction.SwordHeavy or NetPlayerAction.ScytheReap
            or NetPlayerAction.DodgeLeft or NetPlayerAction.DodgeRight or NetPlayerAction.DodgeBack
            or NetPlayerAction.DodgeBackLeft or NetPlayerAction.DodgeBackRight => SfxLibrary.SwooshGroup,
        NetPlayerAction.Throw or NetPlayerAction.ThrowOffhand => SfxLibrary.ThrowGroup,
        NetPlayerAction.BowRelease => SfxLibrary.BowShootGroup,
        _ => null,
    };

    private void PlayAction(NetPlayerAction action)
    {
        // An air jump is no swing: its poof is the mirror's to show (ClientMirror), and the pose held goes on
        if (action == NetPlayerAction.AirJump) return;
        // A bow lowered unshot drops its arms with no release snap (any other timed use let go early ends just below)
        if (action == NetPlayerAction.BowLowered) Model.UpdateUseCharge(0f);
        // Any action ends a break's swings; a new break starts them
        if (action != NetPlayerAction.None) _mining = false;
        // A bandage's winding is its whole gesture: the jab the server sends for a use that took effect is the heal
        // itself, the cue the strip's fade and the burst run from (the heal sound comes with it), and no jab is thrown
        if (action is NetPlayerAction.Punch or NetPlayerAction.PunchOffhand && _useSeconds > 0f
            && Model.UsePoseActive == UsePose.Wrap)
        {
            _useSeconds = 0f;
            Model.CompleteUseCharge();
            return;
        }
        // Any new action ends a wind-up still playing (its use landing shows as the punch that follows; a bow's
        // release snaps the drawn string arm back)
        if (action != NetPlayerAction.None && _useSeconds > 0f)
        {
            _useSeconds = 0f;
            Model.CancelUseCharge();
        }
        // A raised heavy blow comes down on the blow itself; any other action lowers it
        if (Model.IsChargingSword && action is not (NetPlayerAction.None or NetPlayerAction.HeavyCharge))
        {
            if (action == NetPlayerAction.SwordHeavy)
            {
                Model.ReleaseSwordCharge();
                return;
            }
            Model.CancelSwordCharge();
        }
        // So does a wound-up whip: its lash rolls out, any other action brings it down
        if (action is not (NetPlayerAction.None or NetPlayerAction.WhipRaise or NetPlayerAction.WhipLash)) Model.Whip.Lower();
        // The book is raised for a scan until any other action
        Model.Book.Scanning = action == NetPlayerAction.BookScan;
        switch (action)
        {
            case NetPlayerAction.BookPage: Model.Book.TurnPage(); break;
            case NetPlayerAction.BookLearned:
                Model.Book.TurnPage();
                Model.Book.Flourish(BookConfig.InkGlowSrgb);
                break;
            case NetPlayerAction.Punch: SwingHand(ItemRegistry.TryGet(HeldId)); break;
            case NetPlayerAction.Slice: Model.StartSlice(1, Combat.SliceSeconds(ItemRegistry.TryGet(HeldId))); break;
            case NetPlayerAction.SliceReturn: Model.StartSlice(-1, Combat.SliceSeconds(ItemRegistry.TryGet(HeldId))); break;
            case NetPlayerAction.SwordCut: Model.StartSword(SwordSwing.Cut, Combat.SwordPace(ItemRegistry.TryGet(HeldId))); break;
            case NetPlayerAction.SwordBackCut: Model.StartSword(SwordSwing.BackCut, Combat.SwordPace(ItemRegistry.TryGet(HeldId))); break;
            case NetPlayerAction.SwordChop: Model.StartSword(SwordSwing.Chop, Combat.SwordPace(ItemRegistry.TryGet(HeldId))); break;
            case NetPlayerAction.SwordHeavy: Model.StartSword(SwordSwing.Heavy, Combat.SwordPace(ItemRegistry.TryGet(HeldId))); break;
            case NetPlayerAction.ScytheReap: Model.StartSword(SwordSwing.ScytheReap); break;
            case NetPlayerAction.Throw: Model.ReleaseThrow(1f); break;
            case NetPlayerAction.ThrowOffhand: Model.ReleaseThrow(1f, offhand: true); break;
            case NetPlayerAction.PunchOffhand: SwingHand(ItemRegistry.TryGet(OffhandId), offhand: true); break;
            case NetPlayerAction.DodgeLeft: Model.StartDodge(DodgeDirection.Left); break;
            case NetPlayerAction.DodgeRight: Model.StartDodge(DodgeDirection.Right); break;
            case NetPlayerAction.DodgeBack: Model.StartDodge(DodgeDirection.Back); break;
            case NetPlayerAction.DodgeBackLeft: Model.StartDodge(DodgeDirection.BackLeft); break;
            case NetPlayerAction.DodgeBackRight: Model.StartDodge(DodgeDirection.BackRight); break;
            case NetPlayerAction.Cast: Model.Cast(); break;
            case NetPlayerAction.SelfCast: Model.Cast(onSelf: true); break;
            case NetPlayerAction.HeavyCharge: Model.StartSwordCharge(Combat.SwordPace(ItemRegistry.TryGet(HeldId))); break;
            case NetPlayerAction.WhipRaise when ItemRegistry.TryGet(HeldId)?.Whip is { } whip: Model.Whip.Raise(whip); break;
            case NetPlayerAction.WhipLash when ItemRegistry.TryGet(HeldId)?.Whip is { } whip: Model.Whip.Lash(whip); break;
            case NetPlayerAction.UseCharge: StartUseCharge(offhand: false); break;
            case NetPlayerAction.UseChargeOffhand: StartUseCharge(offhand: true); break;
            case NetPlayerAction.MineStart:
                _mining = true;
                _mineElapsed = 0f;
                SwingMine();
                break;
        }
    }

    private void SwingHand(Item? item, bool offhand = false, float weight = 0f)
    {
        if (Mining.IsPickaxe(item)) Model.SwingPickaxe(Mining.BlockHitGapSeconds(item), offhand);
        else Model.Punch(weight, offhand);
    }

    // The held id provides the pose and cadence for each strike in a sustained break.
    private void SwingMine()
    {
        var item = ItemRegistry.TryGet(HeldId);
        var gap = Mining.BlockHitGapSeconds(item);
        if (Mining.IsAxe(item))
        {
            _mineSwingLeft = LocalPlayer.AxeChopSeconds(gap);
            Model.StartAxeChop(_mineSwingLeft);
            return;
        }
        _mineSwingLeft = gap;
        SwingHand(item, weight: LocalPlayer.SwingWeight(gap));
    }

    // Swings on while a break lasts, never past the safety limit
    private void AdvanceMining(float dt)
    {
        if (!_mining) return;
        _mineElapsed += dt;
        if (_mineElapsed >= NetworkConfig.NetRemoteMineMaxSeconds)
        {
            _mining = false;
            return;
        }
        _mineSwingLeft -= dt;
        if (_mineSwingLeft <= 0f) SwingMine();
    }

    // The wind-up of the item in that hand, held for its use.seconds unless the player lets go sooner (BowLowered) or
    // another action cuts it short
    private void StartUseCharge(bool offhand)
    {
        if (ItemRegistry.TryGet(offhand ? OffhandId : HeldId) is not { UseSeconds: > 0f } item) return;
        _useSeconds = item.UseSeconds;
        _useElapsed = 0f;
        _useItemId = item.Id;
        _useOffhand = offhand;
        Model.StartUseCharge(item.UsePose, offhand, item.Id);
    }

    // Advances a playing wind-up and drops the pose once it has run its length; a bow holds at full draw instead,
    // until its release or lowering comes as an action
    private void AdvanceUseCharge(float dt)
    {
        if (_useSeconds <= 0f) return;
        // Nothing is used by a hand that no longer holds it, or by the dead: the pose ends with no word needed
        if (IsDead || (_useOffhand ? OffhandId : HeldId) != _useItemId)
        {
            _useSeconds = 0f;
            Model.CancelUseCharge();
            return;
        }
        _useElapsed += dt;
        // A bandage wound to its end holds the last pull until the server says the heal took effect (PlayAction): this
        // clock never heals by itself. Word that does not come in time means it never did, and the strip comes off
        var awaited = Model.UsePoseActive == UsePose.Wrap ? NetworkConfig.NetRemoteUseLandSeconds : 0f;
        if (_useElapsed < _useSeconds + awaited || Model.BowCharge.HasValue)
        {
            Model.UpdateUseCharge(_useElapsed / _useSeconds);
            return;
        }
        _useSeconds = 0f;
        Model.CancelUseCharge();
    }

    /// <summary>Eases the pose toward the target and drives the model from the distance moved and the flags.</summary>
    /// <summary>Whether the server reports the player dead: the body falls over as the player's own does and stays
    /// down on its death's last frame until the respawn stands it back up.</summary>
    public bool IsDead { get; private set; }

    private (Vector3 Eye, Entities.Taming.RiderPose Pose, float Yaw, Vector3 Sway, Quaternion Tilt)? _ride;

    /// <summary>Seats the player on a mount this client shows (its eye on the seat, how it sits, the yaw the mount faces and its seat's sway and tilt), or lets it
    /// off (null); set each frame by <see cref="Player.Riding.Rides.PinRemoteRiders"/>.</summary>
    public void Ride((Vector3 Eye, Entities.Taming.RiderPose Pose, float Yaw, Vector3 Sway, Quaternion Tilt)? ride) => _ride = ride;

    /// <summary><paramref name="chunks"/> is the mirrored world, read for what no flag carries: a body in a rope's
    /// strand that is off the ground climbs (<see cref="PlayerBodyProbe.OnClimbable"/>).</summary>
    public void Update(double deltaTime, ChunkManager? chunks = null)
    {
        if (deltaTime <= 0.0)
            return;

        var dt = (float)deltaTime;
        Model.DeathFall = IsDead ? MathF.Min(1f, Model.DeathFall + dt / RespawnPrompt.DelaySeconds) : 0f;
        var blend = MathF.Min(1f, dt * 15f);
        Eye = Vector3.Lerp(Eye, _target, blend);
        // A rider sits on its mount as this client shows it, at rest on the seat
        if (_ride is { } ride)
        {
            Eye = ride.Eye;
            _prev = Eye;
            _prevY = Eye.Y;
        }
        Yaw = MathUtils.DampAngle(Yaw, _targetYaw, LookRate, dt);
        Pitch = MathUtils.Damp(Pitch, _targetPitch, LookRate, dt);
        AdvanceGrapple(dt);

        var flying = _flags.HasFlag(NetPlayerFlags.Flying);
        // A swimmer counts its climb or dive too (swimming follows the look), so one heading straight down still
        // strokes (PlayerModel.AutoSwimStroke)
        var swimming = _flags.HasFlag(NetPlayerFlags.Swimming);
        var speed = _hasPrev && !flying
            ? new Vector3(Eye.X - _prev.X, swimming ? Eye.Y - _prev.Y : 0f, Eye.Z - _prev.Z).Length() / dt
            : 0f;
        var vy = _hasPrev ? (Eye.Y - _prevY) / dt : 0f;
        // The heading along and across the look, which tips a swimmer toward where it is going.
        var step = _hasPrev ? Eye - _prev : Vector3.Zero;
        var yawRad = MathUtils.ToRadians(Yaw);
        var fx = MathF.Cos(yawRad);
        var fz = MathF.Sin(yawRad);
        var headingForward = (step.X * fx + step.Z * fz) / dt;
        var headingSide = (-step.X * fz + step.Z * fx) / dt;
        _prev = Eye;
        _prevY = Eye.Y;
        _hasPrev = true;

        // No flag bit is left for a climb: the mirrored cells say whether an airborne body hangs on a rope
        var climbing = !flying && _flags.HasFlag(NetPlayerFlags.Airborne) && chunks != null
                       && PlayerBodyProbe.OnClimbable(Eye, chunks);
        // A ledge hold holds the body as the ground does: the hang and climb pose is the whole of it
        var airborne = _flags.HasFlag(NetPlayerFlags.Airborne) && !climbing && _ledge == null;
        AdvanceUseCharge(dt);
        AdvanceMining(dt);
        AdvanceGlide(new Vector2(step.X, step.Z) / dt, dt);
        Model.SetLook(Yaw, Pitch);
        Model.SetLedge(_ledge?.Progress, _ledge?.WallYaw ?? 0f, Yaw);
        Model.SetRide(_ride?.Pose, _ride?.Yaw ?? 0f, _ride?.Sway ?? Vector3.Zero, _ride?.Tilt);
        // A shield in the offhand is what a guarding player raises; anything else guards with the main hand (a sword)
        var shield = OffhandId != 0 ? ItemRegistry.TryGet(OffhandId)?.Guard : null;
        var guard = shield ?? ItemRegistry.TryGet(HeldId)?.Guard;
        Model.SetGuard(_flags.HasFlag(NetPlayerFlags.Guarding) ? 1f : 0f, shield != null,
            guard?.RaisedRotation ?? default);
        Model.Update(dt, speed,
            sprinting: _flags.HasFlag(NetPlayerFlags.Sprinting),
            grounded: !airborne,
            verticalVelocity: airborne || climbing ? vy : 0f,
            sneaking: _flags.HasFlag(NetPlayerFlags.Sneaking),
            swimming: swimming,
            swimForward: headingForward, swimSide: headingSide,
            floating: _flags.HasFlag(NetPlayerFlags.Floating),
            flying: flying, flightSpeed: step.Length() / dt, climbing: climbing);
    }
}
