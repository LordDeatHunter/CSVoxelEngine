# Entity animation and animation juice

Blockbench clips and the `EntityAnimator`, the powered machines' moving parts, springs, mob life cycle, player secondary motion, camera and HUD feedback.

### Entity animation

Entity rigs come from Blockbench. **Groups may nest**: `BbmodelPart.Parent` names the enclosing group
(null at the top level), and the goblin keeps `Head`, `ArmL` and `ArmR` under `Torso`. Group origins
are absolute in the file. `BbmodelGeometry` applies element rotations about their origins and composes group
rest rotations from child to parent. It bakes the result into joint-relative vertices and model-space pivots. The
project's top-level `animations` array is parsed by `BbmodelLoader.ReadAnimations` into GL-free
`AnimationClip`s (`BbmodelData.Animations`, in file order):
- **Loop modes:** `loop`, `once` and `hold`.
- **Tracks:** per-bone `rotation`/`position`/`scale` tracks keyed by group uuid, or by the animator's
  `name`.
- **Interpolation:** `linear`, `catmullrom` and `step`, using Blockbench's segment rule: catmull-rom
  when either end key is catmull-rom, step when the earlier key is step, otherwise linear. Components
  are interpolated as raw Euler values, as Blockbench does.
- **Events:** the `effects` animator's `timeline` keyframes become the clip's sorted events. The name
  is the trimmed `script`; sound and particle keys are ignored.
- **Values:** a data point may be a number or a numeric string. A Molang expression, an unknown
  channel, `bezier` or any other interpolation, and an animator naming a group the outliner lacks all
  throw, naming the file and the animation.
- **Unanimated files:** a file without `animations` loads exactly as before.
- **Cleared faces:** a cube face whose texture the author cleared (`"texture": null`, a wall's side that stands
  against another cube) is left out of the mesh, like a disabled one.
The **sign and order convention** lives in one place, the comment above `BbmodelLoader.ReadAnimations`,
taken from Blockbench's `BoneAnimator.displayRotation`/`displayPosition`:
- A rotation `(x, y, z)` in degrees becomes engine Euler `(-x, -y, z)`, applied X first, then Y, then
  Z (Blockbench's 'ZYX' order, `AnimationClip.RotationFromDegrees`).
- A position in pixels becomes `(-x, y, z) / 16` blocks, in the parent bone's space.
- Scale is unchanged.
- +X is the model's right (`ArmR`) and -Z its front, so a Blockbench author types a **negative** x to
  raise a hanging arm forward.
- **Blockbench 5 files.** The lines above are how a file up to format 4.x stores its keys (every generated
  model). Blockbench 5 applies a Generic model's keys as stored: opening an older file it negates rotation
  x and y and position x, and it saves `meta.format_version` 5.0 with those values, which are the engine's
  own, so `StoresPreviewSigns` reads such a file without the flip (there a **positive** x raises a hanging
  arm forward). A 5.x file also keeps each group's name, origin and rotation in a root `groups` array and
  only its uuid and children in the outliner (`GroupData` reads either layout), and embeds its skin as a
  data URL. `boar.bbmodel` and `dire_boar.bbmodel` are such files, saved from Blockbench itself.
If a clip ever plays mirrored, fix the loader, never the clips.

**`EntityAnimator`** (one per entity, GL-free, no per-frame allocation) has two layers:
- **Locomotion** crossfades the `idle` and `walk` clips by horizontal speed through `MathUtils.Damp`
  (a flyer's animator crossfades `idle` and `fly` by its 3D speed, see "Flying mobs").
  The walk plays back at a rate that scales with speed against the animator's reference speed.
- **Action** runs a one-shot clip (`Play("throw")`). Replaying the clip that is already running is
  ignored, and a different one replaces it. The action overrides only the bones its clip keys, with an
  `ActionBlendSeconds` smoothstep in and out, so it returns exactly to the locomotion pose at its end.
`SetGait(idle, move, referenceSpeed, blendSeconds)` swaps the locomotion pair (a deer's walk for its run), fading
from the old pair to the new over `blendSeconds` (`GaitBlendSeconds` unless the caller names its own: an animal
lying down in its `sleep` clip takes `WildlifeConfig.SleepSettleSeconds`), and `CutAction()` ends the running action early, blending it out without
firing the events it skipped (see "Wildlife").
`ConsumeEvent(name)` returns true exactly once per play, when playback crosses the event time.
`GetPartMatrix(part, rig, feet, facingYaw)` composes the parent chain in System.Numerics row-vector
order: scale, rotation, then pivot delta plus animated translation, then the parent, down to the root
`RotY(facing) * T(feet)`. `HandAnchor(part, ...)` is that matrix dropped to the part's lowest cube; it
is where the goblin's held flint is drawn (`Goblin.HandPart` = `ArmR`, `Goblin.HeldStoneScale`). The
player's `PlayerModel` still poses procedurally and ignores `Parent`.
For rotated groups, `RigPose` applies scale and rotation in the joint’s rest axes and translation in the parent’s axes.
The chain composition itself is `RigPose.PartMatrix(pose, part, rig, root)` (`Entities/Posing/`), generic over an
`IBonePose` (a bone's animated local transform): the animator is one, and `ClipPose`, one clip sampled at one time with
no layers and no blending, is the other. A mob is drawn from **one pose a frame**: `RigSkeleton` (one per rig, in
`RigMeshes`) resolves every part to an index once and `Pose` fills a matrix per part, parents first, bit for bit what
`PartMatrix` gives part by part; `RiggedMob.PoseFor(skeleton, frame)` keeps that array for the frame, so the shadow
casters, the entity pass and the water mirror share it. A mob that poses its parts its own way overrides `PosePartsAt`
(or `PoseParts`). A mob out of the view is never posed: `RigSkeleton.Reach` bounds how far any part can get from the feet
over every clip, and `RiggedMob.DrawRadius` grows it by the body effect, so one that can draw farther out must override
`PoseReach`. A chest's lid is posed that way (`ChestModel`, see "Chest model and lid").

The goblin's **content contract** is enforced at startup by `Goblin.ValidateContent`, which the
`GoblinManager` constructor calls. The model must provide:
- the groups `Torso`, `Head`, `ArmL`, `ArmR`, `LegL` and `LegR` (`Goblin.RequiredParts`);
- the clips `idle`, `walk`, `throw` and `melee`;
- a `release` event on `throw` and an `impact` event on `melee`.
A missing piece throws, naming the model file. The clips' keyframes may be retuned freely in
Blockbench; the clip and event names may not change. The hurt clip overlays the current action.
The generator writes each goblin rig with a 192x192 skin and two texels per model unit.
The shared UV packer reads `texels_per_unit` before rounding each face size (default 1).

### Machine motion (the powered blocks' moving parts)

A power block's model names its moving parts ("Models" in `content-blocks-items.md`); `PartPose` (GL-free,
`Content/Models/`, `PartPoseTests`) turns one part, the cell's turn and the machine's work cycle into the part's
matrix in the model's own space (`Local`), and `Placement` lays that into the cell for any facing or upright shape
with `Senses` giving the way each authored axis turns there, so a mirrored or upended machine turns with its shaft.
Two drives:
- **network**: the cell's angle, `PowerNetwork.Angle` times the cell's ratio (`PowerManager`, a gearbox's slow side
  included). It advances only while the network turns, so a stalled, jammed, declutched or unpowered run stops where
  it is and goes on from there; axle stubs, the saw blade, the washer's reel, the engine's flywheel, beam, piston and
  valve rod and the gear plates use it.
- **work**: the machine's work cycle 0..1, `MachineMotion` (`Simulation/Power/`, one per `MachineManager`, both on
  the server and in a client's mirror). `MachineManager.WorkCycle` is the real cycle when the
  machine really works, the same rule on both sides from mirrored state: a bellows always (its stroke clock), a trip
  hammer while the station under it has work its stack pays for, an assembler while a recipe is picked (a client
  cannot see the chests, so it strokes whether or not they hold the ingredients), a stamp mill, sawmill, washer, spring coiler or cutter
  while it holds something its recipes take (`Progress / Seconds`). `MachineMotion.Step` follows that target at the
  machine's own pace (its cell speed over `MachineManager.CycleSeconds`) with a clamped correction
  (`MachineMotionConfig.MinCatchUpRate`..`MaxCatchUpRate`), never backward and frozen at speed 0, so starting,
  stopping, a speed change or a late snapshot never snaps a part; without work the stroke runs out to its rest and
  stays there. The cycle wraps when the real action lands, so the hammer's head meets the work as the hit does.

A spinning wheel and a loom stand in no network: `PowerPartPasses` reads their `QuernManager` state instead, one work cycle a
turn (`QuernState.Angle`), and two shares that size their `grow` parts, `load` (`Loaded01`: the lint on the distaff, the warp)
and `unit` (`Worked01`: the yarn on the spindle, the cloth). DevStudio shows them full of material and through a unit a turn.

The curves are `PartPose.Curve`, picked by a part's `curve` and built from the `MathUtils` easings with their shares
in `MachineMotionConfig`: `hammer` is a slow eased lift, a hang and a fall that accelerates into the hit, `stamp` a
cam's lift and a drop, `puff` a quick squeeze, a hold and a slower refill, `press` a ram driven down, a dwell and a
return; `crank` and `sine` are a connecting rod's. `PowerPartPasses` only gathers and draws: frustum-culled
part chunks (`ChunkManager.PartChunks`), one instanced draw per part mesh, no per-frame allocation. DevStudio's
MACHINES tab plays every one on the timeline (`MachinePreviewState`), and `visual-examples/machine-anims.json` films
them in the world, running and stopped, in two facings.

### Animation juice (springs, mob life-cycle, player secondary motion)

`PoseBuilder` times the grounded gait to the same stride as footstep dust. Each knee folds during
forward recovery and straightens for contact. The opposite elbow drives forward, keeping some bend
through a sprint. A squared cosine eases the vertical motion into each footfall.

`Spring.cs` is the one velocity-carrying damped spring (`Impulse`, `Step(target, dt)`; frequency in
Hz, damping ratio below 1 rings); `MathUtils` also has `EaseOutBack`, `EaseOutElastic`,
`EaseOutBounce` and `EaseInOutCubic`. Use them instead of a linear fade wherever something should
overshoot or jiggle.

- **Mob life-cycle** (`Mob.cs`): every mob has a spawn pop (`SpawnProgress`), a death
  (`BeginDying`/`IsDying`/`DeathProgress`/`IsRemovable`, `DeathSeconds` per kind), a hit recoil spring
  (`HitKick`) and an eased `HitFlash`; an active status effect tints it through `uStatusTint`, mixed
  under the flash (see "Status effect schema"). A killed mob **rolls its loot at once**, then stays in the
  manager's list (still drawn, no longer a target, a threat, a saved or broadcast mob or part of the
  live count) until its death has played; `MobDirector.RefreshMobs` skips dying mobs, the spawn caps use
  `LivingCount`, and a client's `Remove` (the server stopped reporting it) starts the death instead of
  popping it. `AnimateMirror` advances the clocks of mobs a client never simulates.
- **Slime**: squash and stretch ride one under-damped spring (`Slime._squash`): a 0.2 s crouch before
  each hop (the launch waits for it), a stretch kick on take-off, a landing kick in proportion to the
  fall, an idle breath, a collapse into a lingering pool of gel on death and an overshooting pop-in.
- **Goblin**: its facing eases (`Mob.TurnToward`); `RiggedMob.BodyEffect(feet)` (the goblin's and the hell mobs') is the pose the clips
  cannot give (a lean that follows the walk, the hit flinch, the death fall and shrink, the spawn pop)
  and the renderer multiplies it onto every part and the held flint. The goblin and chieftain rigs, skins and clips are generated by
  `tools/generate-goblin-clips.py` (re-running is byte-identical, `--check` verifies): a quick scouting idle and springy gait for the
  regular goblin, a shield-forward stride for the chieftain, a planted throw and distinct melee swings (the `release` at 0.42 s and `impact` at 0.30 s are pinned by gameplay
  pacing) plus the optional `hurt`, `death` and `spawn`, the chieftain's `guard` and `guard_break`, and the looping
  `sleep` a dungeon sleeper lies in (`RiggedMob.Doze`, taken as its whole gait; torso and legs are separate roots, so
  both lean back flat and share one drop). `EntityAnimator.PlayOverlay` plays `hurt` as
  an **additive overlay** (translation added, rotation composed) so a hit never cancels a throw or
  swing; `spawn` is an ordinary action; `death` is a **held** one (`EntityAnimator.PlayHeld` from
  `RiggedMob.PlayDeathOnce`, on the authoritative side and on mirrors): it plays once, then keeps its last frame at
  full weight until the body is removed, never easing back to the idle pose, and no later `Play` replaces it.
  Skeletons and their king set `ShedsBones`. On death the animator freezes and `BoneFall` releases each rig
  group and held item about its mesh center. Each piece sweeps its rotated bounds against the loaded
  terrain with `BoxSweep`, rebounds and slides off edges before shrinking. `RigMeshes` shares each
  piece across passes and advances fixed steps to the death clock, including on client mirrors.
  Pieces are cosmetic. They do not edit the world or collide with one another.
- **Arm frames** (`ArmOverlays.ApplyArmFrames`): the base arm is a forward flex plus a yaw, so both
  bones stay in one plane and it cannot reach out sideways. Poses that need that are given as an upper
  arm *roll* (abduction about the front axis, then flexion about X, then yaw; the left arm mirrors the
  roll and yaw) and a forearm *flexion plus bend*, slerped over the base frames by a weight
  (`LimbFrames.UpperFrame`/`ForeFrame`/`Blend`). With the arm held out the elbow's X hinge is the vertical axis, so
  a plain forearm flexion swings it forward in the horizontal plane and a bend about Z lifts it up. In
  use: the **jump** (arms out to the sides, a soft elbow, both knees folded under; a sprint jump trails
  them back), the **punch** (the elbow flares out and forward at the chamber with the forearm folded to
  the front, the weight `Retract * (1 - Extend) * (1 - Recover)` fades it to nothing at full extension
  where the IK frame on the aim line takes over, so the elbow swings in and forward through the thrust),
  the **throw charge** (the upper arm out to the right and a little behind the body, the forearm bent up
  at about a right angle, the shoulders wound back toward the throwing side, then a whip forward and a
  settle) and the **swim stroke**. The hand anchor follows the forearm frame, so the held item does too.
- **Offhand actions** (`PlayerModel.ArmsSwapped`): every action is authored for the right arm, so while one the offhand took (a right-click placement, use, cast, throw or draw; `Punch`, `Cast`, `StartThrowCharge` and `StartUseCharge` take an `offhand` flag, a blade swing clears it) plays, `PoseBuilder.SwapArms` trades the idle arm joints, the acting arm runs in the right slot and `BodyPartMatrices` mirrors each slot's arm chain onto the other side across the torso frame (`PoseMods.Mirrored` flips the torso twist and roll the IK and the authored-yaw correction see; the arm-driven twist and pull roll flip too). The hand anchors follow: the left anchor takes the aim-following rotation mirrored, the right one just carries. The swap ends with the action. Remote players play it too: the server notes `NetPlayerAction.PunchOffhand` for an offhand placement or use (`World.Actions.TryPlaceSelectedBlockAt(..., out offhand)` tries the main hand then the offhand like the client's click, `LastUseOffhand`) and `ThrowOffhand` for an offhand throw (`ThrowAction.OffhandThrows`: the offhand throwable only when the main hand holds none); a cast has no offhand variant, since the server casts only the main hand's staff.
- **Eating** (`UsePose.Eat`, `EatingPose`) uses the item's timed charge for the lift, three bites and return.
  The acting arm reaches a target relative to the head, mirrored for the offhand. First person extends the
  reach to account for the body offset. Each bite nods the head and scatters falling crumbs tinted from
  the food sprite at its held transform. The update loop emits them once per contact, independent of render passes.
  The same contact plays the food's `use.sfx` centered locally or at the held food for other players.
  Canceling lowers the arm without further crumbs. DevStudio's Use preview follows the selected food's duration.
- **Drinking** (`UsePose.Drink`, the same `EatingPose`): the default pose of a timed `drink` or `restore_mana`, so the tea, the
  cordial, the mana draught and a sip of milk out of a bucket. The hand comes to the mouth as for a meal, then the cup tips
  (`EatingPose.Tip`, a turn about the hand's X) half way by the first swallow and on until it is empty, the head leaning back
  with it (`EatingPose.Nod`). Two swallows sound the drink's `use.sfx` (`drink`) at the mouth, with no crumbs, and the use adds
  no third.
- **Bandage wrap** (`UsePose.Wrap`, `Player/Posing/WrapPose.cs`, the strip `WrapStrip`, its colors `WrapPalette`):
  every timed `heal` item that is not eaten (the default pose of `use.action` `heal` with `use.seconds`, so the
  `bandage` and the `mummy_wrap`). On the item's use clock the free arm comes up across the body (in the slots: the
  acting arm is the right one and `ArmsSwapped` mirrors an offhand use, which puts the strip on the right forearm), the
  head nods toward it, and the winding fist goes round that forearm `WrapPose.Turns` times in the forearm's own space,
  the first turn slowest (`WrapPose.WoundAt`); each winding sounds once (`hit_plant` group, a stand-in). The strip grows
  with the hand as thin plates on the forearm's four faces in winding order, climbing in a staircase, in the three
  lightest colors of the item's sprite, with a loose end to the fist (`WrapStrip.Pieces`, drawn by
  `PlayerPasses.DrawWrapStrip` and DevStudio; a sleeve or glove leaves a wider gap, `ArmorLook.Covers`). Every turn is
  on by 80 % of the use; the rest is the tug (`WrapPose.TugAt`): a pull past taut held a little short of it to the end.
  **The use taking effect is the one cue** (`PlayerModel.CompleteUseCharge` -> `WrapPose.Complete`): from that moment
  the strip fades (`WrapPose.Opacity`, blended without depth writes), the heal aura rises round the body
  (`HealAura`, see "Heal aura" below; emitted once by `WrapPose.Emit` in the update loop) and the arms go back, together
  with the heal's own `use.sfx`, which the same use plays. Locally the cue is the completed use itself (a client's is
  its prediction of it, the very frame it plays the heal sound); on a remote body it is the server's applied use (see
  "Remote timed uses" in `multiplayer.md`), never its own clock. A use let go or refused (`Cancel`) has no cue: no
  fade, aura or heal sound; the strip unwinds from where it was within `UnwindSeconds` per whole strip and the arms
  ease back from wherever they were, the winding hand staying where it was round the arm. A press while the last use is
  still easing out starts at nothing wound and carries the old weight and strip out under the new use, so the pose never
  pops; a healed strip still fading is gone at once. A bandage at full health starts no wind-up
  (`HealItem.HasUseTarget`, `IItemUseWorld.CanHeal`). DevStudio: `BANDAGE` (the whole use and the heal) and `UNWRAP`
  (let go at 55 %), on the selected item's use time; `visual-examples/bandage.json` films it.
