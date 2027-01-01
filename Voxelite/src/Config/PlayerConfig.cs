namespace VoxelEngine.Config;

/// <summary>
/// Player tuning: the break overlay, the camera and swing feel (sprint FOV, strafe tilt, hit-stop,
/// throw zoom), the water depth states, charged throws, the slime block bounce and the bandage.
/// </summary>
public static class PlayerConfig
{
    // --- Mining ---
    // The block-breaking crack sprite (assets/textures/environment/break_progress.png) is a
    // vertical strip of this many square frames, top frame first and blank (0 % damage). The
    // progress 0..1 picks the frame; uBreakProgress's alpha is only the crack shape, so the
    // opacity below is what keeps the black cracks from fully hiding the block underneath.
    public const int BreakOverlayFrames = 8;
    public const float BreakOverlayOpacity = 0.6f;
    // How long a block somebody stopped mining keeps its damage (BlockWear), and how far away its cracks still draw
    public const float BlockWearSeconds = 10f;
    public const float BlockWearDrawBlocks = 32f;

    // --- Name tags over the other players (NameTagRenderer) ---
    // The gap from the eye to the name's foot, and its capitals' height up to the full-size distance, past which the name
    // grows with distance to keep its size on screen
    public const float NameTagLiftBlocks = 0.45f;
    public const float NameTagCapHeightBlocks = 0.16f;
    public const float NameTagFullSizeBlocks = 9f;
    // How far away a name shows, and over how many blocks before that it fades out
    public const float NameTagRangeBlocks = 64f;
    public const float NameTagFadeBlocks = 12f;
    // Names drawn at once
    public const int NameTagCapacity = 32;

    // --- Camera and swing feel (Camera, SprintFov, StrafeTilt, SwingHitStop) ---
    // Degrees the view widens by at a full on-foot sprint, added to the base FOV and the punch
    // pinch. The 10x flight sprint widens exactly as far, never further (SprintFov clamps the
    // speed ramp at the on-foot sprint speed).
    public const float SprintFovExtraDegrees = 5f;
    // How fast the widening eases in and back out (MathUtils.Damp rate, per second)
    public const float SprintFovEaseRate = 6f;
    // Degrees the view rolls toward a full sideways strafe (a lean into the move), added to the run
    // sway, the hit kick and the death roll. Off while flying and while dead.
    public const float StrafeTiltDegrees = 1.5f;
    // How fast the tilt eases in and back to level (MathUtils.Damp rate, per second)
    public const float StrafeTiltEaseRate = 8f;
    // A dodge's view (DodgeRules): the degrees the view leans over with the body in a side slide (away
    // from where it slides), and the blocks the eye sinks as the body drops into it. Both are back at
    // nothing when the dodge ends.
    public const float DodgeViewRollDegrees = 8f;
    public const float DodgeViewDipBlocks = 0.55f;
    // Hit-stop: a punch or slice that connects holds the swing (and the punch pinch) at its impact
    // pose for a beat, a light swing for HitStopSeconds and the heaviest punch for
    // HitStopHeavySeconds, never past HitStopMaxSeconds. Cosmetic only: the world, the mobs, their
    // recoil, the player's movement and attack pacing never stop.
    public const float HitStopSeconds = 0.15f;
    public const float HitStopHeavySeconds = 0.2f;
    public const float HitStopMaxSeconds = 0.25f;
    // The most of a swing's remaining post-impact time a hold may take. The rest of the swing replays
    // faster after the hold, so a frozen swing still ends exactly when it would have and nothing that
    // waits on it (the slice combo's next swing, the next jab) is ever delayed. A punch, whose
    // follow-through is short, therefore holds for less than HitStopSeconds.
    public const float HitStopMaxRecoveryShare = 0.7f;
    // Creative-flight pose (FlightPose): the legs trail back and bend, and the torso leans, up to the
    // caps below at FlightFullSpeed blocks per second (the 10x flight sprint is 80, so it holds the caps
    // from half of it); the legs also sway out of step, a little (FlightHoverSway of the full sway)
    // even when hovering
    public const float FlightFullSpeed = 40f;
    public const float FlightBlendRate = 6f;
    public const float FlightSpeedEaseRate = 5f;
    public const float FlightTrailHip = 0.5f;
    public const float FlightTrailKnee = 0.9f;
    public const float FlightRestKnee = 0.12f;
    public const float FlightLean = 0.45f;
    public const float FlightSwayHip = 0.2f;
    public const float FlightSwayKnee = 0.2f;
    public const float FlightHoverSway = 0.35f;
    public const float FlightSwayRate = 2.6f;

    // The pick follows the hit cadence but stays readable under extreme speed or slow effects.
    public const float PickMinSeconds = 0.1f;
    public const float PickMaxSeconds = 0.6f;

    // An axe's chop (SwordSwing.AxeChop) lasts the axe's hit gap, held between these (seconds)
    public const float AxeChopMinSeconds = 0.25f;
    // A creative player holding the mine button breaks the next block only this many seconds after
    // the last one (the press itself breaks at once), so a tap never takes the block behind it.
    public const float CreativeBreakRepeatSeconds = 0.2f;
    public const float AxeChopMaxSeconds = 0.8f;

