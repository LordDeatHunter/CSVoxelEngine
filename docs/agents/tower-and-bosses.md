# Skeleton, battle tower, forest ent, sandworm

The skeleton, the battle tower with its king, the forest ent and the sandworm boss.

### Skeleton

Ambiently, `SkeletonRattle` (`src/Entities/TowerMobs/`, ticked by `World`, its timer an `AmbientCallTimer`) plays a random `skeleton_rattle_N` clip every
12-35 s (`AudioConfig`) from the nearest live skeleton within 24 blocks of the camera, positionally. A landed hit plays a `skeleton_hit` clip and a killing one a `skeleton_death` clip, via
`Mob.HitSoundGroup`/`DeathSoundGroup` (the entity file's `hitSfx`/`deathSfx`, see "Mob sounds" in `entities.md`) read by `MobStrikes.ShowLandedHit`; the king's hits play the heavier `skeleton_king_hit`.

The battle tower's undead (`BT-3`): one `Skeleton` class (`src/Entities/TowerMobs/`), a
`RealmMob` like the hell and sky mobs but with no realm base, run by `SkeletonManager` (`src/Simulation/Tower/`) on the
shared `RealmMobManager<TMob>` frame, joined to the world's `MobCaps`, in two kinds: the **archer** (`skeleton.json`,
"Skeleton Archer", hp 24) and the **warrior** (`skeleton_warrior.json`, "Skeleton Warrior", hp 36), its `Role`
(`SkeletonRole`) named by the kind (`Skeleton.RoleOf`). Their models, palette skins and the `bone` sprite come from
`tools/generate-skeleton-model.py` (deterministic, `--check`; it loads the hell script's rig, UV, PNG and clip machinery
like the sky script), both sharing ivory shading, open ribs, separate jaws and 224×224 skins. The lanky archer wears a teal
scarf and quiver with a segmented bow on `ArmL`. The stockier warrior wears a red sash and one steel pauldron.
Its copper dagger is the real `copper_dagger` item, drawn from its
sprite at `ArmR` by the entity file's `held` (grip in the fist, the blade turned onto -Z pointing forward, its flat to
the sides; see "Entities"), so it swings with the arm through every clip and casts a shadow; both humanoid
(head and arms under the torso, checked by `Skeleton.ValidateContent` over `EntityContract.RequireHumanoid`) with the same
clips: idle, walk, `melee` (an `impact` event), `shoot` (a `release` event), `guard` and `guard_break` (both required by
`ValidateContent`) and the common hurt, death and spawn. Both share `MobConfig.SkeletonHeight` as their body box.
- **The warrior's shield** (CB-7): a wooden, iron-rimmed board strapped to the front of its left forearm
  (board and diamond boss under `ArmL`, `shield` in the generator). Its guard is its entity file's `"guard": "shield"`: a `MobGuard`
  (`Entities/Guarding/`, GL-free) on `MobConfig.SkeletonGuard`, which `RiggedMob` builds for any kind whose file names one
  and a realm mob runs every frame in `RealmMob.React` (the hook that runs even while an action clip plays; see "Mob guards" in
  realm-mobs.md): a target within `Reach` and facing it (`IMobTarget.Facing`, inside the guard cone)
  threatens it; when it reconsiders it raises the guard on a `RaiseChance` roll (more for a champion) after a
  `ReactionMin..MaxSeconds` delay, never mid-swing, holds it up to `HoldSeconds`, then stays open for `CooldownSeconds`.
  While reacting, up or staggered it neither walks nor swings (`RealmMob.Update` skips `Decide`), and a block's counter
  is the warrior's `Counter` override. `MobStrikes.StrikeMob` asks `Mob.Guard` first
  with the blow's `MobBlow` (a punch, a slice or a sword swing is melee, the fully charged heavy blow heavy (one let go early is melee), a thrown item, a
  spell, shrapnel or a falling tree ranged): an up guard blocks a melee blow from its front (`HalfAngleDegrees`; no
  damage, the block sound and sparks, the guard lowered and `CounterChance` of an immediate counter-swing), lets a
  flank, back or ranged blow land, and breaks on a heavy one (the `guard_break` clip, `StaggerSeconds` of stagger in
  which every blow lands `GuardStaggerDamageFactor` harder). The `guard` clip follows the state (`ShowGuard`, cut when it
  lowers), and the state rides `NetEntity.Guard` (`MobGuard.NetFlags`, protocol 89) to a client's mirror
  (`Mob.MirrorGuard`). `visual-examples/warrior-guard.json` (`VOXEL_TIME=147`).
- **Behavior** (loot bones and sometimes arrows; the warrior's own table `loot/skeleton_warrior.json` adds a 5% chance at the `copper_dagger` item it carries, a `slice` weapon): in `MobConfig.SkeletonMeleeReach` and off its cooldown it strikes (the
  `melee` clip), and at its `impact` the manager bills `MeleeDamage` with `MeleeKnockbackSpeed` to every non-immune
  target still in reach with no block in between (`Skeleton.MeleeLands`: `InMeleeReach` and `MobTargets.MeleeLineClear`, a
  segment from its center to the chest, so neither a wall nor a diagonal corner lets a blow through; the strike only
  starts under the same test): the warrior's dagger stab (`SkeletonMeleeDamage`, `SkeletonMeleeCooldownSeconds`)
  or the archer's weaker punch (`SkeletonArcherPunch*`). The **warrior** never draws a bow: out of reach it walks in. The
  **archer**, inside `SkeletonBowMinRange..SkeletonBowMaxRange`, grounded, off its jittered cooldown (a fresh one waits
  `SkeletonFirstShotDelaySeconds`) and with a clear line from `ShotOrigin` to the chest (`RealmMob.SeesTarget`), draws
  (`shoot`); at its `release` (`TryTakeShotRelease`) an **arrow** leaves on `GoblinAim`'s low arc at
  `SkeletonArrowSpeed` (the band stays inside `v^2/g`). Nearer than the band it backs away (punching a target that keeps
  up), farther it walks in. Inside the band **without a line** it repositions instead of pushing into the obstruction
  (`VantageSeeker`, GL-free in `src/Entities/`, built to be reused by any ranged mob): every `RealmMobLosRetrySeconds`
  it samples spots on arcs around the target (its own distance clamped `VantageBandMarginBlocks` inside the band, and `VantageInwardBlocks` nearer),
  `VantageArcStepBlocks` apart up to `VantageArcSteps` to either side, keeps those it can stand on (solid ground at most
  a step up or `MobLedgeMaxDropBlocks` down, its height clear) and walk to in a straight line, and walks to the nearest
  with a clear line from its shot height to the chest; with none it strafes toward the farthest standable one, and one
  that moved less than `VantageMinProgressBlocks` between picks tries the other side first. No standable spot at all
  falls back to walking in. The goal is dropped as soon as the line clears or it leaves the band.
- **Half and half, and armored** (`SkeletonManager.Spawn(position)`, every pile wave and king summon): archers and
  warriors take turns, so a tower's waves are half each, and each rolls an **outfit** (`SkeletonOutfit.Roll`, one of 16
  head/chest/legs combinations of `SkeletonArmor` None/Leather/Copper): a warrior wears leather with
  `SkeletonWarriorLeatherChance` and a copper piece with `SkeletonWarriorCopperChance`, an archer a single leather piece
  with `SkeletonArcherLeatherChance`. Each piece takes `SkeletonLeatherArmorShare`/`SkeletonCopperArmorShare` off every
  blow (`Skeleton.ScaleDamage`, never below 1) and uses the matching group from `models/armor/<entity>_<material>.bbmodel`.
  `MobPasses.ArmorOn` selects the leather or copper group per outfit slot. Both color and shadow draws use the
  bone matrix, including during a fall. The skull stays visible through the helmet and the arms stay bare. The
  pieces are a look, not items (no copper armor exists): they never drop. The outfit is saved
  (`MobData.Outfit`) and rides the wire with the role in the item byte (`Skeleton.PackLook`, protocol 43), so a mirror
  draws the same skeleton. A scenario's `spawn` names the kind (`skeleton` or `skeleton_warrior`) and rolls the outfit.
- **Arrows** are `ThrownProjectile`s of the `arrow` item (`throwAligned`, so they fly point first like the javelin, which
  a player may also hand-throw; `recipes/arrow.json` makes four from a branch, a flint and a bone), flown by the shared
  `MobMissiles` (`SkeletonManager.Arrows`, merged into `ThrowAction.RefreshProjectiles`): a non-immune target touched
  takes the skeleton's `ArrowDamage` and a small shove, an immune one stops the arrow unhurt.
- **Tower difficulty** (`TowerDifficulty`, GL-free): a floor's tier (the floor index, 0..`MobConfig.TowerMaxTier`,
  `TowerSite.Tier(k)`) changes only its piles, never a skeleton: `PackSize(tier)` is `1 + tier /
  TowerPackTiersPerExtra` (one more pack slot every 3 floors), `PilesPerSpot(tier)` is `PackSize` times
  `TowerPilesPerPackSlot` (how many one-skeleton piles each pile spot lays out). How many may stand at once is the
  tower's living limit (see "Piles" below), not the floor's. A skeleton's health and melee and arrow damage are the
  fixed numbers of its kind on every floor; it carries no tier, so none is saved or sent.
- **Forced spawn only**: `SkeletonManager.Spawn(position)` is the one way a skeleton appears (a scenario's `spawn` op,
  a save restore, a client mirror, a tower's skeleton piles) and returns null at the hard cap
  (`MobCaps.ForcedRoom`); there is no ring spawn. It keeps the shared distance and idle despawn, past a generous
  `SkeletonDespawnRadiusBlocks`; a pile's skeleton is **bound** to its floor (`Skeleton.Floor`, a `TowerFloorRef`, saved,
  never sent), and its despawn is reported so the floor owes it; one idle too long crumbles back into its floor's piles
  (see "Battle tower"). `visual-examples/tower-idle-shrapnel.json` (`VOXEL_TIME=147`) films a hurt wave from a spent
  pile, the floor empty after it idled away, one of it risen again at full health (a spent pile raises only owed
  skeletons), then the king's slam and its bone shrapnel from the shoulder and from above.
- **Undead**: `IsUndead` is true, so `MobStrikes.StrikeMob` adds the striker's `undeadDamage` gear stat
  (`Combat.VersusUndead`) to every blow on it.
- **Two attack clips over one count**: `AttackVariants` 2 (0 the rake, 1 the shot), so a mirror plays the right clip
  from the replicated count (see "A mirror's attack clip").