- **Heal aura** (`Particles/HealAura.cs`, tuning `ParticleConfig.HealAura*`, `HealPlus*`, `HealGlow*`): a named
  effect any healing can show (only the bandage wrap does so far). Green pluses (`FireParticleKind.Heal`, shape code 5
  in `fire-particle-fragment.glsl`: a 9x9 pixel plus in two greens lit from the upper left inside a darker edge, its
  own fixed colors so it reads on grass, sand and at night) stand in a loose ring round the body at different heights,
  come up one after another, rise gently with a slight sway (no gravity, no bounce, no wind drift) and fade as they
  climb, over one faint soft green glow (`HealGlow`) that swells and is gone within the moment. For the healed player's
  own first-person view the pluses stand farther out beside the look, from chest height up, the arc before the look
  kept empty and no glow, so they rise through the edges of the view.
- **Bow draw** (`UsePose.Bow`, `BowPose`): an item whose `use.pose` is `bow` (the `bow`, the `webshot_bow` and the `slingshot`; all two-handed, `hands: 2`; the slingshot is a `bow.fork`, held upright with its fork facing the shooter by `BowString.HeldFork` instead of the edge-on, bending bow below, the bands from its prong tips to the pouch drawn by the same string code; DevStudio `DEV_STUDIO_SELECT=slingshot` with the `BOW` mode shows it) is always held in the left hand and shot like an archer shoots while the timed use charges. **The pose is the body's own: first person shows the very same hold from the eye, with no first-person targets, turn, scale or shoulder cheats** (only the string is thinned there, `BowString.Thickness`); a rule the tests hold (`FirstPersonShowsTheVeryHoldTheBodyHasFromOutside`). What first person adds is where the whole body stands: it is tipped about the eye with the look as the bow comes up (`BowPose.FirstPersonTip`, applied to the root in `BodyPartMatrices`; nothing without a back offset, so outside views, other players and the shadow are untouched), so the arms and the bow keep the low right corner they have at a level look at every pitch instead of crossing the view on a steep look up (`ARaisedBowIsHeldInTheSamePlaceOfTheFirstPersonViewAtEveryPitch`, `ARaisedBowsArmsStayBelowTheCrosshairInFirstPerson`; `visual-examples/bow-pitch.json` films it). At rest the selected bow is carried by the left arm (`PlayerModel.HoldingBow`, set beside `HoldingLantern` by `LocalPlayer`, `RemotePlayer` and DevStudio; the smoothed `BowCarry` moves the carrying pose from the right arm to the left through `PlayerModel.LeftCarryShoulder`/`RightCarryShoulder` and the elbow twins, which `PoseBuilder` and `FlightPose` read; `BowPose.CarryShoulder`/`CarryElbow`): the hand low before the hip, the arm nearly straight, the right arm hanging free. The bow's `display` rotation is not used in the hand (only its scale): `BowString.Held` puts its grip (`BowProfile.Grip`) on the left fist (`HeldItemPose.BowFist`) and at rest lays it low across the front of the body, nearly ready, the upper limb out to the right and up, the string toward the body (`CarryChord`/`CarryBelly`); the draw's weight turns it upright on the aim, canted a little, its limbs out along the aim, squashed along the chord and deepened across it by the tension (a sprite cannot bend, so this is the flex). `HeldItemPose.BowMatrix` is the one definition the game and DevStudio share. In the draw the body turns side-on, the left (bow) shoulder leading (`BowPose.RootTwist` for the hips and `TorsoTwist` for the waist, added to the mods in `BodyPartMatrices` with the head turned back by the same amount so it keeps looking down the arrow). Both fists are put on the arrow's line by a two-bone solve (`ArmSolver.Reach`, laid over the arm frames by `BowPose.ApplyArm`; `BodyPartMatrices.BowArm` picks the bow slot, mirrored while the offhand acts): `BowPose.Hands` gives the bow hand out along the aim from the anchor (`JawAnchor`: back past the corner of the jaw, under the ear; bent before the chest as the bow comes up, pushed out nearly straight at full draw) and the string hand `Pull` of the way back from the string (a `BraceHeight` behind the grip) to that anchor, the elbow high and behind; the targets are worked out in the world from the head's eye and brought into the torso's space, so they hold whatever the torso does and at any look pitch. The weights are functions of the use charge: `BodyWeight` (the bow up, the hand on the string) rises over the first third, `Pull` starts a little before that ends, `DrawWeight` is how closely the nock follows the string hand and `Tension` how hard the bow is bent. It holds at full draw and, when the button is let go (`PlayerModel.CancelUseCharge` from a real draw), the string snaps straight within `BowPose.SnapShare` of `ReleaseSeconds`, the string hand slips back past the anchor (the follow-through), the bow rocks forward about its grip (`Kick`) and only then do the arms come down; the camera narrows with the draw like a throw's charge (`Camera.ThrowCharge` is fed `Player.BowCharge`). The string is drawn by code (`BowString`, `PlayerPasses.DrawBowString`): two lit rods of the bow's `string.color` from the limb tips to the nock, which sits midway between the tips at rest and follows the string hand's fist by `DrawWeight`, and while drawn the ammo lies nocked from the nock across the bow just above the grip (`BowString.ArrowRest`, `BowString.NockedArrow`; each arrow of a volley bow, side by side, `NockedOffset`), as the shape and at the size it will fly (the arrow's 3D model). DevStudio's `BOW` mode (which draws the string and the nocked arrow too) and the `draw`/`nock`/`halfdraw`/`loose`/`shoot` player ops show it (`nock` and `halfdraw` hold the draw with the hand just on the string and half pulled); `visual-examples/bow.json` films the rest, the draw in all three views, a shot in flight and the arrow stuck in a wall.
- **Ledge hang and climb** (`Player/Posing/LedgePose.cs`, the gameplay is "Ledge climbing" in `player-systems.md`): `PlayerModel.SetLedge(progress, wallYaw)` (null for none) holds the pose; `LedgePose` follows the progress with a short damp and blends the whole pose in and out (`Blend`, `LedgeConfig.PoseBlendRate`). Both hands sit on the top edge in body space (`HandOnEdge`: down the body as it rises, back toward the chest as it goes over), solved onto it by `BodyPartMatrices` with the arm IK the pour uses; the legs hang a little bent, the right knee steps up onto the edge in the rise's second half and the left follows over the top, and the torso leans into the wall then over it and straightens on top. The body faces the held wall (`WallYaw`: `LedgeGrip.WallYaw` locally, the wire byte's axis on a remote, DevStudio's body yaw in the preview), so the look turns freely; `PlayerModel.DrawnBodyYaw` turns it from the free yaw to the wall by `Blend`, so it turns back without a snap after letting go. The head faces the wall too, level whatever the torso's lean (`BodyPartMatrices`), with only a slight tilt toward the view (`HeadTiltYaw`, `HeadTiltPitch`: a sine of the view's angle off the wall, so a view turned right round never flips it from one side to the other), and in orbit the body's own yaw is held on the wall rather than turned by W (`PlayerPhysics`); the held items are hidden past `HidesHeld`. The same progress poses the local player in F5 and every remote player (from the `PlayerList` ledge byte). DevStudio mode `ledge` loops hang, half a climb, the slide back and a full climb (`PlayerPreviewState.LedgeProgressAt`).
- **Codex Arcana** (`Player/Posing/BookPose.cs`, `PlayerModel.Book`, tuning in `BookConfig`): while the book is the held item
  the right hand carries it open in front of the chest and off to that hand's side, under the middle of its spine (`BodyPartMatrices.BookArm` solves
  the arm to `BookPose.PalmPoint`; the other arm is free and the usual held-item pose is skipped), in first person low in view so both pages can be read.
  A book in the offhand slot is the same pose mirrored onto the left hand (`BookPose.InLeftHand`); with one in each hand only the main hand's is drawn. `Scanning` raises it toward
  the eyes, `TurnPage` flips a page from right to left over `PageTurnSeconds`, `Flourish(color)` starts the learned
  burst, and every `CornerLiftEverySeconds` a page corner lifts and settles. A remote player gets the same from the
  held item id and `NetPlayerAction.BookScan`/`BookLower`/`BookPage`/`BookLearned`.
  DevStudio's `BOOK` mode (`DEV_STUDIO_PLAYER_ANIM=book`) previews it.