    // Break kick (BreakKick): a landed mining hit on a block harder than the min nudges the view,
    // rising to the max strength at the full hardness (a trunk, an ore); the hit that breaks the
    // block kicks the final factor harder
    public const float BreakKickMinHardness = 6f;
    public const float BreakKickFullHardness = 24f;
    public const float BreakKickMaxStrength = 0.25f;
    public const float BreakKickFinalFactor = 1.6f;

    // Throw charge zoom (ThrowZoom): degrees the view narrows by at a full throw charge, added to the
    // base FOV, the sprint widening and the punch pinch. A spring follows the charge and springs back
    // on release; its rate in Hz and damping ratio (below 1 overshoots a touch wider on the release).
    public const float ThrowZoomDegrees = 4f;
    public const float ThrowZoomSpringHz = 2.2f;
    public const float ThrowZoomSpringDamping = 0.55f;

    // --- Water depth states (WaterImmersion, PlayerPhysics) ---
    // The share of the body (PlayerHeight) under the fluid surface from which a body with its eye
    // still above it floats rather than wades; the eye going under is always a swim.
    public const float WaterFloatShare = 0.5f;
    // Wading (under WaterFloatShare) walks, at this share of the walk speed: a lighter slowdown than
    // swimming's, with the normal jump.
    public const float WadeSpeedFactor = 0.75f;

    // --- Crouching and backing up (PlayerPhysics) ---
    // Shares of the base walk. Backing up is as slow as a crouch, and the two multiply when a crouched body backs up.
    public const float SneakSpeedFactor = 0.4f;
    public const float BackingSpeedFactor = SneakSpeedFactor;

    // --- Crouch edge slowdown (CrouchEdge, MathUtils.CrouchEdgeSpeed) ---
    // A crouched body on the ground slows on each axis as its footing toward that axis's move runs out: the margin
    // is how far it can still go before no part of its footprint stands on a block (the tipping point). Full speed
    // with CrouchEdgeSlowStartMargin or more left, easing down to CrouchEdgeMinSpeedFactor (the strongest damping)
    // at CrouchEdgeFullSlowMargin, held there until the margin runs out and the body falls.
    public const float CrouchEdgeSlowStartMargin = 0.45f;
    public const float CrouchEdgeFullSlowMargin = 0.12f;
    public const float CrouchEdgeMinSpeedFactor = 0.08f;

    // Blocks per second a body climbs or descends a rope (a climbable block), and how far either side of the
    // cell's center its strand can be grabbed
    public const float ClimbSpeed = 3.2f;
    public const float ClimbGrabHalfWidth = 0.2f;
    // Sprint on a rope: holding sprint while climbing up is a faster climb that drains stamina like a sprint does
    // (ClimbSprintDrainFactor times CombatConfig.SprintDrainPerSecond; an empty pool climbs at ClimbSpeed), and
    // holding it while descending is a slide at RopeSlideSpeed blocks per second, a free fall's speed after about
    // 5 blocks and short of what a long drop reaches. The slide bills no fall damage: the rope holds the fall
    // (PlayerBodyProbe.HoldsFall), and a body leaving the rope's end falls from there at the speed it has
    public const float ClimbSprintSpeed = 4.6f;
    public const float ClimbSprintDrainFactor = 1f;
    public const float RopeSlideSpeed = 18f;
    // The climb pose: how fast it eases in and out, and the radians of the hand-over-hand cycle per block climbed
    public const float ClimbBlendRate = 10f;
    public const float ClimbReachPerBlock = 3.2f;
    // Floating: a body in deep water with its eye above the surface (and one that has not dived,
    // even with the eye under) settles where this share of it is under. Its vertical speed eases at
    // FloatSettleRate (per second) toward FloatBuoyancy (per second) times its height error, capped
    // by the swim sink and rise speeds; the pair is near critically damped, so it settles without
    // bobbing through the surface.
    public const float WaterFloatRestShare = 0.7f;
    // Ground within this many blocks under the feet makes the water shallow: Space then swims
    // straight up at once instead of waiting for a stroke.
    public const float ShallowSwimDepth = 2f;
    public const float FloatBuoyancy = 2.5f;
    public const float FloatSettleRate = 6.4f;