- **Plumbing**: `World.Populations.Skeletons`, `MobDirector` (update, damage billing, status block actions, `RefreshMobs`, the
  `spawn` op name `skeleton`), `ThrowAction` (the arrows), `MobPasses.RenderMobs` and the
  near shadow cascade (`ShadowPass.RenderShadows`' `skeletons`), `entities.json` by kind name, the
  `EntityList` kind (protocol 25) and `ClientMirror`'s reconcile, and DevStudio's ENTITIES tab. Tests:
  `SkeletonTests`, `SkeletonManagerTests`, the realm round trip in
  `WorldLifecycleTests.EntitiesRoundTripThroughSaveAndReload`,
  `NetworkEntitySyncTests.ASkeletonMirrorTakesItsLookFromTheSnapshotAndIsReplacedWhenTheLookDiffers` and the loopback
  `GameServerTests.SkeletonsReachTheClientsEntityListByKindWithTheirLook` (role and outfit); the variants'
  rules in `SkeletonTests` (a warrior never draws a bow and stabs harder, an archer backs away, an archer behind a
  pillar walks around it to a clear line and shoots, the look byte round trip, armor softening, the outfit rolls by
  role).
  `visual-examples/skeletons.json` (`VOXEL_TIME=147`) films them idle, shooting and raking in an open forest clearing;
  `visual-examples/skeleton-vantage.json` (same time) films an archer stepping out from behind a stone pillar to shoot.
- The arrows reach clients like every projectile (see `multiplayer.md`).

### Battle tower

The battle tower's generator (`WorldGen/Structures/Tower*`) and its skeleton are above ("Structure templates and ruins",
"Skeleton"). The battle tower is done (`BT-1`..`BT-10`); its measured costs (the sky-cover mesh build, the tower
worldgen, the collapse's per-frame step) are in plans/PERF.md (Reference, "Battle tower", and `F14`). This section is the
**generator** (`BT-2`), the **floor locks** (`BT-4`), the **chests** (`BT-5`), the **roof altar with the Skeleton King**
(`BT-6`) and its **loot** (`BT-7`), the **collapse** (`BT-8`) and the **dark interiors** (`BT-10`). The tower's last
protocol was 27 (the altar byte and the king; the collapse needs no wire change); 28 (the cave biome byte) and 29 (the
cave mobs) came after it.
- **Decisions**: hybrid generation, since templates cap at 17x17x24 and the shell is far bigger, so the shell stays a pure
  function and a point query equals the stamp across chunk seams; unbreakable by data flag (`unbreakable`, never a check on
  a block name), so no player digs around the locks or the fight; the conquered state is the saved ruin itself (saved
  chunks win over regeneration); floors locked until cleared, by a door that opens on manager state; a palette swap per
  biome only (the same skeletons, boss and layout everywhere; a tower brick tile is `stone_bricks.png` with its five colors
  swapped one-to-one, so a new variant is one palette and one block JSON); server-authoritative, saved and networked from
  the start.
- **Generator (BT-2)** (`WorldGen/Structures/`: `TowerPlacement`, `TowerSite`, `TowerShell`, `TowerGenerator`,
  `TowerPalette`, `TowerRing`; templates `structures/tower_floor_{hall,library,barracks}.json` and `tower_altar.json`;
  tuning in `WorldGenerationConfig`'s "Battle tower" block). At most one tower per 1536-block cell, rolled by
  `SplitMix64.Hash(cell, Seed ^ 0x5E7F)` (no noise, so nothing re-lays): the chance, then up to `TowerSiteTries` spots in
  order (`TryRoll`'s attempt, each its own hash off the cell's; the first keeps the cell's own, so raising the tries only
  adds towers), the first one the site verdict accepts holding the tower. Most land is too steep, so one spot a cell left
  towers some 10,000 blocks apart. A spot rolls a jittered center whose footprint stays in its cell, radius, floor count, turn, the altar template and a floor template and turn per floor. The site verdict is a
  `GenerationalCache` site (`TowerSiteCache*`, cleared by `WorldSeed.Apply`): outside the spawn clear, center not Ocean and
  dry, top under the cloud slab, and a sparse grid over the disc plus a ring all dry and within `TowerMaxStep` of the center
  ground. The shell (`TowerShell`, rings by integer `d2 <= r*r + r`) is the apron with its entrance walkway, the outer wall
  with its parapet and ground entrance, a stair corridor (solid brick but for a helical tube of half-steps alternating
  `cobblestone_slab` and brick, `StepY(t) = GroundY + 1 + t/2`, a landing level with each floor), the inner wall with one
  doorway per floor, the rooms with a slab every `TowerFloorHeight` and the roof; a foundation fills the disc under the
  ground slab and every disc cell up to `TopY` is written. Consumers read `TowerSite` (`FloorY(k)`, `RoofY`, `Tier(k)`,
  `DoorCells(k)`, `AltarCell`, the block and chunk ranges), `TowerPlacement.TryGetSite`/`TryFindAt` and
  `TowerGenerator.CellAt`, a cached site at load, never per frame and never on a client. Tests: `TowerShellTests`,
  `TowerPlacementTests`, the `Towers` row of `StampGateTests`, the tower cases of `StructureTests`. Known gaps: tree crowns cut at the disc edge leave floating leaves and orphan wood until a nearby
  edit schedules decay; the stair's slab half-steps are breakable (a mined one leaves a pit over brick, never a bypass).
- **Dark interiors (BT-10)**: the floors get no sun. The three palette bricks carry `coversSky`, so a mesh build over a
  tower chunk starts every sun seed above the slab over it ("Sky cover (BT-10)" under "Chunk meshing"); a floor is lit only
  by the lights in its walls, its template lanterns (`TowerPalette.LanternBlock`, the ordinary `lantern`, which the world stocks with a fragile
  everfuel the first time `LanternManager` finds it, see "Fragile everfuel" in `player-systems.md`; a
  player may lift or break it, and the fuel vanishes when it does) and the torches a player brings, identically in singleplayer, on a server and on a client. The
  ruin's rubble does not cover, so the collapse's remesh lets the sun back in.
- **Lights in the walls** (`TowerLights`, GL-free and pure, kept on the site as `TowerSite.Lights`): the full blocks
  `tower_lamp` / `_sandstone` / `_frost` (`TowerPalette.Light`, a barred window in the palette's own brick, only its glass
  glowing; the frosted one burns blue) take the place of single wall bricks in `TowerGenerator`: `TowerRoomLights` round each
  room just over doorway height, and two per floor in the stair's outer wall at eye height, one on either side of that
  floor's closed door. They are walls like the bricks (unbreakable, no item, `coversSky`), so the seals, the ruin and the
  rings' tests treat them alike, and their light is `natural`, so it neither keeps mobs away nor changes what spawns.
  A chunk saved before they existed keeps its plain bricks (nothing re-stamps it) and `TowerCollapse.ForSite` accepts the
  brick where the generator now has a light, so an older tower still crumbles whole. Tests:
  `TowerCollapseTests`.
- **The sealed roof**: the parapet stands `TowerParapetHeight` (4) over the roof slab, solid but for its merlon layer, and
  a forcefield dome closes it: `TowerDome` (GL-free, pure) is half a spheroid standing on that merlon layer, as wide as the
  tower (the outer wall's `r² + r` edge, so its base is the tower's disc) and `TowerDomeHeight` tall over the center, and
  `TowerGenerator.Merge` writes `tower_forcefield` (`TowerPalette.ForcefieldBlock`) on every air cell of its 6-tight
  shell (`TowerDome.Holds`: inside, with a face neighbor outside), so walls and the roof's dressing always win and the
  point query still equals the stamp. The roof is reached only by the stair through every floor's door: a player can
  neither climb in from outside nor jump off mid-fight. The block is worldgen-only, `unbreakable`, solid, `translucent`,
  `cullSelf`, passes light and covers no sky (the roof stays sunlit, the dome casts no shadow); the world shader draws it
  as a faint shimmering film ("Forcefield shimmer" under "Rendering"). `TowerSite.TopY` is the dome's apex (or the altar
  dressing, if ever taller) and `TowerPlacement.MaxHeightAboveGround` counts the dome, so the stamp band, the chunk range,
  `TopReaching`, the cloud-slab rule and the collapse scan all include it. The king's death ends it ("The forcefield's
  end" below); `TowerCollapseEffects.ShowsCollapse` skips a translucent block, so its cells go with no chips.
  `visual-examples/tower-dome.json` films it. Known gap: a tower in chunks saved before the dome keeps its low parapet and
  open roof there (a tower half saved and half regenerated has part of a dome).
- **No surface spawns in a footprint**: `MobSpawner.TryFindSurfaceSpawn` refuses a ring column inside a tower's footprint
  box (`TowerPlacement.Meets`, a cached site verdict, gated by `TowersEnabled` and skipped for a column a world source
  supplies), since the dark ground floor would otherwise take slimes and goblins; the tower's skeletons own it.
- **Two worldgen-only, unbreakable blocks** (`hasItem: false`, `loot: "none"`), both from the single tower cell function,
  so the point query still equals the stamp. `tower_door` (a solid, cutout, `cullSelf` portcullis `cube_all` that passes
  light) fills the headroom over the two door half-steps of every floor (`TowerSite.DoorCells(k)`, stamped by
  `TowerShell.CorridorAt` through the closed-form `TowerShell.IsDoorStep`): door `k` seals floor `k` from floor `k + 1`, the
  last one the roof, and the ground entrance stays open. `tower_pile_spot` is
  the `S` palette key of the three `tower_floor_*.json` templates, a marker that is never written (`TowerGenerator.TemplateCell`
  returns nothing for it), found per floor by `TowerSite.PileCells(k)` (a template scan, kept by its consumer). The old
  `skeleton_pile` block is gone (a save that still names it loads those cells as air). Both tiles are placeholders (USER_TODO.md).
- **`TowerManager`** (`Simulation/Tower/`, owned by `World` as `World.Landmarks.Towers`, main thread, ticked by `MobDirector.Update`
  right after the skeletons on authoritative worlds only) keeps one `TowerRecord` per tower keyed by its placement cell,
  with a `TowerFloorState` per floor. A record is materialized lazily: every `MobConfig.TowerScanSeconds`, a target whose
  eye chunk is loaded and who stands in no record asks `TowerPlacement.TryFindAt` (the generation workers have usually
  cached the verdict already). `TowerRecord.Build` takes explicit floor data, which is the test and loopback seam.
- **Chests out of bounds.** A chest on a floor that is not awake (or on the roof before the top floor's door is open) neither
  opens nor breaks, for a creative player too: `TowerRules.ChestBarred`, asked through `TowerManager.IsChestBarred` as the
  tower's part of the world's chest lock (see "Barred chests" in `player-systems.md`). The authoritative side tracks a tower
  it is first asked of; a client answers from its mirrored records. None is barred once the king fell, and the collapse
  writes past the rule. `TowerManagerTests`, `ChestServerTests`; film `visual-examples/tower-locked-chest.json`.
- **Piles** (`SkeletonPileManager`) are entity-style spots, not blocks: each pile lies at a free position (`TowerRules.PileSpot`,
  a golden-angle spiral round its template pile spot, a pure function of the cell) and holds exactly **one** skeleton, so
  every skeleton of a floor has its own pile. A spot lays out `TowerDifficulty.PilesPerSpot(k)` piles (`PackSize(k)` times
  `TowerPilesPerPackSlot`). On an awake floor (floor 0, or the floor below's door open) a pile whose chunk is loaded raises its
  skeleton (`SkeletonManager.Spawn`, bound to the floor, at the pile, or the nearest open column when walled in) when a
  **non-immune** target stands within `SkeletonPileTriggerBlocks` on that floor's band, and is then gone (`PileState.Raised`).
  **The living limit.** A tower never keeps more skeletons alive than `TowerRules.LivingLimit(playersNear)`:
  `TowerLivingLimitBase` (6) for one player, `TowerLivingLimitPerExtraPlayer` (3) more for each further player near it, up
  to `TowerLivingLimitMax` (15). A player is near when their eye stands within the tower's outer radius plus
  `TowerPlayerNearMarginBlocks` of its center, horizontally, at any height (`TowerRules.PlayerNear`). Each tick
  `TowerManager.JudgeFloors` counts the tower's living skeletons (every floor's bound ones and the king's unbound summons
  within its walls) and hands the piles the room left (`SkeletonPileManager.Update(..., ref room)`): each raise, a pile's or an
  owed pile's, spends one, and a pile with no room waits for kills, triggered or alarmed. What waits still locks its floor's
  door, so the floor opens only once every pile has been raised and beaten. The room left over is kept on the tower
  (`TowerRecord.LivingRoom`) for the king: a summon is clamped to it (`SkeletonKingManager.SummonRoom`, wired by
  `MobDirector` to `TowerManager.TakeSummonRoom`) and what does not fit is skipped, not queued. All of it runs on the
  authoritative side and a client only mirrors the skeletons (`SkeletonPileManagerTests`,
  `GameServerTests.ATowerKeepsSixSkeletonsAliveForOnePlayerAndRoomForMoreWhenASecondComes`, two clients). **Opening a chest alarms the nearby piles** (`TowerManager.AlarmPilesNear`, called where the chest
  opens: `ChestInput.Open` in singleplayer, `ChestSessions.OnOpen` on the server): every unraised pile on the chest's awake
  floor within `SkeletonChestAlarmBlocks` is `PileState.Alarmed` (never saved) and raises as soon as there is room, ignoring
  its trigger range but not the living limit. A pile in an unloaded chunk freezes. The client draws every pile
  (`StationPasses.RenderBonePiles`, the `block/skeleton_pile` model at each spot, spots read from the station snapshot).
- **Bound skeletons are never immortal.** Each raised skeleton is tagged with its `TowerFloorRef`. It despawns like any
  mob, and past `TowerSkeletonLeashBlocks` from the tower's center the manager releases it (`SkeletonManager.Release`);
  either way `SkeletonManager.TakeReleased` reports it once, with where it stood (`OwedSkeleton`), and the floor gets an **owed
  pile** (`TowerFloorState.OwedPiles`, saved) lying there, so a despawned skeleton shows as a bone pile where it vanished. An
  owed pile rises like any other (a trigger in range) and is then gone. Its spot is the body's feet, which collision
  leaves a rounding error under the floor top, so `SkeletonPileManager.CellOf` reads a spot's cell a hair above it;
  floored as is, it named the slab, whose columns are all solid, and the pile never rose, sealing the next door for good
  (`AnOwedPileWhoseFeetRestedAHairIntoTheFloorStillRises`). A pile whose column is solid at its own height and beside it (one saved under its floor's slab, in the headroom below) rises at the first two free cells above it in the floor's band (`FirstOpenAbove`, `AnOwedPileStrandedUnderTheFloorsSlabRisesOnTheFloorAboveIt`), never stays unraisable and holds the door shut. So a half-cleared tower far
  away holds no cap room, and a skeleton that wandered off can never soft-lock a door. A killed one is never owed.
- **Idle skeletons crumble back into their piles.** A bound skeleton that has chased nobody (no target noticed, or its
  sight of one lost: `MobInterest.IdleSeconds`) for `MobConfig.SkeletonPileReturnIdleSeconds` reads
  `Skeleton.ReturnsToPile`, and `SkeletonManager` releases it right after the shared frame: its death clip, no loot,
  reported through `TakeReleased`, so its floor owes it like a leashed one and the piles raise it again, a fresh
  skeleton at full health, for the next target. The door count never drops (it moves from living to owed in one
  frame). An unbound skeleton (a scenario's, a king's summon) has no pile and keeps only the shared despawns. Authoritative
  only: a client's mirror just sees it die. `SkeletonManagerTests`.
- **The door rule** (`TowerRules.DoorMayOpen`): door `k` opens once door `k - 1` is open (always for `k = 0`), every pile of
  floor `k` is depleted and **alive = living + owed + pending** is 0, where living counts the tagged skeletons in the
  manager, and pending the floor's tagged entries still waiting in the save restore
  (`WorldPersistence.PendingTowerSkeletons`); a restore that times out credits its tagged entries to owed
  (`TakeDiscardedTowerSkeletons`), so a reload never opens a door early. Opening is permanent.
- **The writer** (`TowerBlockWriter`) is the one sanctioned path past `unbreakable`: `Chunk.CollapseWriteAt` (`TryClear` to air,
  `TryReplace` to any block and state, a replaced chest spilling through its `spillChest` hook), then
  every edit-path hook (player-placed unmark, `MarkLightDirty` over the light radius, fluid and leaf-decay schedules, a falls
  block toppling above, the support pop), capped at `TowerMaxBlockWritesPerFrame`; the
  raw write journals the cell to clients as `BlockChanges`. Each frame a sweep writes the open
  doors' remaining cells: a written or gone cell leaves the set, an unloaded one stays for later and never blocks the rest,
  and the cap ends the sweep. BT-8's collapse writes through it too, after the sweep and under the same cap.
- **Saves and the wire**: `stations.json`'s `Towers` (`StationSaveData.TowerData`: the cell, and per floor whether each pile has
  risen in the site's pile order, the door bit and the owed piles' spots), restored before the entities through `TowerPlacement.TryGetSite`
  (an entry whose site, floor count or pile count no longer matches is dropped and counted, which also resets a tower saved
  before piles became entities). Only site-built records are
  saved. Every record rides the end of `StationState` (protocol 26; 27 appends its altar state byte). The client's manager has no writer: it never ticks,
  never raises a skeleton or opens a door, and each snapshot replaces its `TowerRecord.Mirror`s; door cells reach
  it through `BlockChanges`, and each floor's pile spots ride the snapshot (a count byte and three floats each, protocol 59).
- **Look-at line** (`TowerManager.Detail`, `TowerReadout`, on both sides): a sealed door "Floor 2 sealed: clear floor 1 first", "... 2 piles left" or "... 5 skeletons left" (floors counted from 1).
- **Scenario**: the `towerclear` op (`World.Landmarks.ClearTowerFloor`) clears a floor at once and the `towerdefeat` op
  (`World.Landmarks.DefeatTower`, `TowerManager.DefeatAt`) marks the king killed, so the real collapse runs;
  `visual-examples/battle-tower.json` (`VOXEL_TIME=147`) films the tower, the piles, a sealed and an opened door, floor 1
  as it stands and then with three torches, floor 0 under its own lights alone, a wall light and the stair's light up close, and the ruin from outside, inside and above. Tests: `TowerShellTests`, `TowerPlacementTests`,
  `SkeletonPileManagerTests`, `TowerBlockWriterTests`, `TowerManagerTests`, `TowerManagerSaveTests`,
  `StationNetCodecTests`, the skeleton despawn cases of `SkeletonManagerTests`, the bound skeleton in
  `WorldLifecycleTests` and the loopback `GameServerTests.AClientSeesATowerDoorOpenOnceItsFloorIsCleared`.
- **Known gaps**: only a non-immune target raises piles, so a creative player who is not flying cannot clear a floor (a
  flying one noclips past the doors); a door's support pop on a server runs with the creative server camera's context and
  may drop nothing; a tower whose chunks were saved before BT-4 keeps air in its door cells and has no piles, so the
  manager still tracks it but its doors read gone and open at once; a pile whose nine
  spawn columns are all walled in retries forever.
- **Chests (BT-5)**: `tower_chest` (worldgen-only, breakable, spills like a ruin chest; placeholder tiles reused from the
  underground ruin chest, USER_TODO.md) stands 2 per floor in each `tower_floor_*` template and 1 on the roof in
  `tower_altar`, the tower's treasure. `TowerGenerator.TemplateCell` ORs the floor tier `TowerSite.Tier(k)` (the roof's:
  `TowerSite.TreasureTier`, one above any floor) into its state as `ChestProfile.TierState`, so the point query equals the
  stamp. Its `chest.tiers` maps the tiers onto `tower_floor_low`/`_mid`/`_high`/`_top` (two floors each) and
  `tower_treasure`, all nesting `tower_supplies`, richer going up (a gear rarity band whose floor never drops and whose average rises each table, the roof's
  treasure epic or now and then legendary rather than all legendary, more gear, and always an `alloy_crucible`, the
  part the alloy furnace is built around, so bronze waits for the tower (one a chest, not one a player),
  the ingot ladder tin..bronze, then iron blooms, aspect items and mana draughts). Like any ruin chest it holds no state until first opened
  or broken. Hooks: `TowerGenerator.ChestCells(s, k)`/`AltarChestCells(s)`. Tests: `TowerChestTests` and the chest cases
  of `TowerPlacementTests`. Known gap: towers in chunks saved before BT-5 have no chests. The collapse (BT-8) keeps floor 0's
  chests and spills every higher one's contents (an unopened chest rolls its loot first), so nothing is lost.
- **The altar (BT-6)**: `tower_altar` (worldgen-only, `unbreakable`, `loot: "none"`, a `cube_bottom_top` of
  `stone_bricks` with the placeholder `tower_altar_top` tile, light 7 in the
  default color) stands at `TowerSite.AltarCell` (the center, `RoofY + 1`): the `tower_altar` structure template leaves that
  cell free (`StructureLoader`'s rule) and `TowerGenerator.Merge` writes `TowerPalette.AltarBlock` there, so the point query
  still equals the stamp. Like piles and doors it is recognized by its **palette id**, never a JSON flag: a worldgen-only
  tower part means nothing outside its `TowerRecord`, so a generic flag would only move the same id check.
  `TowerRecord.AltarCell` (center, top floor's `TopY + 1`) equals the site's, so test records and mirrors have one too.
- **Altar state** (`TowerRecord.AltarState`, a `TowerAltarState`): Dormant, Ritual (with `RitualLeft`), Awake, Defeated.
  `TowerRules.AltarVerdictOf` is the one rule, first match wins: Defeated, Awake, Ritual reads Stirring, any floor whose
  `DoorOpen` is unset reads Sealed (the dome seals the roof, but a creative flyer noclips past it), else Begin.
  `TowerManager.JudgeAltar(cell)` answers it without changing anything (NoTower when no record holds the cell as its altar;
  the authoritative side tracks the tower on first use, like `ClearFloor`); `BeginRitual(cell)` sets Ritual only with a
  writer and a Begin verdict, and always returns the verdict, so it is idempotent (a second click reads Stirring). Toasts
  and look-at lines: `TowerReadout.AltarToast` ("The ritual begins...", "The seals still hold", "The ritual is under way",
  "The Skeleton King walks", "The Skeleton King has fallen", "The altar is silent") and `TowerReadout.Altar`, which
  `TowerManager.Detail` shows for the altar block.
- **The right-click**: `BlockInteractions.TryUseAltar` claims a click on the altar block (not while sneaking or holding a
  block, which place against it) as `RightClickOutcome.Altar`, right after the waystone claim in
  `RightClickAction.TryUseSelected`, and calls `World.Landmarks.UseAltar(cell)` (`RightClickAction.LastAltarCell` and
  `LastAltarVerdict`): a client only judges from its mirrored record (a prediction; the chain still raises the usual `Use`
  intent), while singleplayer and the server's replay of that `Use` both begin the ritual through the same call, so
  `IntentReplay` has no altar branch and no message is new. `GameplayInput` toasts the verdict on a fresh press only (a
  held button repeats the use harmlessly).
- **The roof chest**: opening the altar's treasure chest (`TowerGenerator.AltarChestCells`, the Skeleton King chest) calls
  `TowerManager.BeginRitualFromChest` where the chest opens (`ChestInput.Open` in singleplayer, `ChestSessions.OnOpen` on the
  server): the same ritual start as a right-click on the altar, so it begins only on a Dormant altar with every door open.
- **The ritual and the rise** (`TowerManager.UpdateAltars`, called by `MobDirector.Update` right after the king manager on
  authoritative worlds): a Ritual record counts `MobConfig.SkeletonKingRitualSeconds` down, then spawns one king through
  `SkeletonKingManager.Spawn` at `TowerRecord.KingHome` (feet on top of the altar, leash `OuterRadius`) with its rise clip, and turns Awake; a full hard cap retries next frame.
- **The altar's show** (`Effects/Tower/AltarRitualEffects`, run by `AmbientEffects.UpdateBossEffects`; stages in the GL-free
  `AltarRitual`, tuning in `AltarRitualConfig`) reads the record alone, so singleplayer and a client's mirror look the same and
  nothing is sent for it; never on a server. All of it is sprite particles (see "Sprite particles" in `rendering.md`) in the
  tower's cold blue and bone. *Dormant*: pale motes, and once every door is open eight stone tablets hover round the altar,
  their signs glowing in turn. *Ritual*, by the share of `SkeletonKingRitualSeconds`: the signs light one by one while the tablets
  rise and turn faster, a circle joins them and a seal draws itself on the altar; bone dust and souls wind in from the roof's
  edge; a column rises and a point light grows; the camera rumbles, harder toward the end. *Awake* after a Ritual this side
  saw: a flash, a ring and a wave over the roof, souls let go and the tablets broken, once; a king already up when the tower comes
  into view is not greeted. The clock is `RitualLeft` where it counts and the side's own on a mirror (which hears only the state),
  so a client who arrives mid-ritual sees it from its start and the burst still falls on the King. At most about 110 sprites at
  once. `visual-examples/altar-ritual.json`.
- **Settling** (`TowerManager.SettleAltars(kings, pendingKing)`, after every `UpdateAltars` and right before the stations
  capture): over Ritual and Awake records, the tower's `SkeletonKingManager.StatusFor(key)` (a `KingStatus`) decides. A
  king at `Health <= 0` (Killed, dead or dying) marks the tower **Defeated the same frame**, before its death has played,
  so no frame or save ever records Dormant for a killed king; a Ritual record whose king is Alive turns Awake; an Awake
  record with no living king (None, or Fading: a despawn keeps its health, since `Mob.BeginDying` never touches it) and no
  entry pending in the save restore (`WorldPersistence.PendingKingFor`) returns to **Dormant**, so the ritual is free again.
  So every target leaving (past `SkeletonKingLeaveRadiusBlocks`), an empty server (the manager fades a king when nobody is
  in play, which the base distance despawn skips) and a player dying and respawning far away all reset the tower, while
  only a kill defeats it. `TowerManager.MarkDefeated` raises the `TowerManager.BossDefeated` event once and
  `TowerRecord.BossDefeated` reads true from then on, which BT-8's collapse reads (polled, not through the event).
- **The Skeleton King** (`skeleton_king.json`, hp 650, not difficulty-scaled, `"boss": true`; its boss table
  `loot/skeleton_king.json` (BT-7, PR-9) always drops the bone-breaker blade (one king per tower, so each tower's first
  kill gives one) and the King's Jaw (`item/kings_jaw`, its own pool, dropped by nothing else: the workbench upgrade the
  equipment and accessory recipes need, see "Workbench upgrades" in recipes-and-metalworks.md), half the time the bone
  charm or the crystal staff too, then bones, iron blooms, bronze ingots and,
  half the time, a sapphire crystal or mana draughts) is a `SkeletonKing`
  (`Entities/TowerMobs/`), a `RealmMob` with `IsBoss` and `IsUndead` true (the `undeadDamage` stat applies) and no floating
  healthbar. Its model and skin come from `tools/generate-skeleton-king-model.py` (deterministic, `--check`, using the hell mob
  generator for tapered meshes and skin layout, with the skeleton generator's shared bone and gem palettes).
  The 3-block crowned humanoid wears a purple mantle and embroidered tabard
  (`EntityContract.RequireHumanoid`) and carries a bone club under `ArmR`. Its clips include idle, walk, `slam` (`impact`), `volley` (`release`), `summon` (`summon`), `invoke` (`summon`), `rise`
  (`release`), `charge` (`release`), `whirl` (`impact`), hurt, death and a `spawn` that rises out of the altar
  (`SkeletonKing.EventOf` names each attack clip's event; see "Wind-up tells" below for the poses). Three attack variants ride one `AttackCount` (slam 0, volley 1, summon 2; a mirror plays the clip
  by remainder, see "A mirror's attack clip"). Its GL-free `SkeletonKingBrain` (an injected roll) observes the health share:
  phase 2 below `SkeletonKingPhase2Share`, phase 3 below `SkeletonKingPhase3Share`, rising only; the first observation is
  silent (so a restore never re-summons) and each later phase change owes one summon (and the rise into phase 3 a roar
  first). It chooses an owed roar or summon first, else a weighted pick among the attacks the moment allows (see "The
  rework" below); phase 3 is its second form (shorter cooldowns, faster walk). `SkeletonKingManager`
  (`Simulation/Tower/`, on the shared `RealmMobManager` frame and `MobCaps`, forced spawn only, one king per tower: a tower
  that reads Alive or Killed refuses another) lands the slam (the bludgeon, below) plus a burst of
  `SkeletonKingSlamShrapnelCount` bone shards all round from `SkeletonKingSlamShrapnelLiftBlocks`
  over its feet, flying like the bone blade's shrapnel (`BoneShrapnel.RollFragment`; `ShrapnelConfig`'s speeds, gravity
  share and life, which `ThrownProjectile` and `MobMissiles.Launch` take per missile) and dealing
  `SkeletonKingSlamShrapnelDamage` to a target they touch; like every mob missile they never touch a mob, so the king and
  the skeletons are never hurt by them; they are ground-only (`MobMissiles.Launch`'s `groundOnly`), so a shard passes
  through a target in the air and a jump dodges them like the shockwave. The slam also **heaves the ground** where the club strikes
  (`SkeletonKing.SlamPoint`, `SkeletonKingSlamReachBlocks` in front of its feet), cosmetic only: the impact (the manager's
  on the authoritative world, the mirror's own clip on a client, `SkeletonKing.AnimateMirror`) leaves a cue
  (`TryTakeSlamLanded`) that `AmbientEffects.UpdateBossEffects` turns into a `GroundHeave` (`Particles/Heave/`, never on a
  server) and a camera jolt by distance: every full-cube ground cell with no full cube over it within
  `JuiceConfig.SlamHeaveRadiusBlocks` pops up and settles back, later and lower the farther it stands, so the ring ripples
  out; `ObjectPasses.RenderGroundHeave` draws a raised, biome-tinted copy of each block (`BlockDebrisSystem.TintAt`) and no
  cell, body, save or wire ever sees it. The volley is a **burst** (`BoneBurst`): from the clip's
  release `SkeletonKingBurstBones` `bone` projectiles (more when enraged) leave the hand one after another over
  `SkeletonKingBurstSeconds` (`SkeletonKing.TryTakeBurstBone`, a dying king's burst stops), each the aimed throw strayed
  at random within `SkeletonKingBurstSpreadDegrees`, `SkeletonKingBurstPitchDegrees` and `SkeletonKingBurstSpeedJitter`
  (`SkeletonKing.ScatterVelocity`), through the same `MobMissiles`
  (merged into `ThrowAction`'s projectile list; a hit by either knocks back `SkeletonKingBoneKnockbackSpeed`), and
  the summon as a ring of skeletons (`SkeletonManager.Spawn`, standing spots at the feet level,
  a cell below or a cell above, so a king on the altar raises them on the roof), never more living than
  `SkeletonKingMaxMinions` nor more than its tower's living limit leaves room for (see "Piles"); summoned skeletons have no floor, so the lock recount ignores them. The king is leashed to its
  home: past its leash it walks back (`SkeletonKing.HomeMove`), and knocked far past it or below the roof it is put back on
  the altar (`EnforceLeash`); with no target for `SkeletonKingResetSeconds` it heals to full and its brain resets. Tuning:
  the "Skeleton King" block of `MobConfig` (first guesses).
- **Mechanics over stats (PR-9)**, tuned so a bronze set is a tight fight: the slam's shockwave
  spares a target in the air at the impact (`IMobTarget.IsGrounded`: the camera's own, a server player's last accepted
  state's), so a jump dodges it. From phase 2 the king is **warded** while any skeleton it summoned lives
  (`SkeletonKing.Warded`, set by the manager each frame; `ScaleDamage` takes `SkeletonKingWardDamageShare` of a blow, at
  least 1), shedding bone-white chips; kill the adds first. Two more attacks ride the same attack count, now five
  variants by remainder (protocol 79): the **block rise** (the bone eruption, `EruptionVariant`, on the `rise` clip's
  release; every phase, at a grounded target in `SkeletonKingEruptionMinRange..MaxRange`, its own cooldown): the king
  squares up to the target and one line per phase (`BoneEruption.LineDirections`: one straight at the target, the others
  `SkeletonKingEruptionLineSpreadDegrees` to either side with open ground between; two lines put the second on the side
  the attack count's parity names, so a mirror agrees) is picked when the wind-up starts and marked on the ground; at the
  release the lines run from its feet (`BoneEruption`, GL-free), each point cracking
  `SkeletonKingEruptionTelegraphSeconds` before it bursts (the unburst rest of each line stays a red ground mark), and each burst throws its ground column up
  (`GroundHeave.Spike`); a burst bills `SkeletonKingEruptionDamage` and a throw up to every target within its radius,
  once per rise however many lines touch it (`SkeletonKingManager.BillEruption`). The **bone rain**
  (`RainVariant`, on the invoke clip's summon event; phase 3): `SkeletonKingRainPoints` spots marked round the home
  (`BoneRain`, seeded by the attack count, so a mirror marks the same) are red ground marks for `SkeletonKingRainDelaySeconds`,
  then a bone falls straight onto each (`MobMissiles`). A client's mirror starts both from its own clip events
  (`AnimateMirror`), for their looks only (`SkeletonKingEffects`). The ward rides the king's item field above its
  phase byte (`SkeletonKing.NetWardBit`, protocol 101: `PackNet`/`MirrorNet`), so a client's mirror sheds its ward chips too. `visual-examples/skeleton-king-phases.json` (`VOXEL_TIME=147`) films the ward, an
  eruption and a rain, and `visual-examples/skeleton-king-telegraphs.json` (`VOXEL_TIME=147`) films the fight from over
  the roof through all three phases (the wind-ups, their marked ground and the one-, two- and three-line rises).
- **The rework (CB-8)**: the fight is meant to be read and dodged, not tanked.
  `SkeletonKingBrain.Choose` picks by weight (`SkeletonKing*Weight`) among the attacks `Eligible` allows (each off its
  own cooldown, `CooldownOf`), the attack picked last at `SkeletonKingRepeatWeightFactor` and never a third time in a
  row, so no move dominates. The **bludgeon** (the slam, a 1.55 s `slam` clip with its impact at 1.05 s, before the wind-up
  stretch below) marks its cone the moment it starts (`OnAttackStarted`, the `RealmMob` hook that runs on a client's
  mirror too) and smashes only the cone in front (`SkeletonKing.InBludgeon`: `SkeletonKingBludgeonReach`,
  `SkeletonKingBludgeonHalfAngleDegrees`) as a heavy blow (`HitKind.Heavy`: a shield blocks it, a sword guard does
  not); a blocked bludgeon staggers the king for `SkeletonKingBlockedStaggerSeconds` (`SkeletonKing.Stagger`), and past
  the cone a weak ring (`SkeletonKingBludgeonRingRadius`, grounded targets only) can be jumped. The **volley** aims each
  bone as it leaves the hand at where the target will be (`SkeletonKing.LeadPoint`, from `IMobTarget.Velocity`): the
  first `SkeletonKingVolleyAimedBones` fly true, the rest stray a little. From phase 2 the **grave charge** (`charge`
  clip, the rush starting at its `release` event: `ChargeVariant`) marks its lane, then rushes straight along it at
  `SkeletonKingChargeSpeedFactor` until the leash, hitting a target it touches once (`ChargeNumber`) as a heavy blow
  (a shield block stops and staggers it); the **bone cage** (on the invoke clip: `CageVariant`) marks a ring
  (`BoneCage`, seeded by the attack count) `SkeletonKingCageDistance` in front of the king, with one gap, which bursts
  after `SkeletonKingCageDelaySeconds` (`BillCage`). The second form opens with a **roar** (on the invoke clip:
  `RoarVariant`) that pushes every target near it away unhurt, and adds the **whirlwind** (`whirl` clip, `WhirlVariant`):
  a crouch, then a low sweep all round at its impact that every grounded target in `SkeletonKingWhirlRadius` takes (a
  jump clears it). Nine variants ride the attack count. `SkeletonKingTests`,
  `SkeletonKingManagerTests` (`AShieldThatBlocksTheBludgeonStaggersTheKing`).
- **Wind-up tells**: every attack holds a readable pose with a small shiver before its event
  (`tools/generate-skeleton-king-model.py`): the slam raises the club two-handed straight over the crown, the summon
  holds it out in front in both hands, the whirlwind crouches with it wound back round the side, the volley winds the
  free arm back the same way, the rise cocks the club behind the shoulder with the free arm pointing the lines out, and
  the invoke (rain, cage, roar) raises both arms wide. The moment an attack starts (`OnAttackStarted`, on a client's
  mirror too) it marks where it will land, `SkeletonKing.Telegraph`: the slam's cone and shockwave ring, the whirlwind's
  rings, the charge's line, the rise's lines and the summon's spots (`SkeletonKing.SummonSpot`, the manager's own
  spots), held until its clip's event (`TelegraphLeft`, from the clip; the event itself, a stagger or death ends it).
  `SkeletonKingEffects` makes that ground shiver (`GroundHeave.Tremble`, each column once, harder as the
  blow nears). What a player reads is the **ground marks** (`Particles/Telegraphs/`): `KingGroundMarks.Collect` turns the
  king's `Windup` (the attack, its feet, facing and length, kept from `OnAttackStarted`) into translucent `GroundMark`
  decals of the exact ground the blow hits (the bludgeon's cone and its shockwave ring's edge, the charge's lane, the
  whirlwind's disc, a rise's lines; grave green discs on a summon's spots), plus the live hazards (each eruption line's
  unburst rest, every cage and rain spot), each filling in from its origin as its blow nears (`GroundMark.Fill01`).
  Ground marks are a boss's: `BossGroundMarks.Collect` asks `Mob.IsBoss` (the mobs with a boss bar) before it hands a mob
  to its collector (`KingGroundMarks`, `MagmaGroundMarks`, `GardenGroundMarks`), so an ordinary mob, however large its
  attack, is read from its wind-up pose alone. The one other use of the decal is the look of an
  impact, a yeti's frost ring (`YetiShockRing`).
  `GroundMarkMesh` tessellates them and `GroundMarkRenderer` (`ground-mark-*.glsl`, `JuiceConfig.GroundMark*`) draws them
  alpha-blended over the ground before the water pass (`WorldRenderer`). The continuous border stays on the hit
  boundary while a bright front advances with the wind-up. Chevrons show the direction of a lane. Circular marks
  have a segmented band with diamonds and moving dashes, with both edges outlined on a ring. The textureless
  vertices use `Layer` for lane, closed arc and hollow center flags passed through `world-ribbon-vertex.glsl`.
  Marks clear the peak of the cosmetic ground tremble. Full raised blocks still occlude them. Every attack's **wind-up** plays `SkeletonKingWindupFactor` times as
  long as authored (`SkeletonKing.WindupFactorOf` through `RealmMob.StartAttack`/`MirrorAttackCount` into
  `EntityAnimator.Play`'s wind-up factor, which slows a clip only up to its first event), on the server and a client's
  mirror alike, and `TelegraphLeft` stretches with it. Cosmetic marks, no wire change.
- **Sounds** (`king_*` in `tools/sfx-patches/`): the wind-ups by pose, so each can be told by ear: `king_raise` (slam, rise), `king_gather`
  (volley), `king_brace` (charge, whirlwind), `king_invoke` (summon, rain, cage), then the blow and what it does. They are the
  entity file's `voice.clips`; `Particles/Collapse/SkeletonKingEffects` plays what follows an attack by itself: `king_burst` along an
  eruption's lines (at most one every `JuiceConfig.KingBurstSoundSeconds`, the nearest), `king_cage` and `king_rain`.
- **The boss bar** comes from `BossSelection.Nearest` over `World.Mobs` (`MobDirector.RefreshMobs` adds the kings), in
  singleplayer and from a client's mirrors alike, limited by the king's `Mob.BossBarRange`
  (`SkeletonKingBossBarRangeBlocks`; the sandworm's is unlimited). A boss with several pools (`Mob.BossBarParts`, the Old
  Bloom's hearts) has one short bar for each living one (`BossBarPieces`, GL-free): a pool at zero drains its bar empty,
  then the bar closes over `HudConfig.BossBarPartLeaveSeconds` while the rest grow to share the width, and a healed pool
  gets its bar back. A boss new to the bar (walked up to, joined, loaded, or taking another's place) shows only its living
  pools at once. A boss with one pool keeps its one bar. A client works from the mirrored hearts. The boss it shows (`BossSelection.Shown`) has no look-at label or hearts
  (see "HUD and feedback" in `player-systems.md`).
- **Saves and the wire (BT-6)**: `stations.json`'s `TowerData.Altar` (the state's name, absent = Dormant; a Ritual restores
  with the seconds it had left, `TowerData.RitualLeft`, a full timer when absent) and `entities.json`'s king (a `MobData` with `TowerCell` its tower; a
  fading king is not saved): a restore re-binds it through `TowerPlacement.TryGetSite` and `Towers.Track(site).KingHome`
  and spawns it with no rise and no ritual, resuming the fight, and the tower stays Awake while the entry is pending.
  Protocol 27: each tower's altar state byte at the end of its `StationState` record, and `NetEntityKind.SkeletonKing` (14),
  its phase in `ItemId` (clamped to 1..3 on read) and its attack count in `Ammo`; a client mirrors it unbound
  (`SkeletonKingManager.SpawnMirror`, no leash, no summons).
- **Scenario and tests (BT-6)**: the `altar` op (`World.Landmarks.UseAltar` plus its toast); `visual-examples/skeleton-king.json`
  (`VOXEL_TIME=147`) clears the default tower's floors with `towerclear`, then films the altar, the ritual, the rise, the
  boss bar, the slam, the volley and a summon. Tests: `TowerAltarTests`, `TowerAltarWorldTests`,
  `SkeletonKingTests` (the burst's scatter and timing), `SkeletonKingManagerTests` (the slam's shrapnel: `ASlamThrowsBoneShrapnel`,
  `ASlamShardFliesThroughTheKingAndASkeletonAndHurtsOnlyTheTarget`,
  `ASlamShardPassesThroughAJumpingTargetAndHitsAGroundedOne`), the altar cases of `TowerPlacementTests`,
  `TowerManagerSaveTests` and `StationNetCodecTests`, the king in
  `WorldLifecycleTests`, `NetworkEntitySyncTests`
  and the loopback `GameServerTests.AClientRaisesTheSkeletonKingFromAClearedTowersAltar` and
  `ASealedAltarRaisesNothingForAClient`.
- **Known gaps (BT-6)**: tower chunks saved before
  BT-6 keep an air altar cell, so that tower's altar cannot be clicked; the king's numbers are first guesses.
- **The tower's skeletons die with the king**: the first `TowerManager.Update` after a tower turns Defeated kills every
  living skeleton bound to one of its floors or standing over its footprint disc (the king's summons), once
  (`PurgeDefeated`, `TowerRecord.SkeletonsPurged`, never saved, so a reload kills restored ones too).
- **The forcefield's end** (tuning in `TowerSceneConfig`): a defeated tower's altar fires a beam into its dome and the
  film dissolves from the hit outward; while it goes the tower begins to tremble, and trembles on after the scene; only then
  does the collapse begin. One authoritative clock, `TowerRecord.DomeSeconds` (null until it starts, past `ShowSeconds` the
  scene is over, `IsDomeGone`, at `EndSeconds` the collapse is due, `IsDueToFall`), times everything, so it ends the
  same with nobody there, after a skip, after `World.Landmarks.DefeatTower` and after a reload. `Simulation/Tower/TowerDomeFalls`
  runs it from `TowerManager.Update` before the collapse: it waits while the king is still dying
  (`TowerRecord.IsKingDying`, set by `SettleAltars` until his body is gone), then takes every living player in, on or close
  round the tower (`IsAtTower`: `ViewerRangeBlocks`) to the scene (`SceneStage`, "Scenes" in `player-systems.md`) and
  clears each dome cell once `ForcefieldDissolve.IsCellGone` says none of its film is left (an unloaded or refused one is
  left to the collapse, which writes the dome's cells too). The shots (`TowerSceneShots`: from the ground outside, over the
  parapet onto the altar, level with the dome) each try heights, distances and bearings round the tower and take the first
  whose eye stands in open loaded air with a clear line (`CameraSight.Sees`, which looks through the forcefield) to the
  dome; their seconds plus the cut are `ShowSeconds`. **Saves**: `TowerData.Dome`; a scene cut off by a reload is not
  taken up again, its clock is, and a defeated tower whose collapse had begun goes on falling at once. **The wire**
  (protocol 200): each tower in the `StationState` snapshot carries the clock in `ClockStepSeconds` steps; the mirror runs
  it on (`AnimateMirrors`) and never back. **The show** (`Effects/Tower/TowerDomeEffects`, cosmetic, on both sides from the
  record alone): motes drawn to the altar, its flare, the beam, the light at the hit (`TowerBeam`, drawn by
  `TowerBeamRenderer`), sparks off the dissolving film, two point lights, a shake at the hit and the sounds
  `altar_charge`, `altar_beam` and `dome_fade`; the film itself is the world shader's ("Forcefield shimmer" in
  `rendering.md`). **The trembling** (`TowerTremorEffects`, off the same clock, its strength and sway from the GL-free
  `TowerTremor`): from `TremorFromSeconds`, still in the last shot, to `EndSeconds` the tower's blocks shudder (`TowerTremble`,
  a lean linear in the height that only `test-vertex.glsl`'s chunk draws take, so the cells, light and shadows stay put),
  dust in the shades of the block it leaves (`FireParticle.StoneDust`) and grit of that block run off its walls, the roof's
  edge and the ceilings over a player inside, `tower_rumble` rolls and whoever stands on or near it is shaken, all growing
  to the end. It goes by the clock and not by a viewer's scene, so one who skips sees and feels it sooner. No block changes
  before `EndSeconds`. `visual-examples/tower-cinematic.json` films it from the king's death to the collapse. Tests:
  the loopback `TowerSceneServerTests`. Known gap: the shader shows one
  struck dome and one trembling tower at a time, the nearest.
- **Collapse (BT-8)**: once it has trembled out the tower falls into a ruin. `TowerManager.Update` polls
  `TowerRules.CollapseDue` (Defeated, `IsDueToFall`, not done) every frame after the door/pile sweep, so a live defeat and one restored
  from a save take the same path; the tower trembles for `MobConfig.TowerCollapseDelaySeconds` after the scene
  before it is due, and a restored collapse resumes at once. Only a record built from a world site (`TowerRecord.Site`) collapses. **The rule**
  (`WorldGen/Structures/TowerRuin.RuinAt`, GL-free and pure in cell, seed and site, salt `0x5E80`, no cache; it returns a
  packed `StructureCell` or `StructureCell.None` to keep the cell, like `TowerGenerator.CellAt`): each wall column
  keeps a hashed stump (`TowerRuinStumpMinBlocks..MaxBlocks` over the ground slab), every unbreakable cell at or below its
  stump (the palette bricks, ground slab and foundation included) becomes the dressed stone or the cobble
  (`TowerRuinCobbleShare`) of the site's `TowerRubble`, picked by its biome (sandstone and sand in the desert, frost stone and
  permafrost in the taiga and the frozen plains, charred bricks and ash in Charred, mossy cobblestone and mud in the jungle, swamp
  and mangrove, stone bricks, cobblestone and gravel elsewhere), doors, piles and the altar become air, everything above the stump becomes air except floor 0's
  breakable dressing on the ground slab (its chests included), and a `TowerRuinRubbleChance` share of the room's air columns
  gets a loose (`TowerRuinLooseShare`) or cobble pile at `GroundY + 1`, always on the solid ground slab so no sand or gravel falls; the apron and
  breakable cells below a stump are kept, their plain stone (the stair's slabs, the walkway, the dressing's cobblestone, slabs and
  walls) turned to the biome's by `TowerRubble.Weather`. **The staging** (`Simulation/Tower/TowerCollapse`, built over a box
  and a rule delegate, the test seam): a main pass walks layers from the site's `TopY` down to `BottomY` under
  `TowerCollapseScanCellsPerFrame` (shared by every collapsing tower; every cell costs one, a waiting chunk's too, so a pass
  over an unloaded tower never hitches) and the writer's `TowerMaxBlockWritesPerFrame` (shared with the door/pile sweep), so a
  whole tower takes some tens of seconds. A cell whose chunk is unloaded puts that chunk on a waiting set and the pass moves
  on; once the main pass is done each waiting chunk is swept top-down when it loads. Done is the main pass finished with
  nothing waiting, and permanent. An air-to-solid rubble write into a cell a target's body overlaps is skipped
  (`PlayerContext.BodyOverlapsCell`). A replaced chest spills through `ChestManager.NotifyBlockRemoved` (`World` wires the
  writer's `spillChest`). **Saves**: `stations.json`'s `TowerData.Collapse` (`TowerCollapseData`: the main pass's `NextY`, the
  `Waiting` chunks, `Done`; the in-layer index is not saved, since a rescan is idempotent: a cell no longer holding its
  expected block reads gone); an entry on a tower that is not Defeated is ignored, and a Defeated tower with none (a save from
  before BT-8) starts a fresh collapse. No wire change: clients see the ruin through the `BlockChanges` journal (protocol
  stays 27). **No fall damage**: the moment a collapse starts or is resumed from a save every
  living player inside the tower (over its footprint disc, above floor 0's slab) gets the `featherfall` status effect
  (`MobConfig.TowerCollapseFallEffect`, 60 s, `fallImmune`; `TowerRecord.CollapseImmunityGranted` makes it once per
  session), and a fall during which the body was fall immune at any point bills no damage (`StatusEffectSet.FallImmune`,
  fed as `FallTracker.Observe`'s `fallImmune` by `LocalPlayer` and `ServerPlayer.ObserveAcceptedState`), so riding the
  ruin down or leaping off it never hurts. An intact tower shelters nothing, and a creative or flying player is refused
  the effect like any other. **Floor conquered**: when a floor's door opens (never the roof boss), every living player standing on it (`TowerRules.OnFloor`) is healed `MobConfig.TowerFloorClearHealMin`..`Max` HP (`IMobTarget.Heal`, authoritative side only), and `TowerManager.FloorConquered` (raised by the
  tick, and on a client when a snapshot shows a mirrored tower's door newly open) makes `Particles/FloorConqueredEffects` play the
  `floor_clear` sfx (camera within `JuiceConfig.FloorConqueredSoundRangeBlocks`) and send three shockwave shells
  out of the floor's axis across its whole height to the wall (no particles; the reach is `FloorConqueredEffects.InteriorRadius`, `JuiceConfig.FloorConquered*`), each an `Effects/Post/Shockwave`
  that `post-fragment.glsl` bends the screen with (it rebuilds each pixel's world position from the scene depth on unit 1). **The show** (`Particles/Collapse/TowerCollapseEffects`, cosmetic, tuning in `JuiceConfig.TowerCollapse*` and
  `TowerDebris*`, never built on a server): every cell going from an unbreakable block to anything else
  (`TowerCollapseEffects.ShowsCollapse`: only the tower's writer can do that, so a player's edit never plays it; a
  translucent one, the dome's forcefield, has no rubble and just winks out) inside a
  tracked tower whose king is killed, within `TowerCollapseEffectRangeBlocks` of the camera, crumbles into a few chips of
  itself (coarse `BlockDebrisSystem.Puff` chips, under a chips-per-second cap), and one near the wall (from `TowerDebrisMinRadiusShare`
  of the footprint radius out) that falls away to air, with the cell outside it on its main outward axis open (so the block
  clears the wall instead of landing on the stump behind brick still standing), may throw a whole block off the tower (`CollapseDebris`, under a
  launches-per-second cap and `TowerDebrisMax` alive): launched away from the tower's center with some lift, it tumbles,
  bounces and rolls on the terrain (it only reads cells through `BoxSweep`; no cell, body, damage, save or wire ever sees
  it, drawn by `ObjectPasses.RenderCollapseDebris`) and bursts into rubble chips when its life runs out, jolting a camera
  close by. The camera rumbles by its distance to the nearest falling cell (`ShakeFalloff`), in overlapping pulses every
  `TowerCollapseRumblePulseSeconds` like the sandworm's thump and the ritual's rumble, while cells keep falling (a
  per-frame hold through `SandwormEffectRules.HoldTrauma` would stay invisible: the view shake decays linearly, so adding
  `trauma * dt / 0.7` a frame never builds up). Singleplayer feeds it from the
  writer's `replaced` hook, a client from the cells its journal brings (`ClientMirror.ApplyNetworkBlockChanges`, against
  its mirrored tower records), so the same rule plays the same show with no wire of its own;
  `visual-examples/tower-collapse.json` (`VOXEL_TIME=147`) films it, `tower-ruin-biomes.json` the ruins of a desert and a taiga tower. Tests: `TowerCollapseTests` (top-down,
  the per-frame cap, unloaded cells waiting, the save round trip, done is permanent, no body entombed), the
  `TryReplace` and spill cases of `TowerBlockWriterTests`,
  the collapse cases of `TowerManagerSaveTests`.
  **Known gaps**: desert and frost towers fall to
  stone rubble too; a storeless world (a `VOXEL_SCRIPT` run) forgets a ruined chunk on unload, so it regenerates intact; a
  crash between a chunk's save and `stations.json` saying Done can leave an intact part never redone; a late-loading,
  unmodified chunk shows the intact tower until the waiting sweep reaches it; worldgen never builds the ruin itself; no
  collapse sound yet, and the thrown blocks cast no shadow and are not in the water mirror; mobs and drops standing in a
  rubble cell are not protected like players.

### Forest ent

A hidden surface boss, fought before the tower's roof: an oak of the ordinary forest that is no oak. `ForestEnt`
(`src/Entities/Ents/`, `forest_ent.json`, hp 640, `weakTo` burning, `toolDamage` axe x3.5, tuning `ForestEntConfig`) is a `GardenBoss` without a hall:
the ground marks, their wire, the roots and boulders posed from them and the cues are that body's (see "Lost Garden bosses" in
`realm-mobs.md`), while its fight (`EntFight`) is its own, since `GardenFight` needs walls. Its leaves, awake and asleep, are the blocks' own
size at every moment: the crown changes by whole blocks, never by scale.

- **Asleep** it stands on the block grid as a tree and is `IsConcealed` (no label, map pin or boss bar), does not move or
  fall, and nothing hurts it. The local player is kept out of its trunk (`ForestEntManager.KeepOut`; other mobs walk through).
  Its tells: two knots over a crooked split low on its front, one surface root too many, and a creak every
  `JuiceConfig.EntCreakMinSeconds`..`EntCreakMaxSeconds` within `EntCreakRangeBlocks`. Any blow, or a fire's tick, wakes it
  (`GardenBoss.Counts`); walking past does not.
- **The oak it passes for** (`EntOak`, GL-free) is a real mature one: the growth engine grows it on the ent's foot cell from a
  fixed seed, so its shape is a function of the cell and a client draws the same tree with nothing on the wire. Its lowest
  `TellBlocks` cells are forced to full logs, where the tells lie. `EntOakMesh` meshes it through `CellBatchMesher` with the
  world's `ColumnSource` (so bark, leaf style, fringe and biome tint are the blocks' own; a client waits for the columns),
  split into wood, leaves and fringe fins. `EntOakPasses` (`src/Rendering/Actors/`) keeps one per ent, builds it on a worker,
  looks again every second (a leaf gives way to whatever stands in its cell; a changed leaf style remeshes) and draws it for
  the camera (back faces culled like the chunks), the near shadow map and the mirror. Of the rig only `TellFace` and
  `TellRoot` are drawn meanwhile (`RiggedMob.ShowsPart`). No cell of it is in the world, so it casts no far-cascade shadow and
  shows no selection box.
- **Leaf color awake**: the skin's leaves are painted in one green; `forest_ent.json`'s `foliage` (`paint`, `parts`) names it
  and the groups that are all leaves, and `MobPasses` draws those multiplied into the foliage tint of the column the ent
  stands in (`FoliagePaint`, `EntityInstance.Paint`).
- **Waking** (`EntMove.Rise`) and **settling** (`EntMove.Settle`) are clips like its attacks. `IsChanging` through both: no damage
  counts and there is no boss bar yet. The rig's trunk takes the oak's place at once, and the oak's crown comes off
  block by block from the outside in, in `ShedStages` steps between `CrownFallFrom` and `CrownFallTo` of the clip
  (`ForestEnt.CrownShare`, `EntOak.ShedOrder`; settling plays it backward), each block falling to leaves (`EntEffects.Shed`),
  until only the rig's own tufts are left. Each step is a mesh of the leaves still there (`EntOakStages`, built ahead on a worker). Several fighters near it as it wakes raise its pool (`GardenBossConfig.HealthPerExtraPlayer`).
- **The fight**, authoritative only, round its place (`Home`): everybody within `FightRadius` is in it, it follows them no
  farther than `LeashRadius` (`RiggedMob.Walk`, stepping up one block, going round anything higher for `DetourSeconds`). Near
  (`ArmReach`) it takes turns with an arm **slam**, an arm **sweep** (the one blow a shield stops) and a **stomp** with root lines
  running out, and stomps at whoever is behind it; every `NearCycle`th attack, and every one at somebody who keeps away, is
  a **grasp** (its hands in the ground, roots under every fighter in waves) or a **shake** (acorns, at most half of them on
  fighters), or, at somebody within `ToppleReach`, a **topple**: it falls full length along a marked strip and lies open while
  it gets up. Near, it also **quakes**: both fists come down twice, each time with a wave along the ground (`Shockwave`) that
  only somebody off the ground escapes; whom the fists hit the wave spares. Each blow is a `GardenMark` announced for at least `GardenBossConfig.MinAnnounceSeconds`, and none starts while one
  still waits. `EntBlows` holds the damages. Under `RageShare` of its health it **rages**: tinted, faster, unslowed
  wind-ups, more roots and acorns, farther waves, and every slam is followed by a **backhand** with the other arm.
- **Reset**: `ResetSeconds` with no fighter and it walks home (put there after `ReturnSeconds`), roots itself and sleeps, whole.
- **Where**: `EntSites` (`src/WorldGen/Ents/`, switch `ForestEnts`, Dynamic worlds only), one hashed candidate a
  `CellBlocks` cell: forest, not a glade (`MaxOpenness`), dry ground level within `MaxStep` for `LevelRadius`, uncarved, away from
  the spawn, every surface structure, waystone, waterfall and rock. It writes no block; `IsNear` keeps worldgen's trees,
  fallen logs and boulders `TreeClearRadius` off, so none of its rules may read a tree. `EntGrove` (`src/Simulation/Ents/`,
  `World.Landmarks.EntGrove`, authoritative worlds) stands one asleep on each site within `RaiseBlocks` of a player, once its ground is
  loaded and nothing stands where its trunk goes; one asleep with nobody within `SetAsideBlocks` is set aside (`ForestEntManager.Park`). A slain one's cell is kept in
  `stations.json` (`StationSaveData.Ents`) and its site stays empty for good. An awake one is not saved: it is a whole tree after
  a reload. `/locate ent` (`StructureLocator.TryFindEnt`) lands before its face and passes over slain ones.
- **Planted**: a **suspicious acorn** (`suspicious_acorn`, `use.action: "summon"`; one in five of the acorns a frightened
  squirrel drops, `WildlifeConfig.SquirrelSuspiciousShare`) grows one on the aimed soil cell (`ForestEntManager.CanPlantAt`: the
  `soil` tag, a block of room round the body, the trunk's column free of all but leaves up to `CrownTop`, no other ent within
  `PlantApartBlocks`; not in the Lost Garden). It is `Sprouting` for `SproutSeconds`, asleep and unhurt, its oak drawn
  at `SproutStages` ages one after another (`EntOak.Aged`: a younger tree of the same shape, whole blocks; `SproutPace`), then wakes by itself. Sprouting is a bit of its packed stance; a mirror runs the
  clock itself. It has no site, so its death is not remembered and, asleep again with nobody near, it is gone.
  `visual-examples/suspicious-acorn.json`.
- **Axes**: an entity file's `toolDamage` maps an item tag to a factor on every blow dealt with such an item (punch, blade,
  thrown), applied in `MobStrikes.StrikeMob` (`EntityType.ToolFactor`), so singleplayer and a server agree. A factor above 1
  also plays the file's `toolSfx` and knocks chips of the mob's `blood` color off it (`JuiceConfig.ToolChip*`; the striker's
  own view, like the hit sparks).
- **Balance**: its pool and blows are a fair hard fight in copper-tier gear (leather armor, a copper sword or axe). Hit without
  a pause it falls to a copper sword in about 46 s and to a copper axe in about 22 s, the tool for the job. The hardest blow is
  the topple (33), under the Skeleton King's, and it buys the longest opening.
- **Reward**: always the **Heartwood Cudgel** (a copper-tier blade; a hit may root its target, `onHit` with a `chance`),
  oak logs, planks, bark and acorns, nothing past what an oak gives; the quest `forest_ent` on "Starting out".
- **Show**: `EntEffects` (`Particles/Collapse/`), from struck marks and cues, on singleplayer and a client. Sounds `ent_creak`,
  `ent_sprout`, `ent_split`, `ent_uproot`, `ent_topple`, `ent_roar`, `ent_rustle`, `ent_hit`, `ent_death`, and its blows `ent_swing`, `ent_rake`, `ent_pound`, `ent_acorn` (`tools/sfx-patches/`); its
  wind-ups, `ent_heave` and before a topple `ent_lean`, are the entity file's `voice`. It has no music of its own.
- **Its end**: the clip bellows, drops it to a knee and fells it full length (`fall`), and the body stays `EntDeathConfig.Seconds`:
  the crown turns to autumn and sails off, the eyes go out, the wood grays, moss closes over it and it crumbles into the grass
  (`EntDecay`, a function of `Mob.DeathAge`, so a client shows the same; `GardenBossDeaths`). One slain asleep (`Slay`) wakes
  first and dies `SlainAsleepSeconds` later, so a client learns it was awake; one only set aside is gone at once.
- **Model**: `tools/generate-forest-ent-model.py`: the clips `dormant`, `rise`, `settle`, `idle`, `walk`, the attacks, `rage`,
  `hurt` and `death`, with `Root_1..16` and `Boulder_1..12` (its acorns), which cap how many marks it can show. Its rest
  pose is the bare trunk with the tells: DevStudio's `dormant` shows that, not the oak the game draws over it.
- **Wire** (protocol 208, the moves of 271): `NetEntityKind.ForestEnt`, state in the item field (`GardenBoss.PackNet`), marks as `GardenMark` entries.
- `EntFightTests`, `EntGroveTests`, `EntSitesTests`, `ForestEntServerTests`, cases in `NetworkEntitySyncTests` and
  `visual-examples/forest-ent.json`, `forest-ent-disguise.json` (asleep among grown oaks from 8, 20 and 50
  blocks, day and dusk) and `forest-ent-disguise-cold.json` (two other climates), all with `VOXEL_TIME=147`.

### Sandworm

The desert boss (`plans/SANDWORM.md`, tuning in `SandwormConfig`, of the stand and the rhythm in `SandwormStandConfig`): a chain of 14 rigid segments sharing one health pool, summoned
with a **dragonfly wing** (`use.action: "summon"`, `use.entity: "sandworm"`, `SummonItem`, a drop of the dragonfly, never crafted),
never spawned naturally. Right-clicking anywhere in the desert, at any block or at nothing (`SandwormManager.CanSummonAt`: a loaded cell of a
desert column at most `SummonDepthBlocks` under the land, none alive, room under the hard cap; a client judges the same rule to predict) starts a thump and then the hunt.
It burrows **virtually**: it never edits a block, so the edit-path hooks, saves and the journal never see it; a segment under
the sand is simply not there to hit.

- **Content.** `assets/data/entities/sandworm.json` (hp 1450, `hitSfx`/`deathSfx`, loot `sandworm`: half the time the
  `wormscale_tunic` (chest armor a step over iron's, immune to slowness), plus always the fangs the `fang_dagger` (a slice that
  leaves venom) is crafted from, which nothing else in the game drops, sandstone and a chance of the magnet
  charm) and its Blockbench project `sandworm.bbmodel`, generated by `tools/generate-sandworm-model.py` (also the skin and the
  `sandworm_fang` sprite; `--check`). The eyeless `Head` carries a lip with fixed teeth, the inner tooth ring `Jaw` and six
  `Petal0..5`, lobes that shut over the mouth in a bud and fold back about their hinges. `Body` repeats along the chain, with
  horns down its back and raw flesh under its children `Plate0..7`, which lie flat and lift about their front hinges while it
  stands (`SandwormPose.Plate`), and `Tail` tapers to a tip. Each group faces -Z at the origin. DevStudio plays its clips (`idle`, `bite`,
  `hurt`, `roar`, `spit`, `slam`) on the three parts laid out in a row; the game poses them itself.
- **The chain** (`SandwormChain`, GL-free): `Follow(head)` drags every segment to its fixed link distance behind the one ahead, so
  moving the head tugs the whole body; a link may not bend past `MaxBendDegrees`. `SandwormPosture` then does what trailing alone
  does not: a stretch hanging in the air falls to the sand unless the worm flies (`Flies`), a calling worm rears its neck, a slam
  swings the tail up over its point and down, a coil lays the body in a ring, a standing one is a column (`SandwormColumn`), a
  dying one lies down. It is a function of the
  `SandwormStance` (phase, clock, facing, set-piece point), so a mirror poses the same body.
- **The brain** (`SandwormBrain`, GL-free, a roll source injected) owns the head's motion and the way between phases: `Thump`
  (rumbles in place) -> `Dig` (tunnels toward where its target will be, `Lead`, at most `LeadMaxSeconds` ahead; locks the point it
  will surface at within `LockDistanceBlocks`) -> `Breach` (erupts, the head chomps) -> `Air` (steers, and at the apex dives or
  slides; a repeat of the last pick is less likely) -> `Dash` (flat along the sand, turning slowly enough to dodge) and `Retreat` (no
  target for `RetreatAfterSeconds`: sinks away and is gone). Its signals are `Telegraph` (how near the blow is, 0..1), `Shake`,
  `Contact` (chomp, slide) and `SurfacePoint`/`SurfaceYaw`, the point and yaw its set piece is laid out from.
- **Its rhythm.** A breach's dive or slide and a finished set piece each count as a blow; after `PressureMoves` of them
  (`PressureMovesEnraged`) it takes a breath, circling wide at `BreatherRadius` with only the slam or the stand allowed. A set piece used
  goes to the end of the list, so all of them get their turn. Right under the spot it locked on it goes quiet for `HushSeconds`
  (no quake, no churning sand, a full mark), then breaches; a dive marks where it will come down. Two moves lead on: a leap follows
  the quicksand onto whoever is in range of it (`FollowWith`), and whoever is still inside at the end of the ring is struck at from
  below (`SandwormMove.After`). Neither of them, nor the second phase's chain of dives, goes on once a stand is due.
- **The stand** (`StandMove`, phases `Rise` to `Sink`, which stay last in `SandwormPhase`): `FirstSeconds` into the hunt and then every
  `EverySeconds` (`EveryMinSeconds` at full fury), `BreachHasteSeconds` sooner for each breach. It swims to `OffBlocks` from its target,
  the sand churns there for `ChurnSeconds`, and it rises as a column rooted at `SurfacePoint`. **This is the player's window**: the
  plates stand open over a flushed, beating flesh, every segment takes `OpenDamageFactor` of a blow (`DazedDamageFactor` while it is
  helpless) with a flesh sound and no sparks, and its touch does nothing. It makes `Attacks` (`AttacksEnraged`) attacks with a pause
  before each; `StandBag` deals them in shuffled rounds, never the same twice in a row:
  - *Spew*: throat swelling behind shut petals, a hiss and fumes, a marked cone; then a stream (`venom_gob`) that turns after its
    target slower than somebody runs round it close by. A gob hurts at most every `SpewHitSeconds` and poisons; where one lands a pool
    of venom lies for `PoolSeconds` (at most `Pools`), which poisons whoever stands in it.
  - *Brood*: gulps, then retches `BroodScarabs` giant scarabs onto marked spots before it (`ScarabBrood.Retch`), under the call's rule on
    how many may live.
  - *Bow*: rears to its full height over a marked strip it stops following `BowLockSeconds` before the fall, comes down along it (a
    `HitKind.Heavy` blow) and lies dazed for `DazedSeconds`, its head on the sand.
  - *Lob*: the answer to a target past `LobFromBlocks` (or past the bow's reach): globs in a row across the line it runs along, each on
    its marked spot, bursting and leaving a pool.

  `ReelShare` of its health lost in one stand, or its rage beginning in one, makes it reel, helpless, for `ReelSeconds`. Either way
  it ends in a shudder and a dive. Every beat is a phase with its own clock, so pose, marks and effects follow from it on a mirror.
  The blows are `SandwormStandBlows`.
- **It never idles** but for the stand. A target right over it, or one that hovers out of reach, is prowled round (`ProwlRadiusBlocks`) rather than
  waited for, and a move that keeps the head in place (`SandwormMove.Stands`) starts only after `RoamBetweenStandsSeconds` of real
  travel.
- **Its other moves** (`Entities/Sandworms/Moves/`, one class each, asked in the order of `SandwormBrain._moves` on a dig step; range,
  chance and cooldown gate each, `Order` forces one for a test or a scenario). Every one is warned of in its own way:
  - *Tail slam* (`TailSlamMove`): by the tail as a dash ends or a dive goes under. The tail rises over the marked spot for
    `TailSlamWindupSeconds` and comes down once, a `HitKind.Heavy` blow only a raised shield turns.
  - *Encircle* (`EncircleMove`, enraged): circles under the sand, then a `SandRing` closes in, every ring leaving the same gap.
  - *Coil* (`CoilMove`, enraged): the whole body on the sand as a wall round its target, going round and drawing in, with one gap
    between head and tail. It hurts to touch after `CoilGraceSeconds`; whoever is still inside at the end is bitten at from below,
    and getting past `CoilEscapeBlocks` breaks it off.
  - *Call* (`CallMove`): only as its rage begins. Rears up, drums, roars, and `CallScarabs` giant scarabs dig out of the marked mounds (`ScarabMounds`)
    round its target. `ScarabBrood` lets no more come while more than `CallLeftOver` of the last lot live, and digs them in again
    when the worm is dead or gone; they drop nothing and are not saved (`GiantScarab.IsSummoned`).
  - *Leap* (`LeapMove`): draws its head up, then throws its whole body in an arch onto the marked spot, with a dive's shockwave;
    under the arch only the head hurts.
  - *Quicksand* (`QuicksandMove`): heaves a glob (two enraged) onto the marked spot, which leaves a pool (`QuicksandPool`,
    `SandwormQuicksand`) for `QuicksandSeconds` that slows whoever stands in it, at most `QuicksandPools` at a time.
  - *Spit* (`SpitMove`): from `SpitMinRange` out, the head over the sand, a row of sand blasts that hurt and slow.
  - *Ridge* (`RidgeMove`): a `SandRidge` runs along a fixed line, each point marked and then erupting; the worm swims under it.
- **Fury and the second phase.** `Aggression` (the smoothstepped share of health lost, set by the manager each frame) moves every
  speed and cooldown from calm to furious (`Furious`), and even calm it is faster than a sprint. Under `EnrageShare` of its health it
  is `Enraged`: when that happens in the middle of a hunt it first rears and roars (a call, with scarabs only if they may come); then
  dives chain up to `EnragedChainBreaches` breaches, the dash turns `EnrageTurnFactor` faster, the spit fans out, the coil and the
  encircle join in, and its plates let more through.
- **What a blow finds** (`SandwormBody`, `SandwormTrail`). Each segment is a capsule as long as it is drawn, and any part of it
  above the sand can be hit; `IsExposed` (a good part above) only decides whether its touch hurts. A left click strikes the point
  of the body under the crosshair, else the drawn point nearest to it (`Mob.AimPoints`, `Combat.GatherTargets`, `SwingTarget`),
  and that very point decides the damage: head and tail take a blow whole, a plated body segment `BodyDamageShare` of it
  (`BodyDamageShareEnraged` in the second phase) with sparks (`LastDeflect`). On a server a swing may also land where a segment
  was within the last `TrailSeconds`, since a player strikes the body it was sent a trip ago.
- **The mob** (`Sandworm : Mob`): `Position` is the head. The hooks for a body of many parts are in `entities.md` ("Bodies of many
  parts").
- **The manager** (`SandwormManager`, joins `MobCaps`, not a `RealmMobManager`): picks the nearest target within
  `HuntRadiusBlocks` in any biome (a non-immune one first, an immune one when it is alone, so a hovering camera can film
  it), keeps digging toward where it last saw a target for `TargetMemorySeconds`, bills the contact once per
  `ContactCooldownSeconds`, the eruptions once a target for each ridge or ring (`SandEruption`), the slam, the dive's shockwave (a
  jump dodges it, `IMobTarget.IsGrounded`), flies the spits and globs, rolls the loot on a kill and
  retires a worm nobody is near or whose head strays `DesertLeaveBlocks` from the desert. Registered in `World`, `MobDirector`
  (update, billing, `RefreshMobs`, the `spawn` op: the worm's head starts one burrow depth under the given feet),
  `WorldPersistence` (a restored worm resumes hunting, never thumps again) and `ClientMirror`.
- **Look.** `MobPasses.GatherSandwormParts` (the draw and the shadow pass share it) draws every segment that shows, shaped by
  `SandwormPulse` (GL-free): waves of muscle run down the body, slow at rest and fast as it swims, a lump of sand climbs its throat
  before a spit, a ripple runs out both ways from a blow, and the petals and inner teeth shut in a wind-up and gape with the blow. The
  second phase flushes it (`BodyTint`). Its **death** (`SandwormPosture.Die`, `DeathSeconds`): wherever it was struck down it rears for
  a last roar, drops flat, and falls in on itself segment by segment from the tail on.
- **Show and sounds.** `Particles/Sandworms/SandwormEffects` (never on a server) reads only the phase, its clock and the signals: a
  mound of raised ground blocks runs along over a head that swims under the sand (`GroundHeave.Swell`, higher the nearer the
  surface) with the earthquake (camera trauma by distance), sand churns where a blow will land, bursts where it breaks out, lands,
  goes under or erupts, dust along a slide, simmering quicksand, and each falling segment of its death; `SandwormStandEffects` plays the stand's. The `worm_*` sound groups play
  from there, with a warning before each blow (`worm_growl` a leap, dash, spit or quicksand, `worm_rear` its tail or its length going up,
  `worm_gulp` a brood, `worm_hiss` a stream or a lob); the plate's or flesh's hit and the death are the server's (`HitSoundGroup`, `deathSfx`). The ground marks are
  `SandwormGroundMarks`.
- **Multiplayer.** The head is a mob entry (`NetEntityKind.Sandworm`: the phase in the ammo field, the velocity for dead-reckoning,
  the segment last struck in the item field), each body segment a `SandwormSegment` entry (its chain index in `Ammo`), put in place
  each snapshot (`SandwormChain.Set`) and dragged on between. A `SandwormTarget` entry with the same id carries the set piece's
  point, its yaw, the nearness in thousandths and, in the velocity, how far off the lob is aimed, from which `SandwormMirror` lays out the same ridge, ring, slam and mounds; the pools
  are `NetEntityKind.Quicksand` entries, their `SandwormPoolKind` in the ammo field. The scarabs are ordinary mobs.
- **Tests.** Beside those named: `SandwormBrainTests`, `SandwormStandTests`, `SandwormManagerTests`, `SummonItemTests`, the mirrors in `NetworkEntitySyncTests`, the save
  round trip in `WorldLifecycleTests` and the loopbacks in `GameServerTests`. Scenarios, all with `VOXEL_TIME=147`:
  `visual-examples/sandworm-revamp.json` (every move in turn, the rage and the death, by the `sandworm` op), `sandworm-stand.json` (the stand and each of its attacks), `sandworm.json` (an
  encounter as it comes) and `sandworm-ring.json` (a circle and a ring from above).
- Known gaps: it hurts players only (no mobs, no blocks); the numbers are not play-tested (`SW-1`).