- **Crucible pour** (`Player/Posing/PourPose.cs`, tuning in `PourConfig`): while a held crucible's pour into a mold runs (see "Casting" in `recipes-and-metalworks.md`) the pourer brings it down over the mold and tips it. One progress (`PlayerModel.PourProgress`, set going by `PlayerModel.SetPour(pouring, target)`) runs up over `PourConfig.LowerSeconds` while the pour shows and back down when it stops, so letting go plays the same motion in reverse; `PourPose.Lower`, `Tip` and `Stream` are staged `MathUtils.SmoothStep` shares of it (it comes down over the first `TipStart`, tips after, and the stream runs once the tip passes `StreamStart`). The body bows by `Lower` (`PourPose.ApplyBody` in `PoseBuilder.Finish`: torso lean, hip and knee bend, a small sink), and the right arm is put on a hold point `HoldHeight` over the mold by a two-bone solve (`BodyPartMatrices.PourArm` -> `PourPose.HandTarget`, never further than `ReachShare` of the arm, -> `PourPose.ApplyArm` with `ArmSolver.Reach`). The held crucible is its placed bowl model (`modelInHand`), and `PourPose.Tipped` carries it level on the palm (only its yaw and the place of its bottom are kept from the hand, so the metal lies flat whatever the wrist or the first-person view pitch, like a hanging lantern) and tips it on the palm toward the mold by up to `TipDegrees`, past level; the molten pool inside fades as it tips and the stream (`StationPasses.DrawPourStream`, square molten columns in `StreamSegments` pieces, the mold's metal color) falls from the lip facing the mold along `PourPose.StreamPoint` (level out of the lip, dropping with the square of the way, a small sway) onto the mold's pocket surface (`PourView.EndOf`). The local player shows it from `PourView.LocalPouring` (its held right-click's `RightClickAction.PourHoldCell` still aimed at, the mold still taking metal and the crucible holding it), so a client's crucible comes down on the press; a remote player from the player list's pour cell (`RemotePlayer.PourCell`, the server's `CastingManager.FlowingCellOf`). DevStudio's POUR mode (`PlayerPreviewState.Pour`: held, then let go, over a mold `PourMoldOffset` ahead of the feet) shows the body and the tipped bowl without the stream; `visual-examples/crucible-pour.json` (`VOXEL_TIME=147`) films it in the world, first person and third.
- **Glider** (`Player/Posing/GlidePose.cs`, the gameplay is "Glider" in `player-systems.md`): `PlayerModel.SetGlide(open, bank, speedShare)` holds the pose, eased in and out. Both fists sit overhead on the leaf's grips (`HandAt`, rolled with the bank), put there by the arm solve the ledge uses (`BodyPartMatrices`' `HoldArm`), the legs trail behind and the body leans forward by the speed, with a slow sway. The glider's model hangs between the fists as posed (`PlayerModel.GetGliderMatrix`, `LeafFrame`: unfurling with an overshoot, banked, its nose after half the look's pitch) and is drawn by `GliderPass` for the local and the remote players, with a shadow for the local one. Nothing else is drawn in the hands meanwhile (`PlayerModel.HidesHeld`, shared with the ledge). A remote player's bank and speed come from its mirrored look and motion. A **parachute** (`SetGlide`'s `parachute`, the giant banana peel) is held by its stem, both fists together over the head, the legs dangling: `ParachuteFrame` hangs it narrow and long, springs it out past its width as it opens and sways it over the grip, level whatever the look. DevStudio's `glide` and `parachute` modes preview the two.
- **Sap tap** (`Player/Posing/ReachPose.cs`, shared with the grappling hook's arm): while a sap extractor drains a tap hole (see "Rubber trees and tapping" in `trees.md`) `PlayerModel.SetTap(tapping, holePoint)` eases the right arm toward the hole (`BodyPartMatrices.TapReach`), holding the extractor's tapered end against the bark. The local player shows it from `TapDrips.LocalHole` (singleplayer: `TapManager.FlowingHoleOf`; a client: its held click's `RightClickAction.TapHole` while still aimed at), a remote player from the player list's tap hole (`RemotePlayer.SetTap`). DevStudio's TAP mode (`PlayerPreviewState.Tap`, a hole `TapHoleOffset` ahead of the feet); `visual-examples/rubber-tapping.json` films it first person and from the shoulder.
- **Axe split** (`SwordSwing.AxeSplit`, `PlayerModel.StartAxeSplit`): an axe blow on a log standing on a stump plays the finisher's overhead shape (`SwordMotion.AxeSplit`, the chop's pose at `StumpConfig.SplitSwingSeconds`, a slow blow) and the split lands at its impact share (`LeftClickAction.UpdateSplit`). DevStudio's `AXE SPLIT` mode and the `player` op's `axesplit` action show it; `visual-examples/stump.json` films the whole split.
- **Hammer strike** (`SwordSwing.HammerStrike`, `SwordMotion.HammerStrike`): a member of the `hammer` tag (`Mining.IsHammer`) works a station with the chop's overhead shape at a smith's timing instead of a punch: a lift that hangs at the top, a short hard strike, the hammer lying dead on the work for a beat (the lag after the hit) and a slow draw back, so the swing (`BloomeryConfig.HammerSwingSeconds`, cut to the hammer's hit gap when that is shorter, `PlayerModel.StartHammerStrike`) fills most of the gap to the next blow. The blow starts a wind-up ahead of the hit, inside the hammer's own gap (`LeftClickAction.UpdateWorkStationHit`), and the hit lands as it comes down with a hit-stop (`UpdateStrike`), whether or not the button is still held. The hit throws forge sparks off the work instead of chipping the station (`LeftClickAction.ForgeSparks`, `ParticleConfig.ForgeSpark*`, more and a harder view kick on the hit that finishes the recipe), and any tool's hit jolts the pile lying on the station: each piece jumps, spread flat and knocked askew, the upper ones further (`Juice/WorkHitJolt`, drawn by `SmithingPasses.DrawPile`, timed by `WorkHitPulses`, which reads hits off the station state as it is drawn so a client's mirror and other players' blows jolt too); a blow whose aim left the station lands nothing, and the hotbar is locked meanwhile (`LeftClickAction.IsBlowInFlight`, shared with the split). DevStudio's `HAMMER` mode and the `player` op's `hammerstrike` action show it. Other players still see a punch on the hit.
- **Scythe reap** (`SwordSwing.ScytheReap`, `SwordMotion.Reap`, `ScytheConfig.ReapSeconds`): a scythe's only swing, one wide mowing sweep. The arm winds far out to the right and a little behind, low, the body coiled after it and bent over the ground; the strike carries the blade flat across the front to far out on the left, edge leading (the axe's blade roll: one edge), the whole body turning through it with the weight held low (`DipHeld`); it rests there a beat and then the body unwinds slowly, drawing the scythe back to the carry over the second half of the swing, so the swing is far longer than any of a sword's. It leaves a slice trail like a blade (`SliceTrailSystem`). `ReapSwing` (GL-free) paces it for `BladeAttack.UpdateScythe`: no second swing before the first is over, the strike and the harvest once at `SwordMotion.ImpactProgress`, halfway through the sweep from right to left (see `sweep` in `content-blocks-items.md`). Other players see it as `NetPlayerAction.ScytheReap` with its swoosh. DevStudio's `REAP` mode (`DEV_STUDIO_PLAYER_ANIM=reap`, with `DEV_STUDIO_SELECT=iron_scythe`) and the `player` op's `reap` action show it; `visual-examples/scythe.json` films it mowing a planted field.
- **Dodge** (`DodgeMotion`, `PlayerModel.StartDodge(DodgeDirection)`; the gameplay is `PlayerDodge`, see "Dodge" in `player-systems.md`): a slide along the ground, as pure functions of the dodge clock (`PlayerModel.DodgeProgress`, `CombatConfig.DodgeSeconds` long). `DodgeMotion.Weight` drops the body into the pose at once, holds it through the skid and stands it back up at the end; it is 0 at both ends, so the pose equals the base pose before and after. To a side the whole body leans over about its feet, away from where it slides, so the feet lead (`DodgeMotion.BodyLean`, multiplied into the root in `BodyPartMatrices`), the torso takes part of that lean back out (`DodgeMotion.TorsoRoll` into `SecondaryMotion`'s torso roll), the leading leg is stretched out and the other folded under (`DodgeMotion.Apply`, laid over the finished pose in `PoseBuilder.Finish`), and the low hand goes down to the ground while the high arm is flung out (`DodgeMotion.Arm`, arm frames laid by `ArmOverlays`). Backward it is a low lunge skidding back: the body pitched forward over a deeply bent left leg, the right leg stretched out behind, the left hand down in front and the right arm swept back, dropped so both feet stay on the ground. A diagonal (`BackLeft`, `BackRight`) is the side slide leaned a little less and pitched forward as well. The hand anchors lean with the body (`BodyPartMatrices.Anchor`). `PlayerModel.DodgeLeans` is off for the local first-person body (`LocalPlayer`: `Camera.ShoulderBlend` is 0), which stays under the eye while the view dips low and leans over with a side slide instead (`DodgeRules.ViewDip`/`ViewRoll` in `HeadMotion`, `PlayerConfig.DodgeView*`). The slide scuffs the ground like a sprint's footfalls (`GroundDust.UpdatePlayer`). Remote players play it from `NetPlayerAction.DodgeLeft`/`DodgeRight`/`DodgeBack`/`DodgeBackLeft`/`DodgeBackRight`. DevStudio's `SLIDE L`, `SLIDE R`, `SLIDE B`, `SLIDE BL` and `SLIDE BR` modes (`DEV_STUDIO_PLAYER_ANIM="slide left"`, `"slide right"`, `"slide back"`, `"slide back left"`, `"slide back right"`, fed the dodge's own speed) and the `player` op's `slideleft`, `slideright` and `slideback` actions (the pose alone) show it; `visual-examples/dodge.json` films the real thing.
- **Cast feedback** (MG-10, cosmetic only): a staff cast plays `PlayerModel.Cast`, `PlayerModel.CastDuration` (0.45 s) of `CastMotion` (GL-free pure functions of the cast clock): the right arm raises the staff over the head-front, thrusts it straight forward with a snap (an ease-out) and a small forward lean (`CastMotion.Lean` into `SecondaryMotion`'s torso pitch), recoils a little and eases back, its weight 0 at both ends so the arm leaves and returns to the base pose without a jump; `PoseBuilder` lays it after the throw, and `BodyPartMatrices` counts it as an authored right arm. `LocalPlayer.CastSwing` (the right-click chain's staff branch, and the `player` op's `cast` action, gesture only) adds a light view pinch (`SpellConfig.CastFovKickDegrees`). The server rebroadcasts an accepted cast as `NetPlayerAction.Cast`, which `RemotePlayer` replays. The rest is `Magic/SpellFeedback`, the `SpellCaster.Feedback` hook (never built on a headless server): for the local player's own accepted cast the `spell_cast` sound (`spell_fizzle` on a fizzle, singleplayer only, since a client never learns of one) and a burst of `SpellSparks` at the bolt's launch point in the element's status tint (`SpellSparks.ColorOf`, else `BoltDefaultColor`; gray on a fizzle); on a client a cosmetic preview of the bolt (`SpellBoltPreview`: `SpellProjectile`'s flight and stop test, trail and impact sparks and the impact sound, never a strike, effect or cell write). While a channel is held (`PlayerModel.Channeling`, set from `PlayerContext.Channel` for the local player and from `RemotePlayer.Staff` for a remote one) the body eases into a separate hold pose by `PlayerModel.ChannelHold` (damped at `ChannelHoldRate`): the arm lowered and out ahead (`CastMotion.HoldShoulder`/`HoldElbow`) and the staff leveled forward (`CastMotion.StaffTilt`, a display-space roll added to `PlayerModel.HeldItemRotationOffset`: `ThrustTiltDegrees` at the thrust of a plain cast, `HoldTiltDegrees` through a hold), so the tip is off the view axis and the beam is seen running from it in first person and from the shoulder camera; an offhand staff keeps its rest angle. A staff with a blossom (the living staff) opens it by `PlayerModel.BlossomOpen`: through a cast's gesture (`CastMotion.Weight`) and for as long as a channel is held or a spell charged (`PlayerModel.ChargingSpell`, set beside `Channeling`), up to `HeldPetal.OpenDegrees` a petal. DevStudio's `channel` mode plays a cast into a two-second hold and out again. A remote player's cast reaches the others as a `SpellFxKind.Cast` (protocol 100,
emitted by `SpellCaster.CastFor` on a server, except to the caster, once per new cast): its burst in the element's color
(`SpellCaster.CastColor`, gray on a fizzle) and its `spell_cast` or `spell_fizzle` sound, played by `SpellFeedback.Play`;
the gesture itself (`NetPlayerAction.Cast`) is silent. `SpellEffects` plays `spell_impact` where a real bolt lands, positionally, at most once an update; on a server it goes to the players near it except the caster (see "World sounds"). The wavs come from `tools/generate-spell-sfx.py`. DevStudio's `CAST` mode (`DEV_STUDIO_PLAYER_ANIM=cast`, with `DEV_STUDIO_SELECT=wooden_staff`) and `visual-examples/animations-cast.json` (`VOXEL_TIME=147`) show it. Remote players' bolts arrive as `SpellFx` (see "Spell visuals in multiplayer").
- **Axe chop** (`SwordSwing.AxeChop`, a fourth swing that is not in the sword's chain): an item in the `axe`
  tag (`Mining.IsAxe`) swings a chop from the side (a flat sweep across the front from the right, the elbow straightening into the blow) instead of a punch whenever `LocalPlayer.PunchSwing` runs, through
  `PlayerModel.StartAxeChop(seconds)` over the same `SwordMotion` shape machinery and `BladeSwingFrame`. An axe has one edge, so its shape's `BladeRoll` is the sword's plus a half turn: the edge (the sprite's -X side) leads the right-to-left sweep instead of trailing it, and its `DisplayRoll` is the sword's negated, since the half turn mirrors that lean: the shaft stays out past the hand through the strike rather than folding back across the body (checked by filming `player axechop` from the shoulder view and cropping the head). Its length
  is the axe's hit gap (`LocalPlayer.AxeChopSeconds`, held within `PlayerConfig.AxeChopMin/MaxSeconds`), and while
  mining `LeftClickAction.UpdateBlockBreaking` starts the swing ahead of each hit by the shape's impact share of that
  gap, so the blade comes down as the hit lands (the first hit of a break lands at once, so that one chops a beat
  late). A hit on tree wood also shakes leaves loose from the canopy above it (`TreeShudder` into
  `LeafParticleSystem.BurstCells`, `ParticleConfig.TreeShudder*`), and a heavy hit nudges the camera (`BreakKick`).
  Chopping a **natural** tree's wood (tree wood whose state is not `WoodState.Detached`; a placed log never) keeps its
  damage **for good** (any other block keeps its cracks a while, see "World intents" in `multiplayer.md`):
  `LeftClickAction.KeepDamage` (through `MinedDamage`) stores the damage and the side face of the first
  hit in the world's `ChunkManager.ChopDamage` (`WoodDamage`), a break of that cell seeds its damage from it, so
  releasing, retargeting or switching tools never heals it, and it is saved with the world (`wood-damage.bin`,
  `WoodDamageCodec`, written by `WorldPersistence` when its version moved, read in the `World` constructor before any
  chunk meshes). The cell is cleared when it is mined (`Chunk.RemoveBlockAt`) or felled (`BlockEditor.FellWood`); a
  multiplayer server keeps and saves it too, judging a break from it and keeping what a `BreakAbort` dealt, and a
  client mirrors the server's (see "Multiple players and chat"). A full-cube trunk cell shows that damage as its
  hit face cut by a **slit**: the whole width of the face from the first hit, a few pixels high (it never grows
  taller), and deeper with every hit (`WoodDamage.BiteDepthPx`, at least 1 px after any damage and `MaxDepthPx` only
  at the break): `RecordChop` remeshes the chunk when the slit gets deeper (`ImmediateRemesh` takes a chunk position) and
  `TreeWoodEmitter.EmitEaten` draws the cube minus that box (each cell face as the bars around the hole, the box's
  walls in the log's end-grain tile, a cap where the neighbor hides a face, so it is never see-through; a cut that
  reaches the cell's side also opens the neighboring face). It is cosmetic (the hitbox stays the whole cube), it
  replaces the crack overlay for that cell (`LeftClickAction.ShowsEatenFace`; the mining pop is the cell's own chunk
  geometry, so it pops bitten), and a hit on a top or bottom face still keeps the damage but shows the
  usual crack overlay. A **thin** cell (node and tubes) shows the same slit in its own shape: `ThinWoodBite` cuts a
  slab across the node on the hit side, perpendicular to the wood's run (`ThinWoodBite.RunAxis`, the axis of the
  cell's parent direction: horizontal across a trunk or root, vertical across a horizontal limb; as wide as the cell,
  deeper with the damage but scaled to the node's width so a twig is never severed, always a core left), subtracts it from every box of the cell and draws the pieces
  whole with the walls in end grain; `RecordChop` remeshes for it exactly as for a full cube.
  A **wide trunk** is chopped a row at a time (`ChopRow`, see "Chopping a wide trunk" in `trees.md`): the slits of
  neighbors cut in the same face run on as one, since `EmitEaten` walls a cut off at the cell's side only as far as the
  neighbor's is shallower (`VoxelEmitter.CutDepthBeside`), so `KeepDamage` remeshes every chunk the row touches.
  DevStudio's `AXE` mode and `visual-examples/animations-axe.json` (`VOXEL_TIME=147`) show it.
- **Slice** (`SliceMotion.SlicePhase`): a whole-body motion in uneven phases of the same 0.7 s: a slow
  wind-up that coils the body (to 0.26), a strike about twice as fast as before centered on the impact
  (0.26..0.49, a steeper `EaseInOutCubic` through the middle) and a long eased recovery, so the contrast
  reads as a snap. The arm sweep is only part of it: the whole body turns about the feet
  (`SliceMotion.SliceBodyYaw`, the legs counter-turning by `SliceLegCounter` so the feet stay planted), the shoulders
  turn further (`SliceMotion.SliceTorsoYaw`), the knees and hips sink into the strike and the torso dips. The hand
  also travels a diagonal on every slice, from `SliceStartRaiseBlocks` above the chest line (so the cut
  starts high, not horizontal) down to just `SliceEndDropBlocks` below it (`SliceMotion.SliceDiagonal`, through the
  same re-solved arm as the chest-height drop), whichever way the swing goes. The slicing **arm is held out in front,
  nearly straight, at chest height** (`SliceMotion.SliceArmShoulder`, `SliceArmElbow`): the carrying pose (elbow bent 75
  degrees, forearm up, which made the hand look held up by the elbow) is eased into it as the stroke ramps in. The
  **blade is carried by the wrist**: its tip points along the forearm (so it follows the arm's sweep and is
  always across the direction the hand travels, never turned up mid-cut), rolled about its length by
  `SliceBladeRoll` (cocked on edge, not laid flat) and cocked up from the forearm by `SliceBladeCant`, and through the main part of the cut (`SliceMotion.SliceMainWeight`: eased in at the end of the wind-up,
  full through the strike, out over the start of the recovery) turned about the vertical by `SliceBladeYawOffset`
  (+45 degrees in the engine's yaw convention, so the tip leads ahead of the hand's travel; mirrored for the
  return); in
  `GetHandAnchorMatrix` the wrist orientation takes over from the body-space one by the stroke. The tip therefore
  sweeps out to the wind-up side, forward as the hand crosses the middle and out to the far side (mirrored for the
  return).
  On top of that the pose adds a **display-space offset** to the held blade through the main part of the cut
  (`PlayerModel.HeldItemRotationOffset`, from `SliceBladeDisplayYawDegrees` / `SliceBladeDisplayRollDegrees`):
  degrees in the item JSON's `display.rotation` order `[pitch, yaw, roll]`, which `Item.DisplayMatrix(offset)` and
  the debugger's `ItemDisplayEditor.DisplayMatrix(offset)` add to the item's own rotation, so the blade is drawn
  at yaw -145 / roll 70 mid-cut and at its JSON yaw -90 / roll 45 at rest. **That is how a mid-animation held-item
  pose is tuned**: in DevStudio scrub the timeline to the frame, slide Rot yaw / Rot roll until it reads
  right, and put the difference from the JSON values into those constants; the sliders keep showing the JSON
  values (what SAVE TO JSON writes), since the offset is the pose's, not the item's. The yaw part mirrors for the
  return swing and the roll does not: for a display yaw of -90 that makes the return's blade the exact mirror image
  of the first swing's.
  The **shoulder socket** (`LimbFrames.ShoulderSocketInward`, 0.09) slides the joint in toward the torso as an arm lifts off
  hanging (`LimbFrames.SocketWeight`), so a raised arm stays seated on the body instead of hinging on a point 0.1 outside it
  with a gap; the punch IK includes it. `SliceImpactProgress` (where the damage lands) is the middle of the strike. Filmed by
  `visual-examples/animations-slice.json`.
- **Blade swing frames** (`Posing/BladeSwingFrame`): everything the body reads of a blade swing in progress (the
  arm's sweep yaw, the shoulder and elbow it is eased to by the stroke, a hand lift re-solved through the arm, the
  body's turn, twist, roll, dip and lean, the shoulder pull, the wrist carry's roll, cant and yaw and the display
  offset) is one struct, `PlayerModel.Blade`, built by `SliceMotion.FrameAt` for a slice and `SwordMotion.FrameAt`
  for a sword swing. `BodyPartMatrices`, `SecondaryMotion`, `ShoulderReach` and `HeldItemRotationOffset` read only
  that, so a new swing is a new shape, never a new branch in the body code, and only one blade swing plays at a
  time (`StartSlice` cuts a sword swing short and `StartSword` a slice).
- **Sword** (`SwordMotion`, one `Shape` record per `SwordSwing`): a long blade is swung from the shoulder, not
  carried across at chest height, so each swing drives the shoulder flexion and the elbow themselves (a wound
  value through the wind-up, carried to a far value through the strike) instead of an extended arm plus a hand
  drop. The **cut** (0.85 s) winds the arm high over the right shoulder, the elbow folded so the blade lies back,
  the body coiled toward it, then sweeps across and down to low on the left with the body turning hard (a
  `BodyYaw` wider than the slice's) and dipping at the impact; the **back cut** (0.75 s) is its mirror in side and
  height, low on the left rising to high on the right, a little quicker; the **chop** (1.1 s) raises the arm
  straight overhead with the blade cocked behind the head, reaching the top three quarters through its wind-up
  and holding there (`WindupReach`, the anticipation), then whips the arm straight down the front while the torso
  folds forward (`Lean`) and the weight drops to full depth by the impact (`HeldDip`, deeper than any cut), rests
  at the bottom (`HoldEnd`) and unwinds slowly. The wrist carries the blade as in the slice: the cuts keep the
  slice's edge roll, cant, leading yaw and display offset (mirrored for the back cut), the chop carries the blade
  straight along the forearm, so it points down and forward at the bottom of the blow. The far poses are placed
  for the first-person view as much as the third (the comment above the shapes has the two rules: a forward fold
  tips the arm down with the torso, a turn toward the sword side swings that shoulder behind the eye), so every
  impact is on screen while a wind-up may rise out of the frame and a follow-through may leave it. Each
  swing's damage lands at its own `Impact`, which the hit-stop holds at. DevStudio's CUT, B-CUT and CHOP
  modes and `visual-examples/animations-sword.json` (`VOXEL_TIME=147`, the three swings from the shoulder camera,
  then the cut and the chop in first person) show them. The shapes: the cut comes down
  from high right to low left, the back cut rises the other way, the chop goes over the head and straight down
  the middle with the blade pointed down at the end, the chop sinks and folds the body further than a cut, no
  swing snaps at either end, every shoulder stays on the torso.
- **Whips** (`Whips/WhipPose`): the arm goes out low to the right and up before the shoulder, where it stays in a first-person
  view and strains back while the hold charges, and is thrown ahead by three quarters of the lash's flight. The hit-stop holds arm and lash at the
  crack. The lash itself is no clip: `WhipGuide`'s curves on `WhipChain`'s springs (see "Whips" in `entities.md`).
- **Grip and leading edge** (`HeldItemPose.SpriteSpace`, `BladeHold`, the item's `blade` in `content-blocks-items.md`): a blade's sprite is drawn about its `grip` texel (the middle of its handle), so `display.translation` is where the grip sits in the hand and every display rotation, swing offset and guard turn pivots in the fist instead of about the sprite's center; all blades share one translation, so a dagger is gripped exactly like a sword. The same sprite-space matrix carries a `flipped` hold (a half turn about the blade's length, the sprite's (1, 1) diagonal through the grip: the cinder sword, the brood and the fang dagger, edge forward at rest) and the **wrist turn** for a single-edged blade: every swing names the side of a blade held at rest that leads its blow (`BladeSwingFrame.LeadingEdge`: the slice, its return, the cut and the back cut lead with the sprite's right side, the chop and the heavy blow with its left), and when the edge as held (`BladeHold.HeldEdge`) is the other side `HeldItemPose.EdgeTwist` turns the blade half round about its length by the swing's `Stroke`, in over the wind-up and out over the recovery, so it never snaps (a flipped blade whose edge then matches is not turned, so there is no double flip). The main hand only; first person, the shoulder camera, remote players (the trail too uses the remote's held item when it is a blade, `SliceTrailSystem.SwungBlade`), DevStudio and a mob's `held` (grip and flip, no swing) all go through it. The slice trail runs off the sharp side (`SliceTrail.BladePoint` with `Edge`, `ParticleConfig.SliceTrailEdgeOffset`). The rule: every slice and sword item has a grip, held at the same spot of the fist, which stays there through every swing; each single-edged blade's edge leads at the impact of each of its swings, both ways, and its trail runs ahead of the blade's middle; a flipped hold swaps the sides and keeps the grip and the tip.
- **The neck in first person** (`Player/Posing/NeckClearance.cs`): the head is not drawn there, so the torso's open top must
  never be in the frame. `Shift` takes the posed torso and the view that draws it and answers how far back the torso and the legs
  must stand for no corner of that top (a tunic's collar counted) to rise over the frame's bottom edge, at least
  `PlayerModel.FirstPersonBodyBack`; `Apply` moves those parts only, so the arms and what they hold stay where the pose puts
  them. So a pose that brings the shoulders up to the eye (`PlayerModel.FirstPersonBack` 0 while upright: the open book, a lantern) or leans
  the body needs no rule of its own. A lean's own setback (`BodyPartMatrices.LeanSetback`) is kept with a book or a lantern
  too, or the shoulders of a flying or swimming reader would swing out before the eye. `PlayerPasses` and DevStudio's first person apply it; the shadow, the mirror and the
  shoulder view do not. `visual-examples/look-down.json` films it.
- **Attachment** (`PlayerModel.GetPartMatrix`, its body in `Posing/BodyPartMatrices`): the neck and both shoulders are children of the **torso
  frame** (hip-origin, turning with the torso's lean, twist and roll), so a limb can never come off the body
  or sink into it; only the legs and the pelvis hang off the root. While a tuned pose is showing (the slice
  sweep, the cocked throw, the punch) the torso's twist is taken back out of that arm's yaw so its hand path is
  the one authored in body space; an idle arm just follows the torso round. The punch IK is solved from where
  the torso actually carries the shoulder (`PunchPose.PunchTargetFromShoulder`), not from its rest place.
  Pickaxes (the `pickaxe` tag excluding hammers) use that solve with `PickaxeMotion`'s raised and extended fist targets.
  `PlayerModel.SwingPickaxe` paces the stroke to the hit interval. The wrist trails the elbow and rotates around a
  fixed grip inside the palm. The arm and tool ease from follow-through directly into the current carry pose.
  The same held-item transform drives both cameras, remote players and DevStudio. On top of that a
  reaching arm **pulls its shoulder** a little toward where it reaches (`ShoulderReach.PullTarget`, spring-smoothed so a
  thrust or release trails and settles, at most `MaxShoulderPullBlocks` = 0.08) and the torso leans toward the
  pulled side.
- **Swim stroke animation**: `PlayerModel` runs the physics' stroke clock (`SwimStrokeProgress`, started
  by `TriggerSwimStroke` on every stroke, paddle or boost; a remote model with `AutoSwimStroke` starts its own while
  it moves, its climb or dive counted too since swimming follows the look): the arms
  reach forward together, thrust out to the sides (slightly behind the shoulders) in the first 20 %,
  hold for a beat, then creep back to the front over the rest, where the cycle rests until the next
  stroke. The legs snap straight with the thrust and draw up during the recovery, and the whole body
  tips about the hips toward the heading (`Update(..., swimForward:, swimSide:)`: forward when
  swimming ahead, back when backing off, rolled into a strafe, plus a lunge at the burst).
- **Surface float** (`PlayerModel.Update(..., floating:)`, `FloatBlend`, the `SwimPose.Float*` constants): a body at
  rest in `WaterPhase.Float` is upright and straight (`SecondaryMotion.ComputeMods` drops the swim tilt and roll by the
  float's share), its arms scull slowly beside the hips (upper arms a little out and forward, forearms
  bent forward, the hands sweeping out and in together) and its legs hang with a faint flutter. It eases
  in over the swim pose through `MathUtils.Damp` and back out during a stroke (a floater swimming off
  strokes in the swim pose) or once the body stops floating. `LocalPlayer.UpdatePlayerModel` feeds the swim
  pose only from `Float` up (a wader walks with no water pose) and `floating` in `Float`. DevStudio's
  `SURFACE` mode (`DEV_STUDIO_PLAYER_ANIM=surface`) previews it and `visual-examples/water-depth.json` (`VOXEL_TIME=147`) films a poured puddle (wade),
  the deep sea's float, a stroke hop and a dive (swim) from the shoulder camera.
- **Riding** (`Posing/RidePose.cs`, `PlayerModel.SetRide`): a rider sits astride, thighs forward and spread down the
  mount's sides (`BodyPartMatrices` rolls each thigh out by `RidePose.LegSpread`), knees bent and both hands forward
  on the reins; a flyer's rider tucks its knees higher and leans well forward over the neck; on a back too broad to straddle (`RiderPose.Flat`, the sky manta) the
  legs lie out in front, `RidePose.LegSplay` apart, and the whole rider tips with the mount (`RidePose.Tilt`, about the hips; in first person it
  stays upright, as the view does).
  Which one is the mount's `pose` (`MountSpec.Pose`). The pose eases in and out
  (`RidePose.Step`, a damp) and is laid over the gait after the swim pose (`PoseBuilder`). While it is on, the body
  faces the way the mount does (`RidePose.SeatYaw`, from `RidePose.YawOf(mount.Facing)`, blended into
  `PlayerModel.DrawnBodyYaw`), so looking around turns only the head, and it sways with the seat: `MountSway` carries
  the rest-pose seat by the mount's animated `Torso` and its `BodyEffect` (a camel's stride, a dragonfly's bank),
  which moves the drawn body (`RidePose.Sway`, added to the feet in `BodyPartMatrices`) and lifts the first-person view
  (`Camera.LiftView`), never the ride, the judge or the wire. The local player gets it from
  `Camera.Ride` and a remote one from its mount's bond and facing (`RemotePlayer.Ride`); DevStudio's `RIDE`, `FLY RIDE` and `FLAT RIDE` modes
  preview the three.
- **Player model** (`PlayerModel.cs`): the existing `Pose` is post-processed by `SwimPose.ApplySwim` and
  `SecondaryMotion.ApplyMods` (`ComputeMods`): a landing dip spring (knees, hips, torso, root drop), crouch
  (`Update(..., sneaking:)`), a swim stroke (`swimming:`), the hit flinch (`Hurt(fromFront)`), torso
  twist and sway in the gait, the slice twist and weight shift, the throw lean, the off-hand counter
  on a punch, a heavier swing for a slower tool (`Punch(weight)`), the first-person arm lag behind
  the look (`SetLook`), the equip dip (`NotifyEquip`), the body-yaw lag with a head that leads
  (`BodyYawLags`, third person and remote players only) and the death fall (`DeathFall`). The limbs
  are still not parented to the torso, so torso-only motion stays small.
- **Camera** (`Camera.cs`, its view juice in `HeadMotion.cs`): the view effects fold into `HeadMotion`'s `_bobHeight`, `_roll` and `CurrentFov`, which
  the view cache is already keyed on, so none needs a key of its own: a landing dip, a directional
  hit kick (`AddHitKick`), an FOV pinch on a swing (`PunchFov`), a crouch eye drop and the death view
  (`DeathProgress`). The **sprint FOV** widening (`SprintFov`, knobs `SprintFov*` in
  `PlayerConfig`) is its own eased term *added* to the base FOV and the pinch: the sprint key
  with movement on foot or flying, never sneaking or swimming, scaled by the speed and clamped at the
  on-foot sprint, so the 10x flight sprint widens no further. The **strafe tilt** (`StrafeTilt`,
  `StrafeTilt*` knobs) is likewise an eased term *added* to `_roll`: positive roll tips the view's up
  axis toward the camera's right, so a strafe right leans the head right, into the move; off while
  flying or dead. **Sneak** is Left Ctrl on foot (`Camera.IsSneaking`): slower, never sprinting, a
  lowered *view and model only* — the body and its collision keep their size, so the server's
  movement rules (which derive the feet from the eye) are unaffected.
  The **throw charge zoom** (`ThrowZoom`, `ThrowZoom*` knobs) is a third FOV term *added* beside the
  sprint widening and the pinch: `LocalPlayer.UpdatePlayerModel` copies the arm's `PlayerModel.ThrowCharge`
  into `Camera.ThrowCharge` (like `HoldPunchFov`), and the next head-motion update springs the view
  toward `ThrowZoom.TargetDegrees` (narrower with the eased charge, 0 with none) through an
  under-damped `Spring`, so a release or cancel springs back with a small wide overshoot, clamped at
  half the zoom. Singleplayer and a client alike (it reads only the local arm);
  `visual-examples/throw-zoom.json` films it.
- **Hit-stop** (`SwingHitStop`, `HitStop*` knobs): a punch or slice that connects
  (`LeftClickAction.UpdatePunch`/`UpdateSlice`; on a client the *predicted* connect, a mob the swing goes to by
  `Combat.GatherTargets`, since the server's verdict comes too late) calls
  `PlayerModel.HitStop`, which holds that swing at its impact pose (full extension, or
  `SliceImpactProgress`) and then replays the rest faster, so the swing still ends when it would have:
  the slice combo, the jab pace and `AttackPacing` never see it, and the world, mobs and movement
  never stop. `Camera.HoldPunchFov` holds the pinch while `PlayerModel.IsHitStopped`. DevStudio
  never requests one. `visual-examples/hit-stop.json` films it.
- **Death** plays for `RespawnPrompt.DelaySeconds` (the view tips over, the body falls), then the
  **death screen** (`MenuRenderer.DrawDeathScreen`, `DeathScreenLayout`, drawn by
  `UiPasses.RenderDeathScreen`) covers the world with the death line and a RESPAWN button, in
  singleplayer and on a client alike. While it is up `GameplayInput` stands every game input down
  (keys, mining, use, the wheel, ESC, the chat and the [E] panel; `SyncDeathScreen` frees the cursor
  and the look) and a click on RESPAWN or Enter asks for the respawn (`ClientSession.RequestRespawn`).
  There are no death drops and no bed: the respawn point stays where the world first settled.
- **Mob death poof.** A mob bursts into skin-colored chips when its death animation ends
  (`BlockDebrisSystem` + `DebrisLook.Color`, `LandingDust.SkinColor`), the same pool the slime
  splat uses.
- **Placement pop.** A placed block pops in a little too big and settles with one small overshoot.
  The mining and placement pop is the cell's own chunk geometry, grown: `BlockPopGeometry` meshes the cell with
  `CellMesher` (the chunk build's neighborhood resolve and padded snapshot, then `VoxelEmitter`, the per-cell emitter
  dispatch the chunk build itself runs) and grows the result about the block's bounds (the geometry's together with
  its hitboxes from `BlockShape.BoxesAt`, since a cube set in a wall emits one face, a flat quad that would only
  widen in its own plane instead of swelling toward the eye); `SelectionPasses.RenderBlockPop`
  only streams it. Every block, whatever its renderer, therefore pops with exactly the tiles, shape, facing, biome
  tint (baked into the vertices like the chunk's), sway and neighbor connections the world shows (a beam's stubs, a
  pane's arms, a stone's face hidden by its neighbor, a chopped trunk's bite), and a new block or renderer needs no
  pop work. It is rebuilt every frame it is drawn, so there is no cache to go stale. Each axis grows by the same
  absolute amount, so a tiny block jumps as visibly as a cube, and an axis flat in both the geometry and the shape
  stays flat.
  `BlockPopGeometry.CanPop` keeps out only what the chunk mesh draws in part or across cells (a quern's spinning top, a
  multiblock anchor, a fluid) and a placement that grows a stack; a cell the chunk mesh leaves empty (a chest, an ingot
  pile) draws no pop. A two-cell block (`TallBlock`: a door, a workbench, a sarcophagus) pops as one object: the other half's
  cell geometry joins the popping cell's and both grow about their shared middle, and the crack overlay draws
  `WholeBlock.BoxesAt`, the cell's boxes followed by the other half's (the outline: "One outline round a whole object" in
  `rendering.md`).
- **Mob hit sparks.** A punch, slice or throw that connects throws pale chips from the wound point
  on top of the floating damage number.
  The wound also spurts **gore** (`BlockDebrisSystem.Gore`, `JuiceConfig.Gore*`): droplets of the kind's `blood` (its entity file:
  omitted is red, `"none"` sprays nothing (skeletons, the Skeleton King), `{"color": [r, g, b]}` sRGB 0..255 (bluish for the
  spiders and scorpion, yellow-green for the dragonfly, and the slime's green with `"size": 2.5`, an optional multiplier on each droplet (`EntityType.BloodSizeScale`, `EntityLoader.ParseBloodSize`; default 1)); `EntityType.BloodColor`, parsed by `EntityLoader.ParseBlood`) out the far side of the blow, more on a kill. A **small body bleeds less** (`GoreAmount`): the
  `JuiceConfig` counts and sizes (the hit, the kill, the spill and the death burst's chips) are those of a body
  `GoreFullBodyHeight` tall or taller, and a shorter one sheds its share of them (at least `GoreMinScale`, always
  one), each smaller by the square root of that share, so a beetle leaves a speck.
  A dead mob's blood **stays**: the killing blow's droplets, and a spill out of the body as its corpse goes (every
  death, whatever caused it: `GroundDust.DeathPoof`, which the mob managers call when the death animation ends, on
  a client's mirrors too), are spawned with a rest (`BlockDebrisSystem.Gore`'s `lingerSeconds`,
  `BlockDebris.Rests`): a tapered bead stops on first impact and spreads into one of three randomly oriented, alpha-cut splat shapes
  (`BlockDebris.Flat`, `ModelMatrix`, `DrawTint`, drawn by `ObjectPasses`), for about `JuiceConfig.GoreLingerSeconds`
  past the corpse before it fades; a bloodless kind (`"blood": "none"`) leaves none.
  `visual-examples/gore.json` films a goblin's and a spider's stains outlasting their corpses and fading.
- **Drop landing bounce.** A drop that lands hops back up once or twice, damped by `BounceDamping`,
  so a pickup reads as physical.
- **Tool break shatter.** A tool whose durability runs out shatters into chips of its own sprite
  colors instead of just vanishing.
- **Pickup sparkle** (`Juice/PickupSparkle`, tuning in `JuiceConfig.PickupGlint*`). A few faint pixel stars
  (`FireParticleKind.Glint`, drawn additively with the embers by `FireParticleRenderer`, shape code 4 in
  `fire-particle-fragment.glsl`) wink one after another where a drop was collected, each growing dot -> plus ->
  plus without its center (`FireParticle.GlintFrameAt`, the frame passed to the shader in the phase channel) and
  going out. Their tint is the rarity's color above Common, else the item sprite's mean (`ToolShatter.ColorOf`),
  else the block's top tile (`MapColors.ColorOf`), chroma-stretched and lifted (`PickupSparkle.Tint`) so dark items
  still show and grays stay dim, never white. A merged stack sparkles once. A drop the viewing player took itself
  is collected at its own chest, so in first person its stars sit `PickupGlintOwnLead` ahead along the level
  facing (`DropPickup.Seen`). Multiplayer: the server queues every pickup as a `PickupFx` (item, rarity, position;
  `DropPickup.PendingFx`) and `ServerBroadcasts.BroadcastPickups` sends each player the ones within
  `NetPickupFxRangeBlocks` (`PickupFx` message 97, protocol 143, `PickupFxCodec`), the collector's own included
  since a client never predicts a pickup; the client plays the sparkle and the positional `item_pickup` sound
  (`DropPickup.Play`). `visual-examples/pickup-sparkle.json` (`VOXEL_TIME=147`) films gold, copper, coal and
  cobblestone pickups. `PickupFxCodecTests`,
  `GameServerTests.ACollectedDropSparklesOnEveryNearbyClientTheCollectorsIncluded`.
- **Ground dust** (`GroundDust`, owned by `World`; cosmetic, so never on a server): a landing kicks
  up chips of the block under the feet (`GroundDust.TryFindSurface`: the feet's own cell if it holds
  a stack cover like a snow drift, else the cell below), sized by `LandingDust` (nothing under
  `LandingDustMinFallBlocks`, then count and launch speed grow with the drop along
  `MathUtils.ImpactStrength`, both capped). They go through `BlockDebrisSystem.Puff` as
  `DebrisLook.Surface` chips, which wear the block's top on every face (`BlockCubeCache.GetSurface`), so
  grass dust is tinted green. The local player's landings come from `GroundDust`'s own
  `FallTracker.LandedDrop` (singleplayer and a client); a mob reports its landing with
  `Mob.NoteLanding` (the goblin's and slime's physics do) and `World` takes them after `RefreshMobs`
  (singleplayer only: a client's mobs are mirrors and never land). A slime splats its own goo instead,
  on every hop (`LandingDust.SplatCount`/`SplatSpeed`, linear in the impact like its squash kick, scaled
  by the slime's body scale `SlimeSize.Scale(size)`): `DebrisLook.Color` chips with an air id, one gray cube
  (`BlockCubeCache.GetColorChip`, `JuiceConfig.ColorChipTile`) painted through `uBiomeTint`
  with `BiomeTint.VertexTint` of the mean opaque skin color (`LandingDust.SkinColor`). Sprinting
  on foot over a `footstepDust` block (grounded, not sneaking, not in water, really moving) puffs once
  per foot strike of the gait: `PlayerModel.WalkPhase` crossing π/2 + kπ (`FootstepDust.FootfallsBetween`).
  The same footfalls (and a walking mob's every `AudioConfig.MobStrideBlocks`) play a quiet step sound of the
  block's `stepSfx` group (`Footsteps`). Each of those footfalls also leaves a **footprint** (`FootprintSystem`,
  `Footsteps.FootfallTaken`; client-side only, never saved or sent): a flat dark quad on the ground
  (`FootprintRenderer`, drawn with the depthless particles, polygon-offset, tint linearized because the scene target
  is linear light) whose opacity holds then fades (`FootprintRules.Alpha`) per the block's `footprintVisibility` and
  `footprintPersistence`; alternating feet mirror the sprite, the oldest print goes past `FootprintConfig.Max`, and a
  print is dropped when its supporting block changes. `visual-examples/footprints.json` films a trail.
- **A broken block crumbles** (`Particles/Crumble/`, `World.Particles.Crumbles`, tuning `CrumbleConfig`): every break
  (`BlockEditor.RemoveBlock`, a blast, another player's break on a client) calls `BlockCrumbles` with the block as it
  stood; one picked up whole (`pickedUp`: a standing bucket or crucible, a lantern, the last ingot or cheese wedge) does not.
  `BlockPieces` takes the cell's own chunk geometry, never a rebuilt look: `CellMesher.TryMeshAlone` (no neighbors, so
  the hidden sides are there too), `TryMesh` for what joins its neighbors (thin wood, panes, fences, beams, pipes), and the static model for
  what another pass draws (a chest, a machine). `BlockCutter` halves its solid boxes (`PieceSolids`) into uneven pieces on the
  texel grid, clips every face to each and closes the cuts with the block's own tile, a level cut with its underside; so
  the pieces fill the block exactly at first. Glass stays open (`PieceBody.Shell`) and ice is a closed lump
  (`PieceBody.Volume`), both blended by `CrumblePasses`. If a piece's center reads zero light, `EntityLight.SampleFragment`
  checks the open faces around its cell. This keeps the old solid cell's shadow off the pieces while the chunk remeshes.
  Each `CrumblePiece` moves as a `RigidBox`: impulses at its corners and at the terrain's
  edges against the open sides of the solid boxes near it (`SolidBox`), asleep once flat and still; pieces do not touch
  each other. It is pushed away from the breaker, or out of the open side when dug out of a mass (`VentSpeed`), and
  shrinks away after about a second. Leaves, swaying plants, crossed sheets, pebbles and loose piles keep the small chips
  (`BlockDebrisSystem.Burst` with `BlockDebrisOnBreak`), as does every mining hit. `MaxLivePieces` caps them all, a blast shows
  `BlastPieces` in all from a random share of its blocks, and many breaks in one frame share out their pieces. The first frames of
  a world break a few unseen blocks (`WarmUp`), so the runtime has compiled the path before a first blast. Film: `visual-examples/block-crumble.json`.
- **World-event effects** (cosmetic: singleplayer and a client, never a headless server). A blast is shown by
  `Particles/ExplosiveEffects`, all of it by the blast's radius: the boom, deeper and carrying farther the larger it is; an additive flash (`blast_flash`),
  a rising fireball (`blast_fire`), and sparks. A shell of `blast_smoke` sprites spreads out, slows and drifts with the wind.
  These one-shot strips in `textures/particles/` use the lifetimes in `data/particles/`. The camera shakes (`ShakeFalloff.Trauma`: `ExplosionConfig.ShakeStrength` inside the radius, falling off as radius /
  distance and eased to zero at `ExplosiveEffects.ReachOf`, never growing with distance). Singleplayer shows what
  `ExplosionManager.Blasts` reports for the frame; a server queues them for `NetMessage.Blasts` and each client shows those it is sent.
  A lit stick sheds sparks and smoke off its fuse (`UpdateFuses`) and lights the ground there (`FrameLighting.AddFuseLight`); film
  `visual-examples/dynamite.json`. A sand or gravel cube that settles throws a skirt of its
  own chips (`GroundDust.LandBlock` -> `BlockDebrisSystem.Skirt`, which starts each chip just outside
  the cell's sides so none spawns inside the solid block), sized by `LandingDust.FallingBlockCount` /
  `FallingBlockSpeed` from the fall (`FallingBlock.FallBlocks`, from the highest point the cube
  reached; none under `FallingBlockDustMinFallBlocks`, none under water): singleplayer reads
  `FallingBlockManager.Landings` (each cube written back as a block that frame), and a client puffs
  where a `BlockChanges` entry turns a cell into a `falls` block beside a falling-cube mirror of that
  block in the newest or previous snapshot, as if it fell `FallingBlockDustClientFallBlocks`. Lava hardening gives off steam: `FluidManager.HardenedCells` lists every
  cell contact hardening turned solid in the frame (the touching rule and a flow arriving hardened),
  and `AmbientEffects.PuffSteam` puffs `SteamPuffSmoke` pale `FireParticleKind.Steam` particles (drawn blended
  like smoke, lighter, quicker and briefer) off the top of each through `FireParticleSystem.Puff` on
  the campfire instance, at most `SteamPuffMaxCellsPerFrame` cells within `FireParticleRadius` a frame,
  since a waking cave pocket hardens dozens a frame far below; a client puffs where a `BlockChanges`
  entry turns a fluid into its own `hardensTo` block (a flow crusting against lava is missed there). The cloud boots' air jump poofs: `AmbientEffects.AirJumpPoof` plays the `poof` group
  (`SfxLibrary.PoofGroup`, `assets/sfx/poof.wav`; centered for the local player, positional for another) and puffs
  `AirJumpPoofCount` white `FireParticleKind.Cloud` particles out from under the feet through `FireParticleSystem.Puff`
  on the campfire instance: each is flung flat (`AirJumpPoofLift` of its speed up or down at most) at
  `AirJumpPoofMinSpeed`..`MaxSpeed`, braked by an exponential `AirJumpPoofDrag` (the only fire particle with drag) and
  shrinks to nothing over its `AirJumpPoofLifetime`, so the ring stops about a block and a half out. `LocalPlayer` fires
  it when `Camera.AirJumpCount` moves; another player's comes as `NetPlayerAction.AirJump` (see "World sounds")
  (`visual-examples/air-jump-poof.json`). A felled tree hitting the ground thuds: `TopplingTree.TryTakeLanding` is true
  exactly once, on the update its first hard impact lands (or it comes to rest), and `BlockEditor.ThudTree` then takes the cells the blocks
  are in (`TopplingTree.GatherLanded`, the cells `TakeDrops` drops at), bursts
  `LeafParticleBurstThud` leaves off the landed canopy, kicks the ground's dust up under at most
  `TreeThudDustPoints` points of the landed trunk (`GroundDust.TreeThud`) and shakes the camera by its
  distance to the trunk (`ShakeFalloff`, `TreeThudShakeStrength` scaled by the wood that fell over
  `TreeThudFullWoodCells`). Singleplayer only: a server skips it, and a client sees no toppling tree
  at all. Anything that enters or leaves water splashes: every body keeps a
  `WaterSplashTracker` (the player's in `BodySplashes`, a field on `RemotePlayer`, `Mob`, `ItemDrop`, `ThrownProjectile`,
  `FallingBlock` and `PrimedBlock`), which `BodySplashes` (called by `AmbientEffects.UpdateSplashes`) steps each frame through
  `WaterSplash.Track` from the body's lowest point (the player by `Camera.IsInWater`, the rest by that
  point being under its cell's fluid surface). The tracker measures the vertical speed from the body's
  own height between frames (so a client mirror's 10 Hz jumps read as the speed over the snapshot),
  seeds on its first call, ignores a teleport-sized step and treats a body still for
  `WaterSplashStaleSeconds` as still; on a crossing it reports the entry's downward or the exit's upward
  speed, and `WaterSplash.Count` / `Speed` (none under `WaterSplashMinSpeed`, growing along
  `MathUtils.ImpactStrength` to `WaterSplashFullSpeed`, the count scaled by the body: a mob by its width,
  drops and projectiles `WaterSplashSmallScale`, cubes `WaterSplashCubeScale`) size a ring of pale
  `WaterSplashColor` `DebrisLook.Color` droplets (`BlockDebrisSystem.Splash`) thrown up from the water
  top of the column crossed (`ChunkManager.GetFluidColumnTopGlobal`), never off lava. Every crossing (even one too gentle for droplets) also starts a **ripple** (`RippleSystem`, owned by `AmbientEffects.Ripples`; rule `WaterRipple`, GL-free: the leading edge runs out at a near-steady speed (`RippleSteadyShare`) over a life, a reach and a peak slope that grow with `WaterSplash.Strength`, the slope thinning with the square root of the spread (`SpreadShare`) and fading to nothing at the end, the wavelength shorter for a small body). Nothing is drawn for it: the water shader tilts its own normal by the ripple's slope, so the mirror, the refraction, the fresnel and the sun glints bend in rings (see "Water rendering": `RippleField` packs the `RippleShaded` ripples nearest the eye into `uRippleShape`/`uRippleWave`, `RippleWave` is the GL-free twin of the wave packet: calm ahead of the edge, a train of `RippleTrainWaves` waves behind it that shorten toward the back and whose crests run forward through it, calm again in the middle); only water tops within `RippleLevelTolerance` of the crossing's level take it, so a ring stops at the shore and never climbs a ledge; `ParticleConfig.Ripple*`; `visual-examples/water-ripples.json` at `VOXEL_TIME=147`). A client splashes
  its own player, the other players and the mirrors of mobs, drops, falling cubes and primed blocks, all kept by id across
  snapshots, so nothing goes over the wire. A body **falling into any fluid** (water, restoring water, oil, lava) at
  `FluidSplashMinSpeed` or more also throws up a standing splash (`Particles/Splashes`, `FluidSplashSystem`, at most
  `FluidSplashMax`): `FluidSplash` holds its size (the speed's strength times the root of the body's width), life and how far
  sheet, fingers and jet have risen; `FluidSplashMesh` gives it its shape, a sheet that opens into a crown of uneven fingers,
  a jet of strands drawn out to points (none for a body under `FluidSplashJetMinScale`, nor around an eye standing in it) and
  drops off both. No two have the same fingers (`Seed`). It is drawn as the fluid itself (see "Thrown fluid" in
  `rendering.md`), so its colors are the fluid's own; `ParticleConfig.FluidSplash*`;
  `visual-examples/fluid-splash.json` by day (`VOXEL_TIME=147`) and night (`1494`). Torch
  heads burn: the mesher records the chunk-local point of every block with a JSON `flame` (turned to the
  cell's facing) in `ChunkMeshData.FlamePoints` beside `HotFluidVents`, kept on `Chunk.FlamePoints` by
  `UpdateMesh` and dropped by `Chunk.MarkMeshedHeadless`, since a server never draws one; each frame
  `AmbientEffects.UpdateTorchFlames` gathers the points within `TorchFlameRadius` of the eye from the
  `Renderable` chunks (nearest first, at most `TorchFlameMaxEmitters`) into a third
  `FireParticleSystem` (`TorchEmberPerSecond`, `TorchSmokePerSecond`, no spawn offset, the spawn scatter
  `TorchFlameJitter` and the particle scale `TorchFlameScale`, both constructor parameters, the scale
  shrinking a `FireParticle`'s size, life, speed and sway), drawn after the lava batch. No point lights:
  the torch's own block light lights it (`visual-examples/torches.json` at
  `VOXEL_TIME=1494` ends on close shots of a floor and a wall torch).
  Each lit station and torch has one anchored billboard, independent of the drifting particle ring.
  Goblin torches join the small torch batch and keep their warm point lights. Lava only sheds loose particles.
  `FireParticleRenderer` sends shape and loop phase through the normalized Sun and Block bytes.
  The fire shader draws six stepped colors on a 32 by 40 grid, with wind bending the tips.
  Anchors write cutout depth before additive embers. Loose flames and smoke then blend from far to near.
  Burning mobs and firebolts shed free flames that shrink as they rise.
  `visual-examples/world-events.json` (`VOXEL_TIME=147`) films
  these effects; its blast is a stick of dynamite set down lit by the op `launch`. The scenario op `prime` (`{ "op": "prime", "pos": [x, y, z] }`,
  `WorldItemUse.Prime`) is a firestarter strike on the explosive block in that cell that never misses, since
  `give` cannot equip a tool instance and the strike's chance roll would make the scenario flaky. Where no explosive block
  stands it lights the kiln, bloomery or charcoal pile there instead (`WorldItemUse.IgniteAt`;
  `visual-examples/charcoal-pile.json`), and any other block is struck itself on its top (`BlockFireManager.Strike`:
  wood and leaves catch fire, anything else gets the small flame; `visual-examples/block-fire.json`).
- **Remote players** (protocol 7): the `PlayerState` flags carry cosmetic `Sneaking`, `Swimming`,
  `Sprinting` and `Airborne` bits (rebroadcast untrusted, never acted on) and every `PlayerList`
  entry ends with the player's last `NetPlayerAction` and a counter that moves per swing, so
  `RemotePlayer` poses the model and replays punches, slices, throws and staff casts (`NetPlayerAction.Cast`,
  added without a version bump; its burst and sound arrive as a `SpellFxKind.Cast`, see "Cast feedback").
  A seventh cosmetic bit, `NetPlayerFlags.Floating` (64), rides beside `Swimming` while the sender
  is in `WaterPhase.Float`, so others see the surface float (`PlayerModel.Update`'s `floating`); the
  client now sets `Swimming` only from `Float` up, so a wader walks for everyone. No protocol version
  moved: the server stores the flags byte raw and rebroadcasts it, and no reader rejects an unknown
  bit, so an older client just poses the swim (`GameServerTests.TheCosmeticFloatingFlagReachesTheOtherClientsUntouched`).
- **HUD feedback** (GL-free state fed once a frame from what the HUD already shows, so singleplayer and a
  client's mirrored inventory and health behave alike): `HotbarNameFade` shows the selected item's name
  over the hearts after a slot or item switch, `HotbarPickupPop` bumps a slot whose count rises (never a
  fall or an item change), and `LowHealthVignette.Intensity` is a slow red edge heartbeat below
  `LowHealthThreshold`, off while dead or creative, drawn as a second term (`uLowHealth`) of the damage
  vignette's one full-screen pass. `visual-examples/hotbar.json` and `low-health.json` film them.
  The **damage direction arc** is that pass's third term (`uHitArc`, `uHitArcDir`): a red glow on the
  screen edge toward where the last blow came from, held then faded (`DamageArc*` knobs). The camera
  owns a GL-free `DamageDirection` that keeps the blow's *world* direction and recomputes the screen
  direction from the current view yaw every frame (`Camera.DamageArcScreenDirection`), so the arc keeps
  pointing at the attacker while the player turns. It is fed by `Camera.TakeHit` (the mob's real
  knockback direction, so a goblin stone from 12 blocks points right, which the nearest-mob direction
  `LocalPlayer.NotifyPlayerHurt` gives `AddHitKick` would not) and, on a client, by `Camera.AddDamageDirection` from
  a `PlayerStatus` knockback that came with lost health; a fall or lava tick has no direction and shows
  none. `visual-examples/damage-arc.json` films it.
  **Surfacing droplets** are a fourth term of the same pass (`uDroplets`, `uDropletTime`,
  `uDropletSeed`): when the eye comes up out of water (not lava), hashed drops with a dark rim and a
  glint dot the screen, the bigger ones slide down leaving thin trails, and all fade out over
  `SurfacingDropletSeconds`. The camera's GL-free `SurfacingDroplets` carries the timing: it is told
  the frame's final eye state in `Camera.RefreshEyeWaterState` (the one the underwater tint reads, so
  the shoulder camera's eye counts), aged in `UpdateHeadMotion`, cleared the moment the eye is back
  under, and given a new seed per surfacing; the drop positions, sizes and slides are hashed in the
  shader. `visual-examples/surfacing-droplets.json` films it.
- **Slice trail** (`Particles/SliceTrail*`): a blade swing (the obsidian dagger's slice and its return,
  the iron sword's cut, back cut and chop) leaves a glowing, curved crescent behind the blade tip that
  fades out within `SliceTrailLifeSeconds`, in first person and in the shoulder view. The tip and an
  inner point are read along the held sprite's (1, 1, 0) diagonal (`SliceTrailTipReach`,
  `SliceTrailInnerReach`) through `HeldItemPose.SpriteMatrix`, the very matrix the held item is drawn
  with. `SliceTrail` stores its samples in the swinging player's **owner frame** (the eye plus
  `PlayerModel.DrawnBodyYaw`, so a lagging body keeps the arc on the blade; pitch is not in it) and turns
  them back at build time, so the arc rides with a walking or turning player and camera motion alone adds
  nothing. A sample is committed at most once every `SliceTrailMinSampleSeconds` (the life divided over
  the ring, so the whole life fits `SliceTrailMaxSamples` at any frame rate, since VSync is off) after
  `SliceTrailMinStepBlocks` of travel, while a live head moves every update and keeps the newest end on
  the drawn tip. Ages run on `World.Clock.Now`: a hit-stop (`PlayerModel.IsHitStopped`) commits nothing while
  the trail keeps fading, the tip speed counts only the time the tip was really moving, and a paused
  world keeps fading at render time. A restarted swing progress starts a new segment, so a slice and its
  return are never bridged. `SliceTrailRibbon` builds the ribbon (Catmull-Rom, `SliceTrailSubdivisions`
  per gap): the tail tapers by position along the segment (`SliceTrailTailTaper`), the head by tip
  speed (`SliceTrailMinSpeed..FullSpeed`), the width shrinks and the alpha falls with age, and UV.x is
  the stable arc length the streaks are keyed on, so the wisps never crawl as the tail expires.
  `slice-trail-fragment.glsl` (twin `SliceTrailGlow`) draws a soft colored body brightening toward the
  tip edge, a white core band near it and hashed streak lanes (the `SliceTrailCore*`, `GlowPower` and
  `Streak*` knobs in `ParticleConfig`); the color is the item's `trail.color` (else
  `SliceTrailDefaultColor`), decoded from sRGB into the linear HDR target. `SliceTrailRenderer` draws
  it additively (`SrcAlpha, One`, depth test on, no depth write, no cull) in `WorldRenderer`'s late
  particle block after the clouds (`BillboardPasses.RenderSliceTrails`), never in the mirror or the
  shadow pass. `SliceTrailSystem` (World's component, fed right after the remote players update, never
  in server mode) runs the local trail and one per remote player: a remote's held item is not on the
  wire, so while it swings the client assumes, and `PlayerPasses.RenderRemotePlayers` draws, the first
  item with that attack pattern (`SliceTrailSystem.AssumedBlade` over `ItemRegistry.FindByAttack`). The
  DevStudio's trail is fed per fixed step, so a scrub rebuilds it (see "Build and run").
  `visual-examples/slice-trail.json` (`VOXEL_TIME=147`, using the `player` op's `slicereturn` action)
  films every swing.
- **Floating damage numbers**: a landed hit floats its damage over the mob (`World.Hud.DamageNumbers`, a
  fixed `DamageNumberPool` of `DamageNumberCapacity` that replaces its oldest number when full),
  drawn by `DamageNumberRenderer` right after the healthbars with their billboard shader and the HUD's
  font atlas (`WorldTextBatch`, which the players' name tags share). Singleplayer sees every accepted `Mob.TakeDamage` through `Mob.HitsTaken` /
  `LastHitDamage` (compared around `MobStrikes.StrikeMob`, which punch, slice and throws all use); a client,
  which never damages a mob, floats the health drop between two `EntityList` snapshots, plus the health
  left on a mob that leaves the snapshot within `DamageNumberDeathRangeBlocks` of the camera (the
  server stops listing a mob the moment it dies, so that is the killing blow). A headless server keeps
  none. `visual-examples/damage-numbers.json` films them.
- **Verification**: `visual-examples/animations.json` (run with `VOXEL_TIME=147`) films the player's
  poses from the shoulder camera and the mobs' spawn, hit and death; its `damage`, `view` and
  `player` ops (`use`, `hurt`, `punch`, `slice`, `slicereturn`, `cut`, `backcut`, `chop`, `axechop`, `axesplit`, `hammerstrike`, `reap`, `equip`, `charge`, `release`, `throw`, `draw`, `loose`, `cast`, `slideleft`, `slideright`, `slideback`, `die`, `revive`) exist for it. For
  iterating on a single animation prefer the **DevStudio** (see "Build and run"): its ITEMS tab has a
  button for every player animation and its ENTITIES tab previews the goblin and slime life-cycles,
  including the slime's code-driven squash, with `DEV_STUDIO_PLAYER_ANIM` / `DEV_STUDIO_ANIM` and
  `DEV_STUDIO_SHOT_AT` for scripted captures. A new player animation gets a mode in
  `PlayerPreviewState`, a new mob animation a mode in `EntityPreviewState`.