    // --- Charged throws (ThrownProjectile) ---
    // Right-click in the air charges a throwable, release throws it. Damage scales from half
    // at a tap to full at a full charge, and the launch speed scales the same way.
    public const float ThrowChargeSeconds = 0.9f;
    // How much sooner than its pause allows a server still takes a client's next bolt (ThrowBolt), for the network's jitter
    public const double ThrowBoltSlackSeconds = 0.15;
    // The walk speed factor while a throw is wound up or a bow or slingshot drawn (no sprint): aiming is slow going
    public const float ChargeMoveFactor = 0.45f;
    // A shot or a throw launched on the move strays from the crosshair (AimSpread): within a cone whose half angle
    // grows this many radians per block a second of the body's speed above AimSpreadDeadSpeed, up to AimSpreadMaxRadians
    // (a fall reaches it quickly; a slowed walk with a drawn bow strays a degree or two)
    public const float AimSpreadDeadSpeed = 0.5f;
    public const float AimSpreadPerSpeed = 0.012f;
    public const float AimSpreadMaxRadians = 0.12f;
    public const float ThrowMinCharge = 0.5f;
    public const float ThrowSpeed = 40f;
    public const float ThrowLifetimeSeconds = 5f;
    // Radians per second a tumbling projectile (a thrown bone, ThrowFlight.Tumble) turns end over end: about two turns
    public const float ThrowTumbleRate = 13f;
    // A throw that sticks (a javelin) quivers on its buried tip as it bites: this many swings over this long, the
    // first this many degrees off its heading, ringing down to still (ItemDrop.ShownHeading).
    public const float ThrowStuckQuiverSeconds = 0.7f;
    public const float ThrowStuckQuiverCycles = 4.5f;
    public const float ThrowStuckQuiverDegrees = 6f;

    // --- Bow shots (BowShot) ---
    // A released draw shoots the bow's ammo. Speed and damage climb from BowMinPower of the bow's own at the
    // least release to all of it at a full draw, along an ease-in so a half draw is still a weak shot; only a
    // full draw is critical. An arrow flies longer than a throw, it travels further.
    public const float BowMinPower = 0.2f;
    public const float BowArrowLifetimeSeconds = 8f;

    // --- Thrown drops: a player's Q-drop or a landed throw waits this long before anyone can
    // collect it, so the thrower does not snap it straight back up. Mined and mob drops keep the
    // short ItemDrop grace. ---
    public const float ThrownPickupDelaySeconds = 2f;

    /// <summary>How fast an arrow that glances off a body proof against it springs back, and the upward speed on top.</summary>
    public const float ArrowGlanceSpeed = 2.5f;
    public const float ArrowGlanceLift = 2f;

    // --- Crafting stations (CraftingStations): a recipe that names a station (a workbench) crafts only within this many
    // blocks of one, measured from the eye to the station cell's center; the local player rescans this often (seconds).
    // No shorter than World.InteractionReach, so a bench a click opens is always one that crafts.
    public const float CraftingStationReachBlocks = 7f;
    public const float CraftingStationScanSeconds = 0.25f;

    // --- Slime block (the block "bounce" flag): a body that lands on one is thrown back up at
    // this share of its impact and bills no fall damage; below the minimum it just rests ---
    public const float SlimeBlockBounceRestitution = 0.8f;
    public const float SlimeBlockBounceMinSpeed = 5f;

    // --- Sink blocks (the block "sink" flag, SinkLayer): blocks per second a player body standing
    // in a sink block's soft top layer descends until it rests on the solid part ---
    public const float SinkBlockSpeed = 0.6f;

    // --- Mob platforms (the entity "platform" flag, MobPlatforms): a body coming down onto a platform mob's top
    // is caught when its feet began the frame no deeper than PlatformCatchBlocks under it, and one already riding
    // stays caught while its feet are within PlatformStickBlocks above it (a platform sinking away under it) ---
    public const float PlatformCatchBlocks = 0.4f;
    public const float PlatformStickBlocks = 0.3f;

    // --- Bandage (ItemUseAction.Heal): HP one restores, spent from the stack ---
    public const int BandageHealAmount = 20;

    // --- Drowning (Breath): air with the eye under water, refilled once it is out; at zero air a
    // blow lands every tick ---
    public const float AirSeconds = 15f;
    public const float AirRefillPerSecond = 10f;
    public const float DrownTickSeconds = 1f;
    public const int DrownDamagePerTick = 10;

    // --- Suffocation (PlayerHealth.UpdateSuffocation): a head stuck in a block takes a blow every tick ---
    public const float SuffocationTickSeconds = 0.5f;
    public const int SuffocationDamagePerTick = 5;

    // --- Passive regeneration: out of combat (no damage taken or dealt for RegenDelaySeconds) the
    // pool refills; sprinting slows it by RegenSprintFactor (0 would halt it) ---
    public const float RegenDelaySeconds = 8f;
    public const float RegenPerSecond = 1.5f;
    public const float RegenSprintFactor = 0.25f;

    // --- Armor (ArmorRules): a blow keeps at least this much through any armor, by what dealt it; a source
    // with no entry keeps GearConfig.UniversalMinDamage. Drowning, suffocation and magic (burning, frostburn) ignore
    // armor. ---
    public const int ArmorMinDamageMob = 2;
    public const int ArmorMinDamageFall = 3;
    public const int ArmorMinDamageLava = 3;
    public const int ArmorMinDamageCactus = 1;

    // A mob's blow loses armor's points flat; the world's (a fall, lava, a cactus) loses only a share of itself, rising
    // with armor up to the source's top at ArmorShareFullAt points, so heavy armor never makes the surroundings harmless.
    public const float ArmorMaxShareFall = 0.4f;
    public const float ArmorMaxShareLava = 0.25f;
    public const float ArmorMaxShareCactus = 0.4f;

    /// <summary>The armor at which a world blow loses its source's whole top share: about a full steel set.</summary>
    public const int ArmorShareFullAt = 44;
}
