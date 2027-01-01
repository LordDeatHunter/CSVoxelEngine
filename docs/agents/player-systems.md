# Player systems: HUD, water, health, mana, effects, gear, chests, waystones, quests

HUD and feedback, swimming and water depth states, drowning, lava, regeneration, mana, status effects (player side), gear and armor, bone shrapnel, chests, waystones and quests.

**HUD and feedback.** The crosshair is drawn as five pieces cropped out of its 16x16 texture (a
center dot and four pills): the arms slide outward with the eased `Camera.ThrowCharge` while a throw
is charged, a smooth ring (96 line segments, like the loading spinner; the only progress ring, `HudRenderer.DrawProgressRing`) around it fills with `LeftClickAction.Crosshair.Progress` (a mined block's break, or the axe's split of the log on an aimed stump; 0 in creative or
with no target), and the hit marker flashes an X at the connecting-hit sites the hit-stop uses (a
landed punch, slice or sword swing) and on every swing of a tool that cannot mine the aimed block, fading over `HitMarker.Seconds`. At the top of the
screen the **look-at label** shows the targeted block: its name and a small spinning 3D render of
it, pushed below the compass bar and the clock's card (which hangs under the bar with both equipped) (`TopStripRenderer.DrawLookLabel` and
its `LookLabelTop` over `BlockCubeCache`; a staged block shows the model, and with `stageNames` the name, of the stage its
cell is in), the name in red while the held item cannot mine
it, and "Unknown" with a flat dark silhouette until its item has been obtained or the block was studied with the Codex
Arcana (`LookLabel.Recognizes`); creative mode and a
block with no item at all or one its structure locks (`siteLocked`: nobody could take it yet) always know, and `X` adds id, state, sun/block light and cell debug lines
(`LookLabel`, `LeftClickAction.LookAt`, `look-label.json`). With the Codex Arcana in hand the label of a
block or mob gains one line (`LookLabelState.Aspects`, `LookAspects.For`): its aspects as icons with amounts once it
is studied, a faint "Not studied yet" before; see "The Codex Arcana" in `arcana.md`. A station's status line may lead with an
item's icon (`LookLabelState.DetailIcon`, what a stamp mill, sawmill or quern holds; `TopStripRenderer.DrawIconLine`). A **mob** under the crosshair takes the label's place (`LeftClickAction.LookAt` asks `EntityLookLabel.Pick` first: the crosshair ray, from the head along the selection ray's aim within `World.InteractionReach`, against each mob's hitbox (`Mob.RayMeetsBody`) grown by `HudConfig.LookLabelMobMargin` on every side, the nearest hit winning and a block the ray hits first hiding it; a mob merely inside the attack's wide punch cone, `Combat.GatherTargets`, shows nothing; dropped items, falling blocks and explosives are not mobs and never show). `EntityLookLabel.For` fills the same `LookLabelState` with no cube (`IsEntity`): the kind's JSON `name` ("Champion" in front for a champion), a line of how it treats a player ("Boss", else its `attitude`, "Hostile" or "Neutral", then a champion's trait), its health as a red `StationBarKind.Health` bar captioned "Health current / max", and its status effects' icons in a centered row (`HudRenderer.DrawEffectRow`, the icons `DrawEffects` uses); `X` swaps the id line for the kind and danger tier. The boss whose bar is up (`BossSelection.Shown`) gets no name, attitude, health or effect icons here: the bar is its label, and only the Codex's aspects line and the `X` lines sit under it (it is still the look target, so no block behind it is named). It draws no hearts over its head either (`BillboardPasses.RenderEntityHealthbars`). A boss with no bar up (out of `Mob.BossBarRange`, the seated pharaoh, a second boss farther off) is labeled like any mob. It reads the mob the world holds, which on a client is the server's mirror: health, the effect mask and the champion state already ride every mob's `NetEntity` entry (`GameServerTests.TheLookAtLabelAClientDrawsForAMobReadsTheServersHealthEffectsAndChampion`; `visual-examples/entity-look-label.json`, `VOXEL_TIME=147`). "Obtained" is the inventory's own
set (`Inventory.Knows`, marked in `Add` and by `MarkKnown` when the player finishes mining the block, never by a blast or other non-player breaks, saved as names in `player.json` and riding the
`InventoryNetCodec` snapshot, so a server's player and a client agree), which also drives the
"New: <name>" toast on a first pickup or `/give`. `HudToast` draws one line above the item-name row
for the day toast ("Day N" as the sun rises through dawn), the inventory-full warning, the
first-find toast and the spell table's hold-a-staff hint; the circle screen and the orb table's hide the crosshair
and the hearts row like the [E] panel does; `HotbarNameFade` shows the selected item's name after a slot or item switch and
`HotbarPickupPop` bumps a slot whose count rises, the offhand slot sits left of the strip (`HotbarLayout.OffhandGap`; `Inventory.Offhand`, addressed as slot index `Inventory.OffhandIndex` by the slot readers, `EquipStackable`/`EquipTool`/`ClearSlot`/`MoveSlot`, so the panel's drag, click and unbind and their intents reach it unchanged; the F key swaps it with the selected slot, `Inventory.SwapHands`; it is saved as `InventoryData.Offhand`). Left click always uses the selected slot. A right click runs `RightClickAction.TryUseSelected` main hand first (`Inventory.UseHand(offhand: true)` points every `Selected*` reader and `ConsumeSelected` at the offhand for the length of the scope) and falls back to the offhand when the main hand claims nothing; a timed use or a throw charge remembers its hand, and a throwable in the offhand throws first. The server replays the same chain, so no intent names a hand. `LanternManager.Emits`/`EmitsFrom` and `UpdateHeld` cover both hands (a lantern shown in both burns once), and the offhand item draws in the left hand (`PlayerModel.GetOffhandAnchorMatrix`, the left arm's carry pose from `OffhandBlend`); `OffhandTests`. A **two-handed** item (`Item.TwoHanded`, JSON `hands: 2`; the cinder sword) in the selected hotbar slot disables the offhand: `Inventory.OffhandUsable` is the one rule, read by the right-click fallback (`RightClickAction.TryUseSelected`, a forced offhand use included, and `World.Actions.TryPlaceSelectedBlockAt`), `ThrowAction.OffhandThrows`, `LanternManager.EmitsFrom` (no offhand light), `LocalPlayer` (the offhand drawn empty) and the server's player list (`PlayerSessions` sends no offhand item), so singleplayer, a client and the server agree. The offhand keeps its item. `HudRenderer.DrawHotbar` marks every two-handed hotbar item with a gold `2H` in its top-left corner and, while one is selected, dims the offhand slot and lays the held item's faded sprite over it; `visual-examples/two-handed.json` (`VOXEL_TIME=1494` shows the torch going out). A bow or slingshot (`Item.Bow`) wears an **ammo counter**: `BowShot.AmmoCount` (the carried count of what `BowShot.AmmoIn` would fire, so the shot and the number share one rule) drawn cyan in its hotbar slot's top-right corner (`SlotMarkers` gives each slot text marker its own corner: two-handed mark bottom-left, stack count bottom-right, ammo top-right; `HudRenderer.DrawAmmoCounter`) and over its icon's bottom-right in the [E] panel's rows, red at 0; it is computed from the inventory a client already mirrors; `visual-examples/ammo-counter.json`. `PickupFeed` stacks "[icon] Name +gained (total)" rows bottom-right (same item merges, a row leaves `HudConfig.PickupFeedSeconds` after its last pickup; fed by local `DropPickup` and `World.Pickup.CreditItem`, so a multiplayer client sees none), and a collected drop's icon arcs from where it lay into its hotbar slot (`PickupFlyIcons`, owned by the pop, spawned by `DropPickup` for local pickups only, drawn by `HudRenderer.DrawFlyingPickups`; a client sees none since its drops arrive as snapshots). The [E] panel fades and slides up on open and fades on close (`InventoryView.Transition`, `PanelTransition`; `UIRenderer.SetOverlay` shifts the pass's projection and sets `uFade` in `ui-fragment.glsl`, and panel scissors add `OverlayOffset`). The player's active status effects show as a row of icons left of the hearts (`HudRenderer.DrawEffects`, see "Status effects"). A list's tooltip (the inventory rows and cells, the crafting list, the chest card) stands beside the panel, level with its row, outside both cards when there is room and else over the other card, never over the list itself (`TooltipBeside`, `TooltipLayout`); the hotbar's and the worn pieces' stay at the pointer. `ItemTooltip.Hover` builds the hover panel over the
[E] panel's rows and the hotbar as a `HoverTooltip` (its lines, their colors and the hovered item's rarity via
`Rarities.Of`), and the box wears that rarity's chrome (see "Rarity chrome"); holding Tab draws the player list (a
server session only). F2
saves the finished frame through `VisualCapture`; F1 toggles `GameplayInput`'s `hudVisible`, the gate the scenario
screenshot's `hideHud` drives. The chat commands are `/help`, `/tp x y z`, `/give <item> [count]`
(the last two needing rights), `/time day|night|<seconds>`, `/weather clear|overcast|rain|snow|storm [seconds]`, `/mist <0..1>|clear|auto`, `/firespread [on|off]` and `/locate tower|volcano|den|igloo|ent|grove|outpost|railway|oil|basalt_ruin|lost_garden`, for operators only on a server: it finds the
nearest battle tower from worldgen (`StructureLocator.TryFindTower`, within `TowerLocateRings` tower cells; a tower the `TowerManager` records as defeated is skipped)
or the nearest volcano (`StructureLocator.TryFindVolcano` over `VolcanoSites.TryFindNearest`, within `VolcanoLocateRings`
volcano cells; Dynamic worlds only, landing on the cone's rim past the caldera wall), the nearest spider den, or the
nearest basalt ruin in the hell layer the feet stand in, layer 0 from above hell (`StructureLocator.TryFindBasaltRuin`,
within `BasaltRuinLocateRings` ruin cells, landing inside its first room, `BasaltRuinLanding`) and answers
with a line whose coordinates are a link (`ChatLink`), whose click puts a `/tp` to the ground beside the structure into the
chat input without sending it (`ChatView.Suggest`; the `/tp` itself still needs rights); the death line is
`DeathMessages.For` over the blow `PlayerHealth` recorded, drained into the chat (`LocalPlayer.TakeDeathMessage`).
Every landed blow replaces the record (a source-less one with "died"), a dead pool records nothing more, and a respawn or
restore forgets it, so no death names an earlier attacker. `/kill` (`PlayerHealth.Kill`, `DamageSource.Command`) goes past
armor and draws one of `DeathMessages.CommandPhrases` as it lands, which the death screen and the chat then share.

**Interface sounds.** Every button sounds on both edges of the click: `ui_press` when the left mouse button goes down on one
and `ui_release` when it comes up (`Audio/ButtonClickSounds`, driven by `InputEvents.OnMouseDown`/`OnMouseUp` through
`PointerOnButton`, which asks whichever screen owns the mouse: the main menu, the settings page, the pause menu, the
death screen's RESPAWN, the waystone, forge, side-config and bait screens, and in the [E] panel its filter tabs, side
page tabs and the crafting list's arrows and way buttons; each screen answers through an `OverButton` built on its own hit test, so a new
button sounds as soon as its hit test knows it). A button that went down comes up wherever the pointer went, and a
release on a button sounds even when the press began beside it, since buttons act on the release. `ui_release` is
`ui_press` rendered backwards and the panel's `ui_close` is `ui_open` backwards (sfxer's `master.reverse`, see
`tools/sfx-patches/README.md`), so neither is authored. `ui_click` is left for an item moving between slots. A screen
with no hit test of its own yet (the quest book, the map, the circle screen) is silent. Interface sounds
(the buttons, the panel, a craft, a slot move; `SfxManager.PlayUi`) play on the mixer's dry bus, so they stay clear
while the head is under water and every world sound is muffled (see "World sounds" in `multiplayer.md`).

**Name tags.** Every other player's name floats over their head (`NameTagRenderer`, `RemotePlayer.Name`), hidden by
terrain and by their death. It keeps its size on screen past `PlayerConfig.NameTagFullSizeBlocks` and fades out toward
`NameTagRangeBlocks`; the scripted `standin` wears one too.

**Map and minimap (U-10).** A minimap sits under the top-right corner whenever the HUD draws (F1 hides it), north-up
around the player with the player's arrow turning, square or round (`GameSettings.MinimapRound`, saved with the settings,
toggled on the map screen); M opens the **map screen** over the whole canvas (`App/MapInput`, owned by `GameplayInput`
like the quest book, from a clean play state; M, E or Escape close it, and the death screen, the pause menu and a world
switch put it down): a drag pans, the wheel zooms about the pointer (`MapScreenView`, GL-free: it follows the player
until panned, every open starts on the player again, and CENTER goes back to that at `MapConfig.DefaultZoom`), the MINIMAP button flips the shape, WAYPOINTS opens the player's
waypoints and a double click makes one (below), a creative
player's right-click teleports it to the block column under the pointer at the height it is at and closes the map (`MapInput.TeleportTo`,
`Player/MapTeleport`, over the `/tp` path: held until the chunks there are in, lifted out of rock by `PlayerArrival`; a client asks with
the `MapTeleport` intent; in survival a right-click does nothing, and the hint line names it only in creative), and the
name of a waystone under the pointer shows, and so do the pointer's block coordinates, but only in creative or with a compass on the hotbar. The data is GL-free in `src/Map/`:
- **Tiles.** `MapTracker` (one per client world, built by `WorldRenderer` on the first HUD frame, so a server never
  scans) keeps a `MapTile` (16x16 packed sRGB texels, alpha 0 unexplored, plus each column's height) per (layer, chunk
  column) and rescans the due ones nearest first, `MapConfig.TilesPerSecond` a second, `TilesPerFrame` a frame and `ScanBudgetMs` of a frame at most. A column comes due when a chunk in it
  takes a mesh (`ChunkManager.ChunkMeshed`, raised by `ChunkMeshScheduler.ApplyMesh`): every block edit ends in a
  remesh, so placing, mining, blasts, fluids and a server's mirrored cells reach the map with no edit-path hook. A chunk deeper than
  the lowest one the tile looked into (`MapTile.LowestChunk`) cannot show, so its remesh costs no rescan. Entering
  a new chunk column or switching layers queues every column within `ScanRadiusChunks` that has no tile yet. A scan that
  found nothing (its chunks unloaded) never replaces a tile, so the surface and sky tiles are the session's explored map
  (capped at `MaxTiles`, farthest dropped); a cave slice's tiles are dropped on leaving it. A singleplayer world saves
  them in `map.bin` (see "The explored map" in `launch-and-saves.md`); a multiplayer client keeps its own per server and
  world on this machine (`ClientMapCache`). The quest book and the map screen both carry a GROUP button that opens the
  same group card (see "Groups" in `multiplayer.md`): a group shares quest progress and marked towers.
- **Layers.** `MapLayer.For`: in hell (at or below `HellTopY`) always a cave slice; up among the sky islands a **sky
  tier** (`MapLayer.SkyAt`): from a top down to the cloud slab, the tops `FirstStoreyTopY` (520) and then every
  `MapConfig.SkyTierStep` (120) up to `SkyIslandTopY`, the eye taking the lowest tier whose top lies at least
  `SkyTierHeadroom` (40) over its cell, so on a low island the map shows that island and what lies under it, not one
  hundreds of blocks overhead, and up high it shows the high islands; each tier keeps its own explored tiles (a tier
  change is a slice move, so it follows at once); elsewhere a roof over the head (`MapTracker.IsRoofed`: an occluding block
  within `RoofProbeCells` (64, more than the underground jungle's halls are high) above the eye, so leaves and glass never count) means a cave slice and open ground the surface
  (from under the sky's cloud sea, over the highest summit; the scanner looks through the block clouds). A slice's top is a little above the head,
  snapped up to `CaveSliceStep`. `MapLayerSelector` holds a kind change for `LayerSwitchSeconds`, so a doorway or cave
  mouth never flickers.
- **The layer change.** On the minimap a new layer (any kind, slice or sky tier, either way) grows over the old one as a
  bright-rimmed circle from the player to past the rim or the square's corners (`Map/MapReveal`, stepped by
  `MapTracker.Update`; `MapConfig.Reveal*`, eased by `MathUtils.SmoothStep`, `MapLayout.RevealRadius`). It is a stack of
  pictures, the oldest whole and each newer one growing over it: a change midway adds one more from the center while those
  under it grow on, and a circle that fills the map drops all under it. A picture stays shut until the columns within
  `RevealReadyChunks` have tiles (`RevealMaxWaitSeconds` at most); one that never opened gives way to the newer layer. Each
  picture is opaque, so an unscanned tile shows as unexplored and never as the old layer. The mob pins follow the layer
  whose circle opened last (`MapReveal.ShownLayer`). The first layer of a world, a teleport farther than `RevealCutBlocks`
  and a map step longer than `RevealCutSeconds` (the HUD was hidden) switch at once, and so does the [M] screen, which
  ends a change under way. `visual-examples/minimap-layers.json` (`VOXEL_TIME=147`).
- **Colors.** `MapColumnScanner` walks each column down to the first solid or fluid cell (plants and other clear blocks
  are seen through; snow is a `MapCellKind.Cover`, painted at any depth on the ground and on treetops alike, and so is a plant with a `farTop` (the wheat fields); all-air and unloaded chunks are skipped whole), painting `MapColors`: the alpha-weighted mean of the
  block's top tile (`TextureAtlas.TileMeanLinear`), times the column's biome tint for a tinted top as the mesh does.
  Fluid darkens with its depth, a cave floor with its depth under the slice top, a slice starting in rock is
  `RockColor`, and every texel is lit or shaded by its height against its northern neighbor (the relief).
- **Pins.** `MapPins` collects the local player, every `RemotePlayer`, every live mob (hostile or neutral by its kind's
  `attitude`, see "Entities" in `entities.md`; a tamed animal has an icon, `MapPinKind.Tamed`, and none while ridden), every discovered waystone (`Inventory.Waystones`), every place
  marked with a map (`Inventory.MarksOf`, below; `MapPinKind.Marked`, its kind's icon and label)
  and every dungeon discovered (`Inventory.DungeonMarks`, below),
  the places rebuilt only when one of their lists' `Version` moves (each a `Core/VersionedSet`); on a cave slice only the
  mobs in its height band (`MapPins.ShowsMobAt`). On the minimap a far player, place or own tamed animal is held to the rim
  (`MapPin.HoldsToRim`, `MapLayout.ClampToRim`) and any other far mob left out. The map screen holds the same pins to its
  edge while the view does not show them (`MapLayout.HeldOnScreen`: on the line from the screen's center to where they lie,
  clear of the buttons), and they name themselves under the pointer there too. A pin under the pointer also tells how many blocks away it lies over
  the ground (`MapLayout.HoverText`; a player's pin tells the distance alone, since their name already stands). Another player's name stands under their arrow on both maps, a little smaller than the other small text (`MapConfig.PinNameScale`; `MapLayout.PinName`: slid
  sideways to stay inside the map, over the arrow at its bottom edge). An icon pin (`MapPin.IsIcon`) is drawn upright with its icon and shows
  its label and distance under the [M] map's pointer; a marked place's or dungeon's icon is its kind's (`MapPin.Icon`),
  and `MapPin.Sprite` names the file every icon pin draws with (`assets/textures/ui/map/<sprite>.png`, loaded by
  `MapIconTextures` the first time one draws, `UIRenderer.MapIcons`).
- **Waypoints.** The player's own marks (`src/Map/Waypoints/`, GL-free): a `Waypoint` is a name (cleaned and cut like a
  waystone's, `WaystoneNames.TrySanitize`), a color of the eight in `WaypointPalette` and a block. `LocalPlayer.Waypoints`, a
  `WaypointBook`, holds up to `WaypointConfig.MaxCount`, and its `Version` rebuilds the pins (`MapPinKind.Waypoint`, the
  gray `waypoint.png` pin tinted with the color, held to the rim like a place) and asks for a save. They live on this
  machine only (see "Waypoints" in `launch-and-saves.md`): a server hears of one only when it is shared. A double click on
  the bare [M] map (`UI/Widgets/DoubleClick`: two releases without a pan, close in time and place) opens the popup for the
  block under it, at the height the map shows there, else at the player's own: a name, eight swatches, CREATE (Enter) and
  CANCEL (Escape). The WAYPOINTS button opens the list: the searched list panel the waystones use (`SearchListLayout`,
  `SearchListState`, `SearchListRenderer`), nearest first; a click on a row centers the map on it, and its icon buttons
  share it, open the popup on it (the pencil) or delete it (the red X, which wants a second click). While either is up the
  map neither pans, zooms nor teleports, and Escape steps back one page at a time. `UI/Waypoints/` is the GL-free half,
  `WaypointRenderer` draws it and `App/Navigation/WaypointInput` (built by `MapInput`) drives it.
  `WaypointBookTests`, `WaypointViewTests`, `visual-examples/waypoints.json`.
- **The compass's icons** (`src/Map/Markers/`, GL-free). `CompassKinds` sorts the map's pins into kinds, one per icon: the
  world spawn, waystones, each kind of marked place and mapped dungeon (a pyramid marked and one come near are one kind), waypoints,
  the last death, the player's own tamed animals and the other players; a wild mob is none, and a quest has no place to
  point at. `CompassMarkers.Pick` keeps the nearest of each kind over the ground, whatever its depth, and every other
  player, leaves out the kinds the player hid and what lies within a block, and `TopStripRenderer.DrawCompass` draws them
  in a row under the cardinals with the map's own icons (`MapIconTextures.DrawMarker`), a player's arrow turned the way they
  face. A right-click with the compass in the main hand while crouching (Ctrl) opens its **panel** from anywhere
  (`App/Navigation/CompassPanelInput`, `UI/CompassPanel/`, `CompassPanelRenderer`): a row per kind with its icon, name and
  switch, a click anywhere on the row flips it, and E, Escape or a click beside it closes it. The choice is the player's
  own: `GameSettings.HiddenCompassKinds`, by key, saved with the settings, never sent to a server; the map keeps showing
  what the compass hides. A new dungeon with a `mapIcon` gets its row by itself.
  `visual-examples/waypoints.json`.
- **The clock's faces.** The item's sheet follows the world's time (`ItemAnimationMode.Clock`, `UI/Hud/ClockFace`): an hour
  and a minute hand in quarter hours, or a sun and moon disc that turns with the sun's own orbit, so its horizon passes the
  pointer at sunrise and sunset. A right-click with it in the main hand while crouching (Ctrl) switches them
  (`App/Navigation/ClockInput`). Like the compass's icons the choice is the player's own (`GameSettings.ClockShowsDisc`),
  never sent to a server: a clock in another player's hand shows the right time on the face the viewer picked. Drops show
  the sheet's first frame. The sheets come.
- **A shared waypoint** is a chat line that carries it (`ChatMessage.Waypoint`; see "Chat" in `multiplayer.md`), drawn as a
  card under "NAME shared a waypoint": its color, name and coordinates and "Click to add". With the chat open, a click on
  the card adds it to the player's own (`WaypointInput.Take`), and a chat line says it was added, was known already (one of
  theirs marks that very block) or found no room.
- **The death waypoint.** Dying leaves a red skull (`MapPinKind.Death`, `death.png`) where the player died, named "Death,
  day N HH:MM" by the world's clock; there is one, so the next death moves it (`WaypointBook.MarkDeath`). `LocalPlayer`
  leaves it when a singleplayer player dies, and `ClientSession` when the server's word turns a client's player dead. It can
  be deleted like any other but not renamed, recolored or shared, so its row has only the X.
- **Dungeon marks.** A dungeon kind whose file names a `mapIcon` (and `mapLabel`), the places to be conquered (the goblin
  hideout, with its sleepers), is marked on a player's map once they come within `DungeonDiscoverRadiusBlocks`
  (horizontally) of any of its cells (`Simulation/Dungeons/DungeonDiscovery`, every `DungeonDiscoverSeconds` from
  `MobDirector` on authoritative worlds: the local inventory, or each `ServerPlayer`'s, flagging `InventoryChanged`), at
  the column of its way in (`DungeonSite.WayIn`: the shaft, or the entry tunnel's mouth). A desert pyramid is marked the
  same way (`DungeonDiscovery.PyramidMark`, its `pyramid` icon and "Desert pyramid" label from `MapPins`) at its
  entrance's mouth (`PyramidSite.EntranceMouth`), found through `PyramidPlacement.SitesNear`. A Lost Garden is
  too (`DungeonDiscovery.GardenMark`, icon `lost_garden`, label "Lost Garden"), before its mouth (`GardenSite.Mouth`), but
  only for a player within `GardenConfig.DiscoverHeightBlocks` of its ground, not one on the land below. A jungle shrine is
  marked (`DungeonDiscovery.ShrineMark`, icon `jungle_shrine`, label "Jungle shrine") before its front stairs, whether its player
  came by the surface or by its lower building. The marks are the player's
  `DungeonMarks` (kind name and column, discovery order), saved in `player.json` (`InventoryData.DungeonMarks`) and carried
  in the inventory snapshot (protocol 135). A group on a server shares them like the tower marks (`PlayerGroups.SyncDungeons`,
  see "Groups" in `multiplayer.md`); they are never forgotten. `DungeonDiscoveryTests`;
  `visual-examples/goblin-hideout.json` films the hideout's pin on the [M] map.
- **Tower, volcano, pyramid, lost garden and den maps.** All are `use.action: "mark_place"` items (`PlaceMapItem`) whose `use.place` names
  the kind of place they mark (`Simulation/Maps/MapPlace`, its names, labels, icons and texts in `MapPlaces`):
  `tower_map` (`"tower"`, found in surface ruin chests, `loot/ruin_surface.json`) `volcano_map` (`"volcano"`, found
  only in underground chests, see below) and `pyramid_map` (`"pyramid"`, dropped now and then by a mummy killed outside
  every pyramid: `loot/mummy.json`'s `outsidePyramid` pool), and `lost_garden_map` (`"lost_garden"`, in sky citadel and sky ruin chests,
  rarely dropped by galeraptors and cloud golems) and `den_map` (`"den"`, a small chance in every underground chest, see below). A right-click reads the map: the nearest place of its kind the player has not
  marked (for a tower, nor conquered; for a pyramid or a garden, nor come near, since a `DungeonMarks` pin already shows it) is searched the way `/locate` searches (`PlaceMarking.TryFindNearest` over
  `StructureLocator.TryFindTower` / `TryFindVolcano` / `TryFindPyramid` / `TryFindGarden` / `TryFindDen` within their locate rings, the skip filter a main-thread snapshot
  of the player's marks and the conquered towers, `PlaceMarking.SkipFor`), so each map reveals the next one out. A cold
  volcano search builds site verdicts for 20 to 200 ms (measured on six seeds from three spots), so every read runs in the
  background (`World.Searches`, a `WorldGen/Structures/StructureSearches` polled once a frame and waited for at teardown):
  `Simulation/Maps/MapReadings` toasts "Reading the map...", and when the search is done marks the place and spends one
  map from the pools (creative none; a map dropped meanwhile marks nothing), or toasts the refusal and keeps it (none in
  range; for a volcano, a pyramid or a garden in a world that raises none, which is every non-Dynamic world
  (`MapPlaces.ExistsInWorld`), "This world has no volcanoes to find"). One read per player at a time, and one per press (`Item.UseEndsHold`). A tower's mark is its center, a
  volcano's is its axis, the way down into its dungeon (the `/locate volcano` location's column), and a
  pyramid's the mouth of its entrance tunnel (`PyramidSite.EntranceMouth`), with the discovered pyramid's icon and label; a garden's likewise the column before its
  mouth, and a den's its heart chest.
  The marks are the player's `TowerMarks`, `VolcanoMarks`, `PyramidMarks`, `GardenMarks` and `DenMarks` (`PlaceMarks`, `Inventory.MarksOf`, marking order), saved in `player.json`
  (`InventoryData`, a list of [x, z] pairs each; a save from before a kind of map has none) and carried in the
  inventory snapshot (protocol 56, 149, 188, 189, 250). Only a world with the seed reads: a server reads for the sending player,
  resends its inventory and sends the toasts as `NetMessage.Toast` (`ServerPlayer.Toasts`, `PlayerSessions.SendToasts`);
  a client claims the click, spends nothing itself and shows what the server sends. A tower's fall
  (`TowerManager.BossDefeated`) takes its mark off every player's map (`MapReadings`: the local inventory and each
  connected `ServerPlayer`), and a joining server player drops the marks of towers conquered while away
  (`PlaceMarking.ForgetConquered`); a volcano's mark stays, since its boss can be summoned again with another ember
  heart, and so does a pyramid's. The volcano map's chests, with the chance a chest holds at least one: cave outposts and collapsed mineshafts
  (`outpost`, 12%), buried vaults and sealed stashes of every cave tier (`ruin_underground` and its six variants, 15%),
  goblin hideout chests (`ruin_hideout`, 20%; the surface table it nests holds none), spider den hearts
  (`spider_den`, 25%), catacomb crypts (`ruin_catacomb`, about 24%), deep forge hall chests (`ruin_forge_hall`, about
  28%) and the vaults over them (hideout stash about 36%, reliquary about 24%, forge vault about 48%); never a surface,
  sky, hell or tower chest. The den map's chance (8%) is set once, in the shared table `loot/den_map.json`, which the everyday
  table of every kind of underground chest nests: `ruin_underground` (so its six cave variants, the catacombs' `ruin_catacomb`
  and `catacomb_reliquary` and the forge halls' `ruin_forge_hall` and `forge_vault`), `outpost` (outposts, mineshafts and railway
  stations), `ruin_hideout` (and `hideout_stash`), `volcano_supplies` (every volcanic chest), `pyramid_supplies` (every pyramid
  chest) and `ruin_barrow` (the sunken burial chamber). A table that rolls one of these twice has twice the chance. The den's own
  chest has none, since the map would mark the den it lies in. `PlaceMarkingTests`,
  `MapServerTests`;
  `visual-examples/tower-map.json` (`VOXEL_TIME=147`), `visual-examples/volcano-map.json`, `visual-examples/pyramid-map.json`, `visual-examples/mob-odds.json` (the den map).
The GL side is `MapRenderer` (built by `UIRenderer`, drawn from `UiPasses.RenderUI`: the minimap after the top strip,
the map screen over the panels and under the pause menu) and its `MapRegionTextures`: one single-slice RGBA8 array
texture per 8x8 chunk-column region of a layer's picture (a view of a slice of a 64-slice block made at load, since creating
a texture in flight stalled the driver), filled from the tracker's tiles on first draw and patched per rescanned tile with
`TexSubImage3D`; a picture the layer change has covered, or a world change, hands them back. The minimap makes them
`RevealAheadBlocks` past its edge, since a picture left behind gains no more (a left cave slice's tiles are gone), and draws
every picture around the same player position, so they never shift against each other. The round shape and the layer
change's circles clip with the ui shader's `uClipCircle`. The icons are `assets/textures/ui/map/` (`pin_arrow.png` tinted per kind, `waystone.png`,
`tower.png`, a marked tower, `den.png`, a marked spider den, and `tamed.png`). `visual-examples/minimap.json` and `map-snow-pets.json` (`VOXEL_TIME=147`).

Standing in water switches the player to **swimming** (`Camera.IsInWater`, recomputed every frame by `PlayerPhysics.UpdateWaterState` from the real fluid surface heights under the body): movement follows the **swim heading** (`Player/Swimming/SwimStroke`, GL-free, tuning in `SwimConfig`). `SwimStroke.Heading` sums the held keys: with the eye under water (`WaterPhase.Swim`) forward and back follow the look in 3D, so looking straight down and pressing W swims straight down; at the surface they stay level unless the look points down past `SurfaceDivePitchDegrees` (a steep look dives); strafing is always level, and Space and Ctrl add straight up and down. Without sprint the body **paddles** toward the heading at `PaddleSpeed` (picking up at `PaddleAccelRate`, `BackFactor` backing up), slow but never stuck. A stroke is due every `StrokeSeconds` while a heading is held (ready at once on entering the water); it always starts the arm stroke (`Camera.SwimStrokeCount`, which is how the body starts its stroke animation on the same frame; see "Animation juice"), and with **sprint held** it is a **boost**: `SwimStroke.Tick` has the stamina pay `CombatConfig.SwimBoostCost` (refused, a plain paddle stroke, when the pool is short or exhausted; free in creative) and `SwimStroke.Kick` *adds* `BoostSpeed` along the heading to the speed the body already has (`Camera.SwimBoostCount`), capped at `MaxSpeed` unless it was already faster, so momentum carries from one boost into the next. Above the paddle the water eases the speed back toward it at `GlideDrag` (`SwimStroke.EaseRate`), a smooth glide that never stops dead in a tick. Vertically, a heading under water (or any heading down) eases toward its own vertical paddle the same way (a swimmer that never dived still floats up unless it heads down), a heading down past `DiveHeadingShare` dives, and otherwise the body glides toward the float or a diver's slow `SinkSpeed` as below. No input means no stroke; with the eye under water, not in lava, each stroke also lets out a burst of `SwimStrokeBubble*` bubbles just in front of the head through `BubbleParticleSystem.TrackSwimStrokes`, run by `AmbientEffects.UpdateBubbles` in singleplayer and on a client, never on a server). Like all player movement the swim exists once, in the moving side's physics (singleplayer, a client's own player); the server only judges the reported states, and a boost stays under its rise cap and slowed-move pace. Other players see the swim from the mirrored motion: a remote swimmer strokes on its 3D speed, so one diving straight down strokes too. `visual-examples/swim-look.json` (`VOXEL_TIME=147`, goggles on: the paddle, a straight-down dive, a boost and its glide, a climb along the look and the float at the surface). In shallow water (ground within `ShallowSwimDepth` under the feet) holding Space swims straight up at once at `SwimUpSpeed`, with no stroke wait, until the body floats at the surface (there Space does nothing, so a held Space never hops along the top). While Space is held there, WASD also paddles steadily (no stroke), so pushing into a ledge climbs out through `SwimExitBoost` at once. Swimming into a bank while holding Space adds `SwimExitBoost` so the player can climb out without a ramp. Flight ignores water entirely, and a player standing on the bottom of a shallow puddle still jumps normally. Flowing water also pushes the player and floating item drops along its flow direction (`ChunkManager.GetFluidFlowGlobal`, Minecraft's `FlowingFluid.getFlow`: a horizontal vector summed from how much lower each neighboring cell's surface sits, zero in a still pool). `Camera.IsEyeInWater` is the separate eye-only test and is the source of truth for the underwater tint.

**Lily pads** (`swimBreaks` in the block JSON, `Player/Swimming/LilyPads`, tuning in `LilyPadConfig`): a pad is a thin floor on the water. It is solid by its hitbox (`collidesByHitbox`), so a walker steps onto it from the bank (the auto-step) and stands on it without sinking, and mobs perch on it through `BoxSweep`; a body whose feet are `SwimThroughDepth` under the pad's bottom face (a swimmer in the water below) passes through it (`BodyCollision.BodyCollides` skips it, `LilyPads.SwimsThrough`). A swimmer **breaks** every pad its body box overlaps (`LilyPads.CellsToBreak`, through the ordinary `BlockEditor.RemoveBlock` path, so debris, hooks and the cell broadcast all run) with one exception, the single rule between climbing and breaking: a swimmer that is **rising** (gaining `RiseEpsilon` or more between two states) **without sprint** is surfacing gently and spares the pad, and when that rise is stopped by the pad around the body and Space is held, `PlayerPhysics` pulls the body up onto the pad's top (`LilyPads.ClimbOnto`); swimming level or down into a pad, or surfacing with sprint, breaks it. A body standing on top never breaks it (not swimming; its feet are at the pad's top), but one that **falls** on it at `PlungeMinSpeed` or more (about three blocks; a jump stays on top) goes through: `PlayerPhysics` puts it in the water just under the pad with its speed kept (`LilyPads.Plunge`), and the same rule breaks the pads anywhere on that state's way down. The pad never bills a fall (`softLanding`), so a server state caught right above one is free too; a body half over the bank, or a pad with no water under it, lands as usual. The break runs only where the world is authoritative: singleplayer from `LocalPlayer.UpdateHealth`, the server from each accepted `PlayerState` (`PlayerSessions.BreakSwumPads`, judging the reported move, the swimming test of `PlayerBodyProbe.InWater` and the `Sprinting` flag) through `World.Actions.BreakSwumPads`; a client only sees the cell edit. `GameServerTests.ASwimmerBreaksALilyPadItSwimsIntoOnTheServerAndEveryClientSeesIt`; `visual-examples/lily-pads.json` (`VOXEL_TIME=147`: a pond built in the air by `setblock`, seen from above, the player on a pad, then swimming through the patch).

**Water depth states.** Beside `IsInWater` (which keeps its meaning) the camera reports how deep the
body stands: `Camera.ImmersionShare`, the share of `PlayerPhysics.PlayerHeight` under the highest fluid
surface over the cells the body overlaps (gathered in the same `UpdateWaterState` pass), and
`Camera.WaterPhase` from it and the head's eye (`WaterImmersion.PhaseOf`, GL-free): `Dry`, `Wade` (under
`WaterFloatShare` of the body, e.g. a one-block source pool whose surface sits 8/9 up), `Float` (half or
more under with the eye above the surface) and `Swim` (the eye under). The phase drives the movement (`PlayerPhysics.Update`, `WaterFloatTests`): `Wade` *walks*
(ground acceleration, gravity, auto-step and the land jump) at `WadeSpeedFactor` of the walk, still
carried by a flow, so the swim above applies only from `Float` up. A swimmer is latched onto the
swim physics until it lands on ground, so a stroke that bobs it out above the float band is caught on
the way back down instead of falling through the surface. In the water the vertical speed no longer
glides toward `SinkSpeed` for everyone: it eases at `FloatSettleRate` toward
`WaterImmersion.BuoyancySpeed` (`FloatBuoyancy` times the height error, capped by the sink and rise
speeds), which holds a floating body where `WaterFloatRestShare` (about 70 %) of it is under with the
eye just out, and floats a body that went under without diving (a fall in) back up. A heading down
(Ctrl, or the look) *dives*: once it stops, the diver keeps the slow glide toward `SinkSpeed` until its eye
surfaces again, while at the surface Space without sprint only holds the float (a boost up hops it). The server needs nothing new: a body resting at the float is
`PlayerBodyProbe.InWater`, so the hover rule never trips (`MovementRulesTests` feeds it the client's own
simulated float and boost hop).

**Climbing.** (Ropes and every vine, `cliff_vine`, `jungle_vine`, `sky_vine`, `hell_vine`, `hanging_moss`, carry `climbable`.) A body whose box overlaps the middle of a `climbable` cell (`PlayerBodyProbe.OnClimbable`: the strand,
`PlayerConfig.ClimbGrabHalfWidth` either side of the cell's center) and is off the ground, or holds Space, is held by it:
`PlayerPhysics` drops gravity, Space climbs and crouch descends at `PlayerConfig.ClimbSpeed`, neither hangs still, and the
air jump is ready again (`PlayerPhysics.IsClimbing`, `Camera.IsClimbing`). Walking off the strand lets go. Holding sprint on a rope (`PlayerPhysics.ClimbVelocity`, the one rule singleplayer, a client's prediction and the server's accepted states share): a descent becomes the slide at `PlayerConfig.RopeSlideSpeed`, an ascent the faster climb at `ClimbSprintSpeed`, which drains stamina like a sprint (`ClimbSprintDrainFactor` times `CombatConfig.SprintDrainPerSecond`) and falls back to `ClimbSpeed` once the pool is empty or exhausted. The slide bills no fall damage because the rope holds the fall (below); a body leaving the rope's end falls from there like any other. Other players see the same slide, since a remote climb animates from the mirrored body's motion. Both fall
trackers forget the fall a rope catches, like a cobweb's (`PlayerBodyProbe.HoldsFall`, read by `LocalPlayer` and the
server's `ServerPlayer.ObserveAcceptedState`). The model raises its arms up the rope hand over hand
(`PlayerModel.Update`'s `climbing`, `ArmOverlays`; DevStudio mode `climb`). The player flags byte is full, so a remote
player's climb is derived on each client from the mirrored cells: an airborne remote body in a strand climbs
(`RemotePlayer.Update(dt, chunks)`). `RopeTests`.

**Ledge climbing (grippy gloves).** Worn gear with the `ledge_climb` ability (`grippy_gloves`, gloves, crafted at a workbench from leather gloves, slimeballs and spider silk or yarn) lets an airborne body holding Space catch the top of a wall in front of it and pull itself up. The rules are GL-free in `Player/Ledge/` (tuning in `LedgeConfig`); `PlayerPhysics.StepLedge` is the thin hook, run each frame before the jump and gravity code, and `Camera.Ledge` (a `LedgeClimb`) is the state. *Grab* (`LedgeRules.TryGrab`): the look's heading snapped to the nearest axis is the wall normal (the look must be within `GrabFacingDegrees` of it); a top edge (solid under it, room for the hands over it, `HandClearance`) must lie in front of the body face within `GrabReachForward` (0.8, searched outward a `GripDepth` at a time so the nearest wall is judged by its own edge), with the eye from `GrabReachBelow` under to `GrabReachAbove` over the hang height (`HangEyeAboveTop` over the top), so a standing jump catches a 3-high wall and never a 4-high one; a rising body whose jump would carry its feet over the top by itself is jumping onto it, not grabbing. The body settles to the hang (`LedgeGrip.HangEye`, pressed flush to the wall) over a few frames (`SettleRate`). *Hang*: Space alone holds the body still and drains `HangDrainPerSecond`. *Climb*: Space+W moves the body along one fixed path (`LedgeGrip.EyeAt(progress)`: straight up until the feet clear the top, then `OverDistance` over it), `ClimbSpeed` blocks a second, draining `ClimbDrainPerSecond`; reaching the end lands the body standing on the top (grounded), and a Space still held does not jump until let go (`_jumpAwaitsRelease`). W climbs whichever way the look turns once caught. Letting W go slides back along the same path at `SlideBackSpeed` to the hang, free. A step that would put the body into a block is not taken; a grip whose path has no room for the standing body (`LedgeRules.CanClimb`, real collision boxes) can hang but not climb, and is judged again while W is held, so room made meanwhile (a block broken, a trapdoor opened) is climbed without letting go. Something on the top that stops the move over the edge short (a stair's riser) ends the climb there if the body is over the edge by `MinOverDistance` and rests on the top (`LedgeRules.StandsAt`). *Letting go*: Space released, the stamina pool empty or exhausted (`LedgeClimb.CanGrip`; no regrab until exhaustion is over), the edge gone (`LedgeRules.StillHolds`, so a broken block drops the body), the gloves off, death, a shove that moved the body off the hold (a falling block, a door: `LedgeClimb.Update` sees the eye is not where the hold left it), flight, water, a dodge or a rope/vine (all of which win) end the hold and the body falls as usual. Creative is free. The grab plays the equip sound at `GrabVolume` (`LocalPlayer`; the others hear it through `ClientMirror`). Both fall trackers end the fall at a catch (`LocalPlayer`'s `caught`, `ServerPlayer.ObserveAcceptedState` through `LedgeRules.HangsBody`, the hang height only), and the cloud boots' air jump never fires on a frame that grabs (the grab wins) nor refills while hanging. *Hands*: on the ledge no click acts, a fresh one included: `GameplayInput.LetHandsGoToLedge` cancels mining, every charge (use, bow, throw, heavy blow, axe split, fishing cast) and the guard at the grab, and `Player/Ledge/LedgeHands` (GL-free) keeps both buttons dead while on the ledge and, for a button down on the ledge or on the frame the hold ends, until it is released, and the server refuses the intents that need a hand (see "The movement rubberband" in `multiplayer.md`). *Look*: `PlayerModel.SetLedge(progress)` drives `Posing/LedgePose` (hands on the edge, legs hanging, a knee stepping up during the rise, the torso leaning over), facing the held wall (`LedgeGrip.WallYaw`) whatever the look does, in first person, F5 and on remote players alike; the held items are hidden on the ledge (`LedgePose.HidesHeld`). DevStudio mode `ledge`. `LedgeClimbTests`, `LedgeMovementRulesTests`, `GameServerTests.AGlovedClimberHangsAndClimbsUncorrectedAndTheWatcherSeesTheClimb`; `visual-examples/ledge-climb.json` (`VOXEL_TIME=147`).

**Scenes (cutscenes).** `World.Stage` (`Simulation/Scenes/SceneStage`, authoritative side) takes players to watch a row of camera
shots: `Play(shots, targets, takes)` returns a `Scene` whose clock its starter reads to time what happens in it, or null when
nobody watches. A viewer is `IMobTarget.InScene`: no damage, hit, shove or notice, and a server takes only a letting go or
`SceneSkip` from them. The clock alone ends it; a skip (escape, or jump held), a death or a leaving ends it for that player. Each
viewer's `SceneCamera` shows the shots (`Camera.Scene.Show`): it cuts through black to the first, on to the next at once and
back, a shot's eye moving `From` to `To` and its look `LookAt` to `LookTo`. The body stays where it is. On a server the shots go
to the viewer alone (`NetMessage.Scene`, see `multiplayer.md`). Nothing is saved: the starter decides what an unfinished one
comes to. A camera spot is tested with `CameraSight.Sees` (open loaded air and a clear line to a point, one kind of glass
seen through). The Lost Garden's floors (`GardenScenes`), the battle tower's end (`TowerDomeFalls`) and the pharaoh's rise
(`PharaohFight`, which also reads `Scene.Viewers` to wait for the last one) use it. `World.Carrier` (`Simulation/PlayerCarrier`) puts a player somewhere else for the
game's own reasons: out of the cart, off the mount, the hook and the glider first, no fall to pay for, turned to a point; a
connected one's client is told by a `PlayerCorrection` with a yaw. `SceneStageTests`.

**Dungeon strip.** While the player is inside a dungeon a small panel slides in at the top left, under the FPS line: the dungeon's emblem and name, and under it one line with the place ("Floor 2/5"), its pieces, keys, the lock on the way on and the boss's face.
- *What it says* is one `DungeonReadout` (`Simulation/Dungeons/Readouts/`): theme, place, two `DungeonRow`s (a `DungeonPiece`, done of total), `DungeonDoor`, `DungeonBoss`, keys. One `IDungeonReader` per kind of dungeon fills it in, `DungeonReadouts` asks them in turn every `HudConfig.DungeonReadSeconds`; authoritative side only, a client is sent it (`NetMessage.DungeonReadout`, see `multiplayer.md`). A new dungeon is a reader, a `DungeonThemes` entry (or a room-set dungeon's `banner`) and an emblem.
- *Per dungeon.* Battle tower: the floor's skeletons as bones (one still in its pile counts as alive), the door up, the King on the roof; gone once the tower comes down. Desert pyramid: the level's mummies; in the crypt also the treasury's seal and the pharaoh. Lost Garden: the rooms as leaves, the keys, the symbol gate, the boss on the lowest floor. Volcano: the hall's garrison (a guard counts for the hall it was posted in, `CaveMob.Post`) and chests, the Magma Elemental once summoned. Buried dungeons: the floor counted from the top, its sleepers or egg sacs and its chests, once `SiteWarmup` has judged the sites there in the background. Spider den: egg sacs, the heart's chest, the broodmother. Lived-in igloo: its yeti. Ruins, outposts and citadels have nothing to clear and no strip.
- *No spoilers.* A reader tells only what the player could see: a mummy behind a false wall, in a sand trap or in the burial chamber is counted once it has risen. Somebody who comes back to a place that is done sees no strip; whoever finished it keeps it (with the boss slain) until they leave, which is what a reader's `last` argument is for.
- *How it looks.* `DungeonStrip` (GL-free) runs it: pieces crack one after another (`DungeonTally`), another place shows as it stands, a door, boss or key that changes jumps, and a Lost Garden key the player took flies to it before it is counted. `DungeonStripLayout` places everything in canvas units, clear of the boss bar at every GUI scale: more than `MaxIcons` pieces, or rows too wide together, become one icon and a count. `DungeonStripRenderer` draws it from `ui/dungeons/` (`tools/generate-dungeon-strip-art.py`; the sheets' rows are the `DungeonPiece` and `DungeonBossFace` values). `Effects/Dungeons/DungeonHud` feeds the local player's.
- It hides under a panel and under the `X` profiler. A scene (`SceneCamera`) hides the whole HUD, and `App/SceneInput` takes every key: Escape or half a second of jump leaves it.
- `DungeonReadoutCodecTests`, `visual-examples/dungeon-strips.json`.

**Grappling hook.** Gear worn in the grapple slot (`GearSlot.Grapple`, the last Equipment slot, `GearConfig.GrappleSlotIndex`; a slot only hooks fit) with an `equip.grapple` object (`reach`, `reelSpeed`: `GrappleParser` into `GearInfo.Grapple`, a `GrappleProfile`). The shipped one is `item/grappling_hook` (an iron-stage workbench craft under the King's Jaw from an `iron_hook`, forged from iron chain, and rope; quest `grappling_hook`). The rules are GL-free in `Player/Grapple/` (tuning in `GrappleConfig`): `Camera.Grapple` (a `GrappleHook`) is the state (`Idle`, `Flying`, `Attached`, `Returning`), stepped each frame by `GrappleMotion.Update` (owned by `PlayerPhysics`), whose `Swing` takes the frame of a hanging or reeled body through the thin `PlayerPhysics.StepGrapple`. *Throw*: a press of [R] with a hook worn (`Camera.GearGrapple`, none while dead or flying) and the cooldown over throws it from the hand (`GrappleRules.Hand`, a little under the eye) along the look at `FlightSpeed`; it bites the first cell `GrappleRules.Bites` (solid, and neither slowing nor sinking a body, so plants and water pass; mobs are only hit by a hook that strikes, see "Vine whip"), placed just inside the face (`FirstBite`, bisected), or winds back at `ReturnSpeed` from its reach. The hook is out only while [R] is held: releasing it calls a flying hook back and lets go of a holding one, at once (so does a panel, the chat or a menu that takes the keyboard from the body), and one that came back on its own needs a fresh press. *Swing* (`GrappleSwing.Step`, fixed `SubstepSeconds` steps, so the same at 30 and 240 FPS): gravity and momentum, WASD a gentle push (`SwingPushAcceleration`), light drag; the rope only stops the hand getting farther than its length from the anchor (slack is free fall, it never pushes), walls collide axis by axis and the rope's pull-back never moves the body into a block. The rope's length is the hand-to-hook distance at the bite. *Reel*: while the hook holds, holding Space winds the rope in, speeding up by `ReelAcceleration` to the item's `reelSpeed` and braking into its stop at `MinRopeBlocks` under the hook; while it winds the rope holds the body to the reel's speed along it, and the pull is momentum a body that lets go keeps. Holding crouch lets rope out at `ExtendSpeed` up to the reach; both keys at once keep the rope as it is. On the hook Space is only the reel (`PlayerPhysics` hides it from the jump, the air jump, the dodge, the glider, the ledge grab, a climbed rope and the swim, and `ModeToggles` from the creative double tap), and a Space still held when the hook lets go starts no ground jump, though it does catch a ledge in reach. *Letting go*: releasing [R] lets go with the whole velocity, in the air and with the reel winding plus a small `ReleaseHopSpeed` hop, and the air does not brake a body flying on faster than its walk until it lands (`GrappleSwing.Coast`); the hold also ends when the anchor stops biting (a broken block), when terrain cuts the straight hand-to-hook line for `BlockedReleaseSeconds` (no rope wrapping), on a teleport (every `TestTeleport`: `/tp`, waystone travel, arrival), mounting, opening a waystone, death (no hook worn) or flight; there is no bed to sleep in. Walking, swimming and climbing frames are only tethered (`GrappleSwing.Tether`), so water, ladders and ledges keep their own rules, and a body stuck in a block is left to the walk, which pushes it out; a hook that bites while the body hangs from a ledge takes it off the ledge. Both fall trackers end the fall while the hook holds (`LocalPlayer`'s `caught`, `ServerPlayer`), so a fall caught by the rope deals nothing and fall damage counts from where the player lets go. Both hands stay free. *Look*: `GrapplePass` draws the rope as ten textured segments (`models/item/grapple_rope.bbmodel`) hanging on a sag curve (`GrappleRope`, slack sags, a taut rope is straight) from the left fist to the hook model (`models/item/grappling_hook.bbmodel`), and `PlayerModel.SetGrapple` turns the left arm toward the hook (`Posing/ReachPose`, `BodyPartMatrices.GrappleReach`) in F5 and on remote players (not in first person, where the arm would fill the view); the throw plays the throw sound and the bite the anchor block's place sound. *Multiplayer* (protocol 158): `PlayerState` ends with the client's `GrappleLook` (`GrappleNetCodec`), which the server judges (`GrappleClaim.Judge`: a hook worn, the cooldown, an anchor that bites and lies within reach) and answers a refusal with `GrappleRefused`, on which the client lets go; each `PlayerList` entry ends with the accepted look, which `RemotePlayer` draws and dead-reckons in flight. `MovementRules` lets a body held by an accepted hook rise and hang without the rise cap or hover budget, and a release grants the fling's lift (`GrappleClaim.ReleaseLift`). A throw plays `grapple_throw`, a bite `grapple_bite` over the bitten block's own thunk, a shortening rope the `grapple_reel` loop and a taut one with a hanging body `rope_creak` now and then (`GrappleSounds`, for this side's hook and everyone's it shows). `GrappleTests`, `GrappleNetCodecTests`, `GearTests`, `GameServerTests.AHookedPlayerReelsUpAndHangsUncorrectedAndTheWatcherSeesTheHook`, `GameServerTests.AHookIsRefusedWithoutOneWornOutOfReachOrInAir`; `visual-examples/grappling-hook.json`.

**Vine whip.** A hook whose tip strikes (`item/vine_whip`, a Lost Garden boss's reward): the grappling hook's rules with its own data on `equip.grapple`, all optional beside `reach` and `reelSpeed`: `hookModel` and `ropeModel` (what `GrapplePass` throws, `GrappleProfile.DefaultHookModel`/`DefaultRopeModel` otherwise) and `strike` (`damage`, `effect`, `seconds`: a `HookStrike`). In flight a striking hook meets the first mob on its way (`GrappleRules.FirstMob`, a tip of `GrappleConfig.TipHalfExtent`; tamed and kept animals are passed by), counts it (`GrappleHook.StrikeCount`, `Struck`) and comes back with the throw's cooldown; it never holds on to a mob. `HookStrikes` deals the blow: in singleplayer the hook's own hit; a client sparks it and sends the `HookStrike` intent (eye and the line from the hand), and the server finds the mob on that line itself, with a slightly larger tip and no farther than the first cell the hook would bite, for a player that wears such a hook, one blow every `StrikeRestSeconds` (`GrappleClaim.TryStrike`). The damage goes through `MobStrikes.StrikeMob` and the effect through `StatusEffects.Apply`, so a boss takes both by its own rules. The others see the thrower's own hook and vine by the item id in the player list. `GrappleTests`, `GardenRewardServerTests`; `visual-examples/garden-rewards.json`.

**Glider.** Gear worn in the glider slot (`GearSlot.Glider`, the last Equipment slot, `GearConfig.GliderSlotIndex`; a slot only gliders and parachutes fit, so one goes with a hook, cloud boots and four trinkets) with an `equip.glide` object (`mode`, `speed`, `sink`, `diveSpeed`, `diveSink` in blocks a second, `model`: `GlideParser` into `GearInfo.Glide`, a `GlideProfile`; `Equipment.Glider` is the one worn). The shipped ones are `item/leaf_glider` and the `item/giant_banana_peel` (see "Parachute" below). Gliders were accessories before the slot: `Equipment.Restore` moves one saved in an accessory slot to the glider slot, and a second one stays in the pool unworn (`GearTests`). The rules are GL-free in `Player/Glide/` (tuning in `GlideConfig`): `Camera.Glide` (a `GlideWing`) is the state, `PlayerPhysics.StepGlide` the thin hook that takes the frame of a gliding body. *Open and fold*: a fresh press of Space in the air opens it, but with cloud boots only once their air jump is spent or cannot be paid; another press folds it. The ground, water, flight, a dodge, a climbable, a block that slows or holds the body, a ledge caught, a hook's rope taking the body, a mount, a teleport, a blow (`LocalPlayer.NotifyPlayerHurt`), death and taking it off or wearing another fold it too, and it rests `ReopenSeconds`. *Flight* (`GlideRules.Settled`): level it settles at `speed` and `sink`; the farther down the look, the faster it flies and (later) sinks, up to the dive pair at `DivePitchDegrees`; looking up slows it (`SlowSpeedShare`, `SlowSinkShare`). Speed comes quickly and goes slowly, so a dive's speed carries on; the heading turns after the look (`TurnRate`). It never climbs: a rise it is opened in ends there and the velocity never points up, so height is only ever spent. An opened glider brakes a fall (`SinkBrakeRate`). A slowing effect caps its speed at the slowed run the server allows, walls take the speed they stop, and a mob's shove still pushes. No fall hurts while it is open (both fall trackers' `caught`); one that ends under it counts from where it was folded. Both hands hold it (`Camera.HandsTaken`, which the ledge shares: no click acts, a use or guard under way is given up, `LedgeHands`), though [R] still throws a worn hook. *Look and sound*: `Posing/GlidePose` and `GliderPass` (see "Glider" in `animation.md`); the view widens in a dive and leans into a turn; it rustles open (`swoosh`) and shut (`hit_plant`), and `Audio/GlideWind` plays the wind past it. *Multiplayer* (protocol 192): `PlayerState` ends with whether it is open, sent at once on a change; the server judges it (`GlideClaim.Judge`, see "Gliding" in `multiplayer.md`) and answers a refusal with `GlideRefused`, on which the client folds. `GlideTests`, `GardenRewardServerTests`; `visual-examples/garden-rewards.json`.

**Parachute.** A glider whose `equip.glide` says `"mode": "parachute"` (`GlideProfile.Parachute`; the Giant Banana Peel, epic). It is
the same thing in every way but how it moves and looks: opened, folded, held, heard, judged by the server and shown to
the others as any glider is. Open, it settles at `sink` straight down whatever the look (a fast fall is braked at
`SinkBrakeRate`), and the movement keys steer it at up to `speed`, eased at `ParachuteSteerRate`
(`GlideWing.StepParachute`); it names no dive, so the server's drop allowance is its one sink. It leans a little to the
side it drifts to (`GlideRules.LeanOf`, for the others from the mirrored motion). The peel has no source yet: it waits
for the jungle temples' chests, and until then only creative and `/give` have it. `GlideTests`;
`visual-examples/banana-peel.json`.

**Crouch edge.** Ctrl on foot crouches (`PlayerConfig.SneakSpeedFactor`, no sprint, no dodge; backing up is slowed to `BackingSpeedFactor`, the same share, and a crouched body backing up multiplies the two) and a crouched body standing on the ground slows as it nears an edge instead of being stopped: `PlayerPhysics` scales the frame's move on each axis by `CrouchEdge.SpeedFactor`, which measures how far the body can still go that way before no part of its footprint stands on anything (`CrouchEdge.SupportMargin`: `BodyCollision.IsSupported`, `BodyCollides` 0.05 under the feet, probed at the sweep step and bisected) and maps it through `MathUtils.CrouchEdgeSpeed`: full speed with `PlayerConfig.CrouchEdgeSlowStartMargin` or more left, a Hermite ease down to `CrouchEdgeMinSpeedFactor` at `CrouchEdgeFullSlowMargin`, held there until the footing runs out and the body falls, so it creeps to the tipping point and only goes over if it keeps pushing. Only the move is scaled, not the velocity, so the slowdown is frame-rate independent; the damping is per axis, so walking along an edge is never slowed and an outer corner slows both axes; backing away is never slowed; a drop of any height, a one-block step down included, is an edge. Airborne, flying, swimming and climbing bodies skip it, so a jump (which un-grounds the body before the move) leaves the edge at full speed. The server never simulates a body: the rule exists once, in the client's physics, and the server only judges the resulting (slower) moves. *Bridging:* a crouched player holding a placeable block who looks down at the edge of the block it stands on (`Interaction/CrouchBridge.TryTarget`: that block is under the footprint in the layer under the feet, the body stands on its half toward the aim's horizontal heading, the cell beyond that side is free for a placement, and the ray hits the block's top or that side, or, leaning out past the edge, goes down through the free cell first) targets that cell: `LeftClickAction.BridgeCell` puts the outline there (`WorldRenderer`, except while a mining hit is under way), and the crouched right-click places against the block's outward face through the ordinary placement path (`BlockPlacer.TryPlaceBlockFromRaycast`, every edit-path hook), so a bridge is built outward a block at a time. Breaking and the look-at label keep the real target. The client's `Place` intent names the block and that face; the server runs the same rule along the player's own ray (`IntentReplay.PlaceFor`, see "Place" in `multiplayer.md`) (`GameServerTests.ACrouchedBridgePlacementBeyondTheEdgeUnderfootReachesEveryClient`; `visual-examples/crouch-edge.json`, `VOXEL_TIME=147`).

**Riding.** A right-click with an empty hand on a tamed, saddled mount seats the player in a free seat
(`TamingInteraction` -> `Rides.TryMount`; taming, saddles, seats and mount stamina are in "Taming and mounts" in
entities.md). Only the front rider steers; a rider behind is held at its seat (`RideSession.Steers` false). The ride is
`Player/Riding/`: `RideSession` (on `Camera.Ride`) reads the keys and steps the mount through `MountMotion.Step`, the
camera sits at the seat (`MountMotion.EyeOverFeet`: the seat top plus the rider's hip-to-eye height) and the mount is
carried there (`Animal.Carry`, its gait from its speed); the head motion, the F5 shoulder offset and the eye's fluid
state still update every frame (`RideSession.Update`). A mount whose ridden box (the body plus the rider over it)
starts wedged in a ledge its own narrower body cleared rises out of it first (`MountMotion.Unwedged`, up to
`TamingConfig.UnwedgeBlocks`), and the server's judge counts the rise from there. A ground mount (the camel) is steered by WASD along the
camera's yaw at its `walk`, runs at its `speed` (faster than a sprint) on Shift while it has stamina, steps up full
blocks, jumps on Space and swims slowly, floating
near the surface (`swim`). A flyer (the dragonfly) flies where the camera points, Space climbs and Shift dives, it
hovers when no key is held, may not rise past `ceiling` blocks over the ground below it (it sinks back down,
`TamingConfig.CeilingSinkSpeed`) and lands when it reaches the ground; climbing costs stamina; its takeoff and
landing play the flyer's own clips (`FlyingAnimal.OnCarried`). A flyer that glides (`MountSpec.Glides`, the sky manta;
`MountMotion.StepGlide`) turns its nose toward the look at its own `turn` at most and flies only along it, slower through a
hard turn; it gathers speed slowly, S brakes, let go it coasts to a hover, and it holds `GlideClearanceBlocks` over the ground
instead of landing. The shoulder camera draws back by the mount's `view` (`ShoulderRig`). Ctrl (sneak) gets off, onto a free spot beside the
mount (`StandingSpot`, the sides first), or stays on with a toast when there is none; a hint toast names the keys
when the ride begins. The rider takes no fall damage and does not drown or suffocate from the mount's moves; it can
still attack, use and eat. The ride ends cleanly when either dies, the mount is gone, the player teleports more than
a few blocks, and the way its mount makes in `CorrectionSeconds` (waystone, `/tp`, respawn) or disconnects; a save writes the rider standing beside its mount
(`Rides.StandingEye`), never the ride. The pose is `RidePose` (see "Entity animation" in animation.md). While riding,
either seat, a card in the hotbar's band left of the offhand slot shows the mount's icon, name, health and stamina
(`UI/Riding/MountCardLayout`, `MountVitals`, `Rendering/Overlays/Riding/MountCardRenderer`, the player's liquid bars;
dimmed while exhausted), so nothing above the hotbar moves, and the hearts over that mount are hidden for its own
riders only (`BillboardPasses.RenderEntityHealthbars`)
(`visual-examples/mounts-two-seats.json`, `VOXEL_TIME=147`).

**Drowning.** With the eye under water (`PlayerBodyProbe.EyeInFluid`, the one eye rule the physics, the
shoulder camera and the server share; lava never counts) the player's air (`Breath`, owned by `PlayerHealth`,
`PlayerConfig.AirSeconds` 15) drains; out of the water it refills at `AirRefillPerSecond`, and at zero a
`DamageSource.Drowning` blow of `DrownDamagePerTick` lands every `DrownTickSeconds` (`PlayerHealth.UpdateBreath`;
creative and flight are immune, `DeathMessages` says "drowned"). Singleplayer ticks it in
`LocalPlayer.UpdateHealth`; a server ticks each `ServerPlayer` in `TickStatus` (an unloaded body is not judged) and
sends the air in `PlayerStatus` as a `Breath.NetSteps` byte (protocol 9; the status goes out whenever the step
changes), which a client mirrors (`ClientMirror.ApplyNetworkAir`). `HudRenderer.DrawAir` draws ten bubbles
(`assets/textures/ui/bubble.png`) over the hearts, right-aligned, emptying from the left,
shown only below a full lung. `BreathTests`, `visual-examples/drowning.json` (`VOXEL_TIME=147`).

**Suffocation.** A head stuck in a block (`BodyCollision.HeadStuck`, a hair of a box at the eye under the body's own
collision rule, so leaves, cobwebs and whatever else a body passes through never count) takes
`PlayerConfig.SuffocationDamagePerTick` every `SuffocationTickSeconds` (`PlayerHealth.UpdateSuffocation`,
`DamageSource.Suffocation`, past armor); the first blow waits a whole tick, so a brush is free. Creative, flight, a mount, a
cart seat and an arrival are immune. Ticked where the lava is, in singleplayer and on a server. `SuffocationTests`.

**Falling blocks.** Sand or gravel coming down on a body from more than `SimulationConfig.FallingBlockSafeBlocks` hurts it
(`FallingBlockStrikes`, called by `FallingBlockManager` for each cube right after its step, on the authoritative side):
a heart per whole block past that for a player (`DamageSource.FallingBlock`, armor as against a fall), a mob's own fall
share for a mob. The drop is measured to the body's top and a cube hits a body once a fall (`FallingBlock.TryStrike`).
`EntityBlockServerTests`.

**Quicksand and deep mud.** A block with a `mire` object (`quicksand`, `deep_mud`; `src/Mires/`, tuning `MireConfig`) is a solid
full cube a body passes into and sinks through. It is ground to everything that builds, meshes or digs, never a fluid.
`MireContact.Of` reads what a body is in (deepest mire over its footprint, its pace, the depth of its feet) from the live
cells, for the player's prediction, the server and the mobs alike, and `MireRules.VerticalSpeed` is the one rule:
- **Calm** (standing, crouching, or walking) it sinks at `rest` or `walk` and stops at `CalmDepth`, the block's `depth` but never
  more than `CalmBodyShare` of the body, so its head stays out.
- **Struggling** (the jump key, or moving with sprint held) it sinks at `struggle` with no such limit, to the pit's floor.
- **Walking slowly against solid ground** lifts it at `ClimbSpeed` until an ordinary step takes it out, from any depth: nobody is
  held for good. A jump starts only within `JumpDepth` of the surface and not while the body
  is on its way down (`MireRules.CanJump`), so nobody hops along the top; it has the `jump` share of its speed. No sprint, dodge or swim in it; a rope,
  a vine, a ledge or the grappling hook takes a body out as it would anywhere.
- **Head under** (`PlayerBodyProbe.EyeCovered`, `CannotBreathe`) the same air runs out as in water and the view fogs to the
  mire's `eyeFog` (`Camera.EyeMurk`); it never suffocates like a head in stone. The third person camera stops at it as at a wall.
- **Mounts** cross it as ground: the camel is the desert's own and a flyer only lands on it.

It counts as standing for the server's hover rule, falls end softly in it, and `MovementRules` slows its budget by the mire's
pace while both ends of a move are in it. Nothing goes over the wire. Mobs sink by the same rule (see "Fire and water" in `entities.md`);
a dropped item goes under at `DropSinkSpeed` and rests on the bottom, never lost. `MireEffects` (client side, from the bodies each
client sees) plays the mire's sound and throws a few clods as a body goes in and for every `StirBlocks` it works through.
A mire with a `bubble` (a sprite particle; `tar`, the underground jungle's, slower and heavier than either) swells and pops one now
and then on its open surface near the eye (`MireBubbles`).
`MireTests`, `visual-examples/sinking-ground.json`. Where they lie: "Quicksand and deep mud" in `biomes.md`.

**Lava.** A body touching lava burns for `PlayerHealth.LavaDamagePerTick` (10 HP) every
`LavaTickSeconds` (0.5 s), i.e. 20 HP/s, and catches the `burning` status effect while it is in the
pool, so the fire rides out with it for the effect's own duration; creative and flight are immune.
Singleplayer ticks it in `LocalPlayer.UpdateHealth`, a server in `ServerPlayer.TickStatus` (an unloaded
body is not judged); `HealthTests`. Lava also drags movement, like every thick fluid: the slowest `flow.swimSpeed` of the fluids the body
overlaps (`PlayerBodyProbe.SwimFactor`, `Camera.FluidSwimFactor`; lava 0.3, oil 0.45, water 1) scales the walk and
the swim stroke while any part of the body is in it (flight ignores it), so a sprint cannot carry through a shallow
dip.
**Oil and the eye's murk.** Oil burns no one and puts no fire out; it only drags (above) and drowns like water: the
air runs out while the eye is in any fluid that does not burn (`ServerPlayer`, `!BurningFluid.Is(eyeFluid)`). The eye's
fluid is `Camera.EyeFluid` (`PlayerBodyProbe.EyeInFluid`); a fluid with a `flow.eyeFog` color (lava, oil) is a murk
(`Camera.EyeMurk`, `IsEyeInMurk`; a mire's `eyeFog` too): `FrameLighting` fogs the view to that color instead of the water's, dims the
ambient toward `MurkAmbientTint` unless the fluid glows, and the sky, screen and UI passes treat a murk as they treated
lava, with no underwater bubbles, rays or wobble. Water has no eye fog and keeps its own underwater look. A mount
wades as slowly as the slowest fluid its middle column stands in (`MountMotion`).
**Campfire.** A body whose feet are in a lit campfire (`PlayerBodyProbe.OnLitCampfire`: the lit pile in the cell the feet are in, under its footprint; a pile beside the body or a block below it does not count) catches the `burning` status effect (`PlayerHealth.UpdateCampfire`), with no damage of its own, in singleplayer and on the server (`ServerPlayer.TickStatus`); creative and flight are immune. Every living mob catches it the same way by its own footprint (`CampfireManager.IsBodyInLit`, applied by `MobDirector.IgniteMobsInCampfires` in the authoritative world), unless its `immune` list names `burning`.

**Regeneration.** Out of combat the player heals (`PlayerHealth.UpdateRegen`): once
`PlayerConfig.RegenDelaySeconds` have passed with no damage taken (`TakeDamage` restarts the clock)
and no blow dealt (`NoteCombat`, called by `MobStrikes.StrikeMob` through `PlayerContext.Health` for
punches and slices; a thrown item does not count yet) it refills at `RegenPerSecond`, scaled by
`RegenSprintFactor` while sprinting (0 would halt it). Creative and flying players, the dead and a
full pool are left alone. Worn gear's `healthRegen` stat (`GearStats.HealthRegen`, points a second, the Ring of Mending
and the Ring of the Heart) heals on top of it always, in a fight too, never sprint-slowed (`PlayerHealth.RegenRate`);
it is small next to any zone's common mob
(`GearConfig.HealthRegenCap`). Singleplayer ticks it in `LocalPlayer.UpdateHealth`, a server in
`ServerPlayer.TickStatus` (the sprint bit is the client's claim and only slows its own healing),
and the heal reaches a client through the usual `PlayerStatus` health (a client sizes the pool from its mirrored
equipment; `GameServerTests.AWornHealthRegenRingHealsMidFightOnTheServerAndItsClientShowsTheSamePool`). `RegenTests`.

**Climate: heat and cold.** Every player carries two gauges, 0..1 (`PlayerHealth.Exposure`, a `ClimateExposure`,
GL-free, tuning in `ClimateConfig`), stepped where the world is authoritative: singleplayer's `LocalPlayer` and the
server's `ServerPlayer.TickStatus`, each from one `ClimateProbe` per player (the column under the eye, a fire scan every
`ProbeSeconds`, the roof above, the sky's night, precipitation and storm from `ClimateSurroundings`). `ClimateZones` is the pure
rule of where: hell (at or under `BarrierTopY`) and a volcano's footprint are the **deep heat** at any depth, Charred land
the **scorch** (Dynamic worlds only), the frozen wasteland the **frozen** cold and the taiga or any snowy peak the **taiga**
cold. A biome's heat or cold reaches all the way down its caves to hell; only the sky layer is free of it, and a snowy
peak's cold stops `ShelterDepthBlocks` under its top. Past that depth (`ClimateZones.IsDeep`) the night and the weather no
longer reach a body and a torch warms as under a roof. Creative empties both gauges. **Heat** fills over
`ScorchFillSeconds`/`DeepHeatFillSeconds` (stretched by the worn cooling share, up to `StormHeatFactor` faster in a storm
under the open sky), empties away from it (`HeatCoolSeconds`) and fast in water. **Cold** fills over `TaigaFillSeconds`/
`FrozenFillSeconds`, faster at night, under falling snow or rain and in a storm (`StormColdFactor`) with no roof, and in
water (the factors multiply); the taiga's stops at `ClimateExposure.ColdCeiling`: `TaigaCalmCeiling`, under the threshold,
so a calm day there never hurts, raised by those factors to at most `TaigaCeiling`, while the frozen wasteland fills the
gauge. It thaws away from it or, faster, by a fire: a lit campfire, kiln or bloomery cell within `CampfireWarmRadius`, or a block
whose JSON `warms` (`{ "radius": n, "sheltered"?: bool }`, `BlockType.WarmRadius`) reaches the eye (brazier, magma,
lava; a torch only under a roof), or a soak in hot water (any body cell in water a `heatsWater` block keeps hot, a hot
spring's sulfur, `PlayerBodyProbe.InHotWater`; see "Hot water" in `architecture-and-worldgen.md`), which warms like a
fire with no worn warmth, even in the frozen wasteland at night, and keeps warming for `HotWaterAfterglowSeconds` after
the body climbs out (`ClimateProbe.HotWaterWarmed`), then the cold takes over again. Neither gauge hurts below `HurtThreshold`: under it the gauge only shows. From it the
heat drains a point every `ScorchDrainSeconds`/`DeepHeatDrainSeconds` (`DamageSource.Heat`) and the cold lands separate
hits of `ColdHitDamage` (`DamageSource.Cold`, "froze to death"), one every `ColdHitSecondsAtThreshold` at the threshold
closing to `ColdHitSecondsAtFull` at a full gauge, counted in `ColdHits`; both bypass armor (`ArmorRules`). The weather's
cold never sets the frostburn effect, so frostburn magic and the climate never stack. The cold also slows the body along
the frost curve (`ClimateExposure.MoveFactor`, down to `ColdMoveFactorAtFull`, combined with the effects' factor by min in
`PlayerPhysics` and the server's `MovementRules.Judge`). A client mirrors both gauges in `NetSteps` steps and the hit count
from `PlayerStatus` (`ClientMirror.ApplyNetworkClimate`, applied before the health so a hit's drop is billed as the
cold's), and reads the same `MoveFactor` from the stepped gauge as the server.

**Hot things in the hand.** Every hot thing on the hotbar or in the offhand burns its carrier (`HotCarry`: a hot metal, or a
vessel with molten metal in it that has no `crucible.handle`), a stack like a single piece and one thing shown in two slots
once; the backpack never burns. `PlayerHealth.UpdateHotCarry`, ticked beside the lava in singleplayer and on the server, bills
`HeatConfig.CarryDamagePerSecond` (2 HP/s) for each, at most `CarryDamageCapPerSecond` (12; lava does 20), in whole points
once a second (`DamageSource.HotCarry`, no armor, a death line of its own); it never applies the `burning` effect. Creative,
flight and burning immunity (`IsImmuneToEffect`) are safe, and gloves hold off their `equip.heatproof` share (hide 0.8,
magmasteel and rimesteel 1, other metal none; `Equipment.HeatproofOf`). A toast says why as it starts.

**Hot ground.** A block with a `hotGround` (damage a second: magma 4, ember crystal 2; hellrock, basalt and obsidian are
cool) burns a player whose feet rest on any part of its top (`HotGround.Under`; never one in the air, seated or riding, and
no mob). `PlayerHealth.UpdateHotGround` runs beside the hot carry with the same clock (`BurnClock`, one blow a second, so a
quick step across is free) and the same exemptions (`DamageSource.HotGround`, no armor), and boots hold off their
`equip.heatproof` share (leather, centipede, snow and spring boots 0.8, magmasteel and rimesteel 1, other metal none).

**Climate protection.** Worn gear carries shares on `equip` (`GearInfo`, `ClimateProtection`, summed and clamped per
share): `warmth` against the cold, `cooling` against the scorch, `deepCooling` against hell and the volcano (defaults to
the piece's `cooling`). A share stretches the gauge's fill (1 = it never fills). The leather set sums to full warmth (tunic
0.3, cap and pants 0.25, boots and gloves 0.1); metal armor protects from neither. The charms' decision: the fire
charm (burning immunity) adds `cooling` 0.25 and the frost charm (frostburn immunity) `warmth` 0.25, a quarter each, so a
charm helps but never replaces the set. The rime amulet is full cooling in the scorch and half of it in the deep heat;
the rimesteel set sums to full cooling. Tooltips list the shares (`GearText`).

**Climate on screen.** `ClimateGaugeRenderer` draws a small bar with an icon (`ui/climate_cold.png`,
`ui/climate_heat.png`) beside the hearts while a gauge is above 0, with a notch at `HurtThreshold`. `ClimateWarnings`
shows one line on the frame a gauge reaches the threshold. The heat is an orange edge haze (`vignette-fragment.glsl`,
`ClimateTint.Heat`). The cold is **frost crystals** growing in from the screen's border (`FrostVignette`, GL-free; drawn by
`FrostVignetteRenderer` inside the UI pass, before the HUD): `ClimateTint.Frost` starts them at `FrostVisibleFrom` of the
gauge along `pow(t, FrostCurveExponent)`; the shown gauge eases over `FrostSmoothSeconds` (the client's wire steps never
jump) and melts back at most `FrostMeltPerSecond`; each cold hit (a moved `ColdHits`) flashes the crystals red over
`FrostFlashSeconds` instead of the screen's damage flash; a frostburned body shows them at `FrostEffectGauge`. The look is
geometry, not a fragment effect: `FrostLayout` lays out, once per aspect ratio, clusters of faceted ice blades rooted
past the border (a ridge, flat facets lit from the top left in a five-color icy palette, bright ridge and lit edge lines,
dark far edges, fracture lines, glints) and 60-degree frost ferns between them, the corners longest (at most
`CornerReach` of the way to the center) and the middle `ClearCenter` of the screen always free; each element grows at
its own moment (`FrostLayout.Growth`, twin of `frost-crystals-vertex.glsl`), long first and thick after, and melts back
the same way. About a thousand thin triangles, one draw, ~0.003 ms of GPU at 1080p.

**Mana (MG-1).** The magic pool is `PlayerHealth.Mana` (`PlayerMana`, GL-free, tuning in
`ManaConfig`): it regenerates at `Max / ManaConfig.RegenFullSeconds` per second
(`PlayerHealth.UpdateMana`), never while dead, and refills on a respawn. `TrySpend(cost, creative)`
is free in creative and refused, changing nothing, when the pool is short. The max starts at
`ManaConfig.StartMax` and grows through `MaxFor`/`SetLearnedAspects` with the aspects the player has learned with the Codex Arcana
(`ArcanaStudy.LearnedCount`, set by a scan that teaches one and by a restore), up to `ManaConfig.MaxCap`. Singleplayer ticks it in
`LocalPlayer.UpdateHealth`, a server in `ServerPlayer.TickStatus`, which marks the status dirty only
when the whole-unit `NetMana` or the `Max` moves (about one status a second while it refills, none
when full). It rides the end of `PlayerStatus` as two ints (protocol 11, the max clamped to
1..`MaxCap` and the mana into it on read) and a client only mirrors it
(`ClientMirror.ApplyNetworkMana`). It is saved as `Mana` in `player.json` (absent reads as full; the
max is not saved, since it follows progression). `HudRenderer.DrawMana` draws it as a blue liquid bar
(see "Liquid bars") as wide as the hotbar row, above the stamina bar, hidden while dead or in creative. The cost a cast
spends is its circle's (`SpellReading.ManaCost`, see `arcana.md`). `ManaTests`.

**Stamina (CB-2).** `PlayerHealth.Stamina` (`PlayerStamina`, GL-free, tuning in `CombatConfig`) is a
pool of `CombatConfig.StaminaMax` that refills faster the less the player does: `PlayerStamina.Classify` names the frame's
`StaminaActivity` (clinging to a ledge, else sprinting, else boost-swimming, else airborne out of water, else moving, else idle; clinging refills nothing) and `RegenRate` gives idle > walking >
airborne > sprinting and boost-swimming (zero; sprint held while swimming refills nothing and each boost stroke pays
`SwimBoostCost`, see swimming above). A sprint drains `SprintDrainPerSecond`; any spend pauses the refill for
`RegenPauseSeconds`; `TrySpend(cost, free)` pays whole or refuses. Emptying the pool exhausts the player
(`IsExhausted`): no sprint (`CanSprint`) until `ExhaustedRecoverShare` is back. `PlayerPhysics.Update` ticks it through
`Camera.Stamina` (wired by `World` to the health pool's, null on a server's camera) right after it settles the sprint
flag, gates the sprint on `CanSprint` and pays `JumpCost` for every jump (ground, swim hop, the cloud boots' air jump;
`PayJump`), all free in creative or flight. Since only the side that moves the body knows its motion, stamina is
simulated by singleplayer and by a client for its own player, never sent. It refills on a respawn and is not saved.
`HudRenderer.DrawStamina` draws it as a thin gold liquid bar (see "Liquid bars") right on top of the hotbar, under the
mana bar, red and throbbing while exhausted and hidden while dead or in creative. `StaminaTests`; `visual-examples/stamina.json` (`VOXEL_TIME=147`).

**Dodge.** A fresh Space press on the ground is a slide along the ground instead of a jump when (`DodgeRules.DirectionOf`)
S is held alone, with or without the sprint key (a slide back), or the sprint key is held with one side key (A or D) and
no W: to that side, or back and to that side with S held too (`DodgeDirection.BackLeft`/`BackRight`, a diagonal heading).
W held, or a side key without the sprint, is the ordinary jump. `PlayerPhysics` starts it on `Camera.Dodge` (`PlayerDodge`, GL-free, in
`Player/Dodge/`) when the body is on foot and dry, not sneaking, guarding or in orbit view (an exhausted pool counts as no sprint), and
pays `CombatConfig.DodgeCost` (free in creative; a pool too short leaves the press an ordinary jump). For
`CombatConfig.DodgeSeconds` the body is committed: it stays on the ground at its own horizontal speed along the
heading it started on, easing from `DodgeStartSpeed` (the sprint's, so the server's movement rules pass it) to
`DodgeEndSpeed` (`DodgeRules.SpeedAt`), scaled by the block, status and gear move factors, whatever keys are held; no
jump or air jump starts meanwhile. **No hit lands while it runs**: `Camera.TakeHit` and `ServerPlayer.TakeHit` return
false first thing (no damage, no knockback), before the guard is asked; lava, falls, drowning and status ticks are not
hits and still bill. After it ends the clock rests `DodgeCooldownSeconds` before another may start, so dodges never
chain into a standing invulnerability. Multiplayer: the client's `ClientSession` sends `NetIntentKind.Dodge` (its
direction) the frame the count moves, the server starts that player's own `ServerPlayer.Dodge` clock
(`IntentReplay.DodgeFor`, refused while flying or resting; the stamina stays the client's) and notes the slide for the
other clients. The body and view are in `animation.md` ("Dodge").

**Guard (CB-4).** Holding right-click raises a guard when something in hand guards: an item with a
`guard` block (`Item.Guard`, a `GuardProfile`: the stamina a block costs, the raise time, whether it turns heavy blows,
whether it stops projectiles, the block sound, how the raised item is turned). `GuardRules.SourceOf` picks it: a guarding item in a usable offhand (a shield) first, else the main
hand's (every sword). `RightClickAction.TryUseSelected` reports `RightClickOutcome.Guard` (unclaimed, so no intent) when
the main hand claimed nothing and something guards (a main-hand item with its own right-click action, `Item.HasRightClickAction`: a use action, a timed use, a staff, never lets the click fall through to the offhand or a guard, so a finished firestarter or bandage does not fire the offhand item); a sword gives way only to a throwable in the offhand, while a shield
beats the rest of the offhand. `GameplayInput` then raises it (`LocalGuard.Begin`, on the press or as soon as a button already
held gets something to guard with), holds it while the button is down (no repeat use under it) and lowers it on release
or when a panel, menu or chat takes the input. The state is
`PlayerGuard` (GL-free, `PlayerHealth.Guard`, `Camera.Guard` for the local camera): a raise pays
`CombatConfig.GuardRaiseCost` (refused when short: the guard stays `Spent` until the button is released), comes `Up`
after its item's raise time, and `TryBlock` turns a blow when it is up, the `HitKind` is one it can turn
(`GuardRules.Turns`: melee always, heavy only with `blocksHeavy`, a projectile (a goblin's stone, an arrow, a bolt)
only with `blocksProjectiles`, which every sword and shield has, area never), the blow comes from the front cone (`GuardRules.FromFront`,
`GuardHalfAngleDegrees` either side of the body's yaw; a missile is judged by the way it flew, `MobTargets.MissileSource`,
not by where it touched the body) and the stamina pays the item's `staminaPerBlock`. A held guard goes on blocking blow
after blow for as long as the pool pays; the last of a pool too short for the cost still turns one blow, which empties it
and breaks the guard (`Spent`, a harder jolt of the view, `GuardBreakShake`) until the button is released and pressed
again; an empty pool blocks nothing, and swapping the guarding item away spends the guard too. A blocked blow deals nothing and shoves at
`GuardBlockedKnockbackShare`; `Camera.TakeHit` returns false so the manager bills nothing. While raised the walk is
`GuardMoveFactor`, there is no sprint, no swing or mining starts, and a raise cuts short the swing in flight together
with any swing buffered behind it (`LeftClickAction` resets its combos and calls `PlayerModel.CancelBladeSwing`), so a
guard raised right after an attack is a guard, never a second swing. `LocalGuard.Update` plays each
block once (the item's sound, sparks, a jolt of the view) and, where authoritative, wears the guarding item
(`GuardWearPerBlock`). The sounds are `shield_block` (the wooden shield's dull knock), `shield_block_metal` (the metal
shields' clang) and `blade_parry` (a sword's ringing scrape), synthesized in `tools/sfx-patches/`. The pose is `ArmOverlays`' guard frame over `PlayerModel.GuardBlend` (`SetGuard`): a shield arm
swung up before the chest, or a sword arm brought forward before the right of the chest. The item itself is turned by its
own `guard.raisedRotation` (degrees added to `display.rotation`, eased in with the blend: `PlayerModel.GuardRotationOffset`)
about the palm (`HeldItemPose.Turned`, so the grip stays in the hand; a sword's sinks from its resting spot just clear
of the forearm into the fist itself, `HeldItemPose.GuardGrip`): a sword's flat faces the front with the blade lying
across the body, tip to the left, and a shield, which is carried on the outside of the left forearm facing sideways
(its `display`), turns to face the blow. DevStudio's `guard` and `shield guard` modes (the latter carries the
selected item in the left hand). Shields
(`wooden_shield` from planks, `copper`/`bronze`/`iron_shield` from it plus four rings, `steel_shield` forged
like the other steel parts) guard for less stamina the better the metal, and a sword for more than the shield of
its own metal but about what the shield one or two tiers below it costs (a copper sword blocks for 14, a wooden shield
for 12; an iron sword for 10, a bronze shield for 8), and every guarding item stops projectiles (`GuardTests`); the cinder sword guards with itself, so its two
hands still block. `visual-examples/guard.json`
(`VOXEL_TIME=147`).

**Status effects (MG-4b).** The player's effects are `PlayerHealth.Effects` (a `StatusEffectSet`, see
"Status effect schema"), ticked by `PlayerHealth.UpdateEffects` in `LocalPlayer.UpdateHealth`
(singleplayer) and `ServerPlayer.TickStatus` (server); a creative, flying or dead player has them
cleared, and a respawn or a restore clears them too. Their damage is a `DamageSource.Magic` blow whose
death line is the effect's own `deathMessage` phrase ("burned to death"), else "was killed by magic". A
server marks the status dirty whenever the set of active effects changes, and the mask rides the end of
`PlayerStatus` (protocol 13), which a client only mirrors (`ClientMirror.ApplyNetworkEffects`; a mirror
never ticks). `HudRenderer.DrawEffects` draws one icon per active effect that has an `icon`, in a row
ending just left of the hearts, hidden while dead.

**Gear and equipment (I-1).** A player wears up to `GearConfig.EquipmentSlotCount` pieces (`Inventory.Equipment`, an
`Equipment`: one instance id per slot, 5 armor slots in head/chest/legs/feet/gloves order, then 4 accessory slots, then the grapple slot (see "Grappling
hook"), then the glider slot (see "Glider"); a save written before either restores every slot in place); a slot takes a `GearItem` of its own `GearSlot`, `GearSlots.Fits`). Gear is an item with an `equip` object in its JSON
(`slot`, `armor`, `modifiers` by `GearStat` name, `set`, `visible`, `hidesHair` and `hidesFace` on a head piece and `eyewear` on an accessory for the eyes (see "Character looks"), `immune`, `passives`, `abilities`, the climate shares
`warmth`, `cooling` and `deepCooling` (see "Climate protection"), `fists` on gloves (see "Bare fists"), `heatproof` on gloves and boots (see "Hot things in the hand" and "Hot ground"), `grapple` on a hook (see "Grappling hook"), `glide` on a glider (see "Glider"); `rarity` beside it),
compiled by `ItemLoader.ParseEquip` into a `GearInfo`. `equip.abilities` (`air_jump`, `no_fall_damage`, `extra_air`,
`magnet`, `bone_shrapnel`, `clear_water_sight`, `wisp_friend`, `ledge_climb`, `spring_jump`, `night_vision`; an unknown name refuses the item) compiles into `GearInfo.Abilities` (`GearAbility` flags), and
`Equipment.Abilities`/`Has` caches their union with the stats on `Version` (the `no_fall_damage`, `extra_air` and `magnet`
consumers are under "Armor, modifiers and sets", `bone_shrapnel` under "Bone shrapnel", `ledge_climb` under "Ledge climbing"). Armor icons are 32×32 pixel art with material-specific silhouettes and palettes.
Remaining placeholder accessories are listed in
`USER_TODO.md`. **Cloud boots** (`cloud_boots`, feet, from iron boots and cloud shards) carry `air_jump`: one free air jump per airtime
(`PlayerPhysics`), on a fresh Space press while airborne, never in water or flight nor on the frame a creative double tap toggles
flight; it rises as high as a ground jump, keeps the horizontal speed (sprint momentum), refills on the ground, in water and in
flight, and has its own `AirJumpCount`, never moving `JumpCount`. `LocalPlayer.ApplyGear`
feeds the flag into `Camera.GearAirJump` every frame (singleplayer and a client's mirrored equipment), and the server judges the
hop by `ServerPlayer.AirJumps`: the server's airtime rise budget (`MovementRules.AirRiseBudget`: one jump apex per jump the
player has plus `NetAirRiseSlackBlocks`, reset by support or a descent-then-rise near ground, widened by a bounce block and a
queued knockback lift) is what accepts the legal hop and corrects a second (see "The movement rubberband"); no wire change,
protocol 24. `AirJumpTests`. **Spring boots** (`spring_boots`, feet, from leather boots, steel springs, a steel plate and a rubber bar) carry `spring_jump`: every
jump rises `GearConfig.SpringJumpExtraBlocks` higher and costs no stamina, so a tired body still jumps. The one rule is
`PlayerPhysics.GearJumpFactor`, multiplied into the status effects' jump factor by the body (`Camera.GearSpringJump`) and by the
server's rise budget (`ServerPlayer.GearJumpFactor` into `MovementState.NoteJumpApexScale`). `SpringBootsTests`. Each air jump poofs a ring of cloud puffs out from under the feet with the `poof` sound, which
the others see and hear too (`AmbientEffects.AirJumpPoof`, see "Animation juice"). **Accessories**: the stat accessories are the Ring of Focus (`focus_ring`, mana regen) and the
Charm of Reserves (`reserve_charm`, max mana), both crafted and looted, the crafted Quicksilver Band (`quicksilver_band`, attack speed), Hearth Pendant (`hearth_pendant`, warmth), Antivenom Locket (`antivenom_locket`, immune to poison and venom), Stinger Brooch and Shark Tooth Choker (`on_hit` poison and bleeding) and Jelly Pendant (`on_damaged` shock), plus `amulet_of_vigor`, `miners_belt` and
`ember_charm`; the **metal ring ladder** is `tin_ring` and `copper_ring` (+1 armor) and `bronze_ring` and `iron_ring` (+2),
armor only (no mana, no set), never looted, the tin, copper and bronze ones cast in the ring mold (200 ml, see "Cast molds") and the iron one forged on the anvil from two blooms (`recipes/forge/iron_ring.json`, see "The bloomery and the anvil"), the
strongest worn ring's armor adding to the body armor's in `GearStatsCalculator` (trinkets never stack, see "Armor,
modifiers and sets"); the ability charms are under "Armor, modifiers and sets", the chest rings under "Chest rings". Its instances live in the same `Inventory.Tools` list as tool
instances (so every instance lookup, the save and the wire carry them) but count against their own pool
(`InventoryCategory.Gear`, `GearConfig.GearCapacity`), never equip themselves when picked up and come off when removed from the
pool. A piece can be put on the hotbar like a tool, but it is worn or on the hotbar, never both: `Inventory.EquipTool` takes a worn
piece off and `Equipment.TryEquip` clears the slots holding it. `Equipment.Stats` (`GearStatsCalculator`, clamped by `GearStats.Clamped`) is cached until the worn set changes;
`PlayerHealth.ApplyGear` turns it into the health pool (`PlayerHealth.Max`, the hearts scale to it) and, where the pool
is simulated, the mana max and regen (`PlayerMana.SetGear`); `Camera.GearMoveFactor` scales walk and swim speed,
mining and attack pace and `Combat.*Damage` read the mining, attack-speed and damage factors on the client
(`LeftClickAction`) and the server (`BreakProgress.Start`, `AttackPacing`). Wearing is a `NetInventoryAction.EquipGear` /
`UnequipGear` intent (protocol 19), judged by `Equipment.TryEquip`; the worn ids save as `InventoryData.Equipped`. The
[E] panel's inventory list shows the pieces (the GEAR filter chip alone narrows it to them) beside the side panel's
EQUIPMENT page, `EquipmentCardLayout`/`EquipmentCardRenderer`: pick a row, then
click a lit slot to wear it, drag the row onto a slot, or right-click the row (or a gear search hit) to wear it or take it
off in one click (`RowEquip`; a second left click only picks again). On a creative catalog row of something the player owns none of, the right-click grants one and equips it (`InventoryPanelInput.GrantIfNone`, which a drag and Q share, then `RowEquip.ApplyGranted`, never a toggle), sent as the `CreativeGrant` and the equip intent, so a server lets only a creative player. Turning the side panel to it (`InventoryView.ShowPage`, from the page button or a scenario's `gear` tab) also narrows the list to the Gear category. Hovering a chest row shows the same tooltip as a list row (`InventoryPanelInput.ChestRowAt`), and hovering a worn piece's row shows its tooltip (`InventoryPanelInput.HoveredTooltip`, the `EquipmentCardLayout.SlotAt` hit), and a worn name too wide for its row is never cut with an ellipsis: it scrolls back and forth inside the row (`UIRenderer.DrawTextMarqueeY`, the timing in `TextMarquee` and `HudConfig.Marquee*`). Every list of the panel (the filtered rows, the search
results and the creative catalog) marks an equipped row the same way (`EquippedMark`): a green accent bar, "worn" in
place of the count for a worn piece, and the hotbar key on a chip over the icon for an item on the hotbar (as a grid, see "The
inventory's grid view" in `rendering.md`, the key alone, `W` for worn). A left click
never puts a row on the hotbar: a pick goes there by a click on a slot, a drag onto it (`RowDragInput`, `RowDrag`: a press
that lifts once the pointer leaves it by `RowDrag.LiftDistance` and leaves a `DragTrail` of sparkles behind the icon (`HudConfig.DragTrail*`), then `RowEquip.DropOnHotbar`/`DropOnEquipment`, never a
toggle; a creative catalog row is granted one first), the right-click or a number key over the row (`InventoryPanelInput.AssignHoveredRow`, `RowEquip.ToggleOnHotbar`: a second press takes it off again; a
creative row the player owns none of is granted one first); a creative catalog
grant is picked but stays off the hotbar (`Inventory.Add(..., autoEquip: false)`, on the server's replay too), a creative
middle-click pick shows in the selected slot alone (`Inventory.PickBlock`) and a creative player's world pickup equips nothing, while a
survival pickup of a new item still lands in the first empty slot. Q over a listed row, a hotbar slot or a worn piece throws one
of it, Shift+Q all of it and Ctrl+Q asks how many in the amount popup (see "The amount popup" below; a single unit or a tool or
piece of gear is thrown at once) (`RowDragInput.ThrowHovered`, the `DropItem` intent, whose count the server's
`ThrowAction.ThrowItem` cuts to what the player holds; `ListedThrowServerTests`). A hotbar slot drags the same way while the panel is open (`RowDragInput.Press`, the same `RowDrag` with a `FromSlot`): released on another hotbar slot it moves there (`Inventory.MoveSlot`, the `MoveSlot` intent; the slot it replaces keeps its item in the pool), released on the open chest's card it deposits the whole stack or tool (`ChestInput.DepositStack`/`DepositInstance`), released anywhere else on the [E] panel it empties the slot (the `ClearSlot` intent), and released outside all of them nothing changes. `GearTests`, `RowEquipTests`, `HotbarMoveTests`; `visual-examples/gear.json` and `accessories.json` (the double jump
and a feather-charm fall; both `VOXEL_TIME=147`).
**Bare fists (gloves).** Every pair of gloves carries an `equip.fists` object (`FistsParser` into `GearInfo.Fists`, a
`FistProfile`; refused on any other slot, or when it adds nothing): `damage` and `undeadDamage` (whole points 0..5), `blockDamage`
(0..0.25) and `onHit` (one or more `on_hit` passives, `PassiveParser`). `Equipment.Fists` is the worn pair's profile and
`Equipment.BareFists` the same only while the main hand is empty (a held block, food or tool is no fist). A punch adds
`damage` before the damage stat scales it and the result is rounded (`Combat.PunchDamage(held, factor, bareFists)`), so +1 survives
the rounding that eats a 12% bonus on a 1-point fist; `MobStrikes.StrikeMob(..., fists:)` adds `undeadDamage` against an undead
mob and rolls each `onHit` effect, which a mob's own immunity still refuses (a hell mob does not burn). Worn gear's `passives` and
a blade's `onHit` are unchanged. The block share counts on every hit that mines like a hand, a wrong tool's and a held block's
included (`Equipment.HandBlockBonus` into `Mining.BlockDamage(held, blockId, handBonus)`, which the client's break loop and the
server's `BreakProgress.Start` both read, so "a wrong tool mines like a hand" stays true); a right tool is never worse than the
gloved hand and the gate (`CanMine`) and the pace are untouched. Shipped: leather, lead, bronze +1 and 0.05; silver +1, +2 vs
undead, 0.05; centipede +1, 0.05, poison (20%, scale 0.4); grippy +1, 0.075, slowness (20%, 0.5); iron and steel +2, 0.075;
rimesteel +2, 0.075, frostburn (15%, 0.4); magmasteel +3, 0.075, burning (15%, 0.35). 0.05 takes a hit off hardness 6 and up
(planks, crates, workbenches, stumps), 0.075 off hardness 4 and up (chests, doors, fungal soil); soil and sand (2.5) need the same
5 hits. The tooltip and the equipment card show "Bare fists: +3 damage, burning (15%)" and "Bare hand on blocks: +15% damage"
(`GearText.FistLines`). No wire change: the server reads its own copy of the worn gear.
`GameServerTests.GlovesShortenAHandBreakOnTheServerByTheNumbersItsClientCounts`,
`GameServerTests.AGlovedBareFistHitsHarderOnTheServerAndItsBurnReachesTheClient`; `visual-examples/fist-gloves.json`.

**Worn armor (I-3).** A body is drawn wearing its visible armor (`equip.visible`, slots head, chest, legs, feet, gloves):
`ArmorLook` (GL-free) is the item id per armor slot, `ArmorLook.From(Equipment)` for the local player and `FromWire` for a
peer (a piece in the wrong slot or not visible armor is dropped). Each visible piece uses `assets/models/armor/<item JSON stem>.bbmodel`
(`ArmorModels`), with a full-color skin and exactly the groups in `ArmorLook.PartsOf(slot)`. Match each group's name
and pivot to the player so it follows the same pose. `PlayerPasses.DrawPart` draws the skin and then the equipped
groups. `ArmorMeshes` uploads the meshes and texture on first use per item id. A failed load logs once and skips the
piece. Inventory art is independent. `Equipment.Version` refreshes `PlayerPasses.LocalArmor` before shadows, reflections
and the main draw. Remote players use the worn ids in `PlayerList` (`RemotePlayer.Armor`).
The Pharaoh's Mask (`tools/generate-pharaohs-mask.py`) covers the whole head: its hood is closed, its face stands far enough out to
hold a mustache or whiskers (a long beard hangs out below). The stepped headdress and painted eyes use the boss's
lapis, gold, ivory and kohl. Only the lappets, beard and queue extend below the shoulders as the head turns.
`ArmorLookTests`, `visual-examples/gear-worn.json` and `gear-fur.json`, the yeti fur set alone and
mixed with other armor in the snow (`VOXEL_TIME=147`), `pharaohs-mask.json` (260, 1494).

**Armor, modifiers and sets (I-2).** `PlayerHealth.TakeDamage(amount, source, ...)` runs the blow through
`ArmorRules.Reduce`: a mob's blow or a blast loses armor's points flat (`max(min(hit, minDamage(source)), hit - armor)`), a blow from
the surroundings (fall, lava, cactus) only a share of itself, `ArmorRules.MaxShare` at most (`PlayerConfig.ArmorMaxShare*`:
about 40% of a fall or a cactus, 25% of lava) and rising with armor up to that at `ArmorShareFullAt`, so heavy armor never
makes the world harmless (minimums in `PlayerConfig.ArmorMinDamage*`; drowning,
magic over time and the source-less overload, which the save restore and the client's mirror use, ignore armor). An
item's `equip.immune` blocks effects at `StatusEffectSet.ImmunityCheck`, and `equip.passives` (`on_hit`,
`on_damaged`, `low_health`) fire through `GearPassives`: on-hit from `MobStrikes.StrikeMob`, the other two on the mobs
near the wearer from `MobDirector.FireWearerPassives`, authoritative side only. Loot gear rolls `ModifiersComponent`
(rarity plus modifiers, saved as `ToolData.Rolled`) from the pure `GearRoller.Roll(gear, rarity, seed)`
(`Inventory.AddRolledGear`), crafted gear never; a piece's rarity is its roll's or its item's. Rolls stay small next to
a piece's own stats (`GearConfig` rolls): a stat's range (`GearRoller.ValueFor`) scales with rarity, every roll after the
first takes `SecondaryRollShare` of it and an accessory `AccessoryRollShare` of armor's (a legendary ring's damage tops
out near +5%, an uncommon one's at 1-3%, and every worn damage roll together at +12%) (`MaxModifierValue(stat, slot)` is
the top a slot can roll), and percent attack damage and attack speed are both the least likely picks
(`DamageRollWeight` against `CommonStatRollWeight`) and the smallest ranges. Worn pieces rolling the same stat stack with
falloff, the largest whole and each next one `RollStackFalloff` of the one before, and the sum stops at the stat's cap
(`GearStatsCalculator.StackRolls`, `GearRoller.RolledCap`; set bonuses and a piece's own stats are not capped this way).
An old save's roll is clamped to its slot's top on load and on a client's import (`InventorySaveCodec.RestoreRolled`), and
the tooltip prints the clamped value (`GearRulesTests`). **Trinkets never stack**: every accessory is unique
(`GearInfo.Unique`), so of each fixed stat and climate share the worn accessories give, only the strongest counts
(`GearStatsCalculator.StrongestOnly`; a second copy of a ring adds nothing, and the Ring of the Heart beside a Ring of
Vitality adds only its regeneration), and every accessory with a bonus says so in its tooltip (`GearText.UniqueLine`).
Accessory rolls stack with falloff among themselves, apart from the body's, and what all trinkets add together (that
strongest bonus plus their rolls) stays within the **trinket budget** (`GearStatsCalculator.TrinketBudget`,
`GearConfig.Trinket*Budget`: armor, health, regeneration, damage and swing pace), so the best four trinkets with the best
rolls lift a kit less than a whole zone. The `healing` stat (`GearStats.Healing`, the Ring of Plenty) raises what a bandage or food heals
(`PlayerHealth.HealFromItem`, called by `IItemUseWorld.Heal` on the authoritative side and the client's prediction alike).

**Chest rings.** Nine rings are found only in chests, never crafted (the `chest_rings` tag; sprites on the base ring,
`USER_TODO.md`): Mending (`healthRegen`), Springs (`manaRegen`), Vitality (`maxHealth`), Wells (`maxMana`), the Hare
(`moveSpeed`), the Mole (`miningSpeed`), Cinders (`warmth`), Dew (`cooling`, half of it against the deep heat) and Plenty
(`healing`). Each family is a one-roll pool that structure chests nest at low odds (at most a quarter of a chest), their
hard place's treasure chest at better odds: `loot/rings_crypt` (Vitality, Mending: catacombs and their reliquary, barrows,
spider dens, goblin hideouts and their stash), `rings_arcane` (Wells, Springs: crystal caves, standing stones, sky ruins,
citadels and their vault), `rings_mines` (the Mole: mining bases, cave outposts, deep forge halls and their vault),
`rings_frost` (Cinders: igloos, the yeti's hoard, frozen caves), `rings_jungle` (the Hare: jungle caves), `rings_hearth`
(Plenty: farmsteads, campsites), `rings_desert` (Dew, sometimes Vitality or Mending: desert caves, the fossil ribcage) and
`pyramid_rings` (the same rings a rarity up: the pyramid). A pool's rarity range keeps within the tier of every table that
nests it (`LootDepthTests`). Two are crafted at a workbench under the King's Jaw from a pair: the **Ring of the Heart**
(Vitality, Mending, a gold ring, jade) and the **Ring of the Deep Well** (Wells, Springs, a silver ring, amethyst), each
about what its parts give
together, so it frees a slot. Quests `found_ring` (any chest ring) and `ring_pair` (either crafted one).
`visual-examples/chest-rings.json` (`VOXEL_TIME=147`) films every ring in the gear list, their tooltips and a pyramid
treasury chest holding one. Sets are
`assets/data/sets/<name>.json` (`GearSetLoader`), bonuses by piece count summed in `GearStatsCalculator`; only head, chest and
legs count toward a set (`GearSlots.CountsForSets`; boots and gloves are free-standing armor). The
`undeadDamage` stat is a fraction applied in `MobStrikes.StrikeMob` through `Combat.VersusUndead` to a mob whose
`IsUndead` is true (the battle tower's skeleton, see "Skeleton"), never rolled by `GearRoller`; nor is `woundedDamage`
(the T-rex's `tooth_necklace`): `Combat.WhenWounded` raises a blow by it times the share of health the striker lacks, at most
`GearConfig.TrinketWoundedDamageBudget`. The `equip.abilities` consumers read the cached
`Equipment.Has`: `no_fall_damage` skips fall billing in `PlayerHealth.TakeDamage` and the server's `ObserveAcceptedState`,
`extra_air` widens `Breath.MaxAir` through `ApplyGear`, `magnet` widens `DropCollector.Range` in `DropPickup`,
`wisp_friend` (the crafted **Wisp Charm**, `wisp_charm`: three wisp embers, a leather and a copper ring) sets `Camera.IsWispFriend`
in `LocalPlayer.ApplyGear` and `ServerPlayer.IsWispFriend`, which the fire wisps read through `IMobTarget` (see "Fire wisp"),
`clear_water_sight` (the crafted **Goggles**, `goggles`, an accessory from two glass and a leather) sets `Camera.GearWaterSight`
in `LocalPlayer.ApplyGear`, and `FrameLighting` stretches the wet fog's far distance and lifts most of the deep-water dim
through `WaterGoggles` (`GearConfig.WaterSightFogFarFactor`/`WaterSightDepthDimFactor`; never in lava, render-only, so no
wire change; a scenario `give goggles` wears them, the way to film underwater terrain), and `night_vision` (the **Night
Vision Visor**, `night_vision_goggles`, creative and `/give` only for now) sets `Camera.GearNightVision` the same way, which lights the
dark and turns the screen green in the wearer's own view (see "Night vision" in `rendering.md`; render-only too, and both work at once). The ability
charms wear them: Feather (`feather_charm`, `no_fall_damage`), Gill (`gill_charm`, `extra_air`, `GearConfig.ExtraAirFactor`),
Frostward and Fireward (`frost_charm`, `fire_charm`: immune to frostburn / burning) and Lodestone (`magnet_charm`, `magnet`,
`GearConfig.MagnetRangeFactor`), all rare and loot-only (ruin chests, rare mob drops; a mob-table charm is an unrolled instance,
`CharmLootTests`). Accepted gaps: a magnet-latched drop is pulled through walls, and a client's bubble row can lag an equip by
one status. Any item's tooltip title takes its rarity's color (`RarityStyle`; the shown rarity is `Rarities.Of`: a stack's
roll, else its item's JSON `rarity`, Common for a block), and a non-gear item above Common names its rarity on its kind line
("Rare Item"). [E] list rows and chest rows wear the rarity chrome and name color (see "Rarity chrome") while the accent bar
stays the equipped/ready status. The tooltip then shows rolled lines, set progress and abilities. `GearRulesTests`.

**Bone shrapnel (the battle tower's bone pair).** A blade's own `shrapnel` object and the Bone Charm's `bone_shrapnel`
ability feed one effect: a landed melee hit sprays bone fragments (`Simulation/BoneShrapnel`, authoritative worlds only,
main thread) out of the struck body, and each fragment wounds the first *other* enemy it touches through the ordinary
`MobStrikes.StrikeMob` path (so its shove, sparks, damage number and undead bonus are the weapon path's own, and a
fragment's own hit never sprays again). `LeftClickAction` resolves the payload at its strike sites
(`ShrapnelProfile.Resolve`) and hands it to `MobStrikes.StrikeMob` as a `ShrapnelProfile`: the blade's profile alone, the
charm's weaker default one (`ShrapnelConfig.Charm*`) when only the charm is worn, or the blade's count and damage raised
by `ShrapnelConfig.TogetherFactor` (about 20 %) when both are present, so the blade's own effect always stays the
stronger. A thrown item, a spell bolt and a fragment's own hit pass no payload, so shrapnel never cascades. The struck
mob is passed as the fragment's `ignore`, so a
burst never doubles a blow on its source. Fragments are ordinary `ThrownProjectile`s of the `bone` item with
`ShrapnelConfig.GravityScale` of gravity and a short `LifeSeconds`, so the existing thrown-object draw and the water mirror
render them; `World.Shrapnel.AppendTo` adds them to the frame's projectile list after `Throws.RefreshProjectiles`. The
`bone_breaker_blade` (a dagger-like `slice` with `shrapnel: { count: 6, damage: 3 }`, the Skeleton King's guaranteed drop)
and the `bone_charm` (accessory: `bone_shrapnel`, slight `manaRegen`, +10 % `undeadDamage`) are crafted,
and `visual-examples/bone-shrapnel.json` (`VOXEL_TIME=147`) films the sharpened burst. The blade's `entityDamage` is set so
its damage per second matches the silver sword's (one step above the bronze the next zone is made for) while each swing hits less (`WeaponPace`, the slice combo's and the sword
chain's real swing lengths and powers). **Bone spikes** (PR-8): a fragment that
hits no one comes down where it struck the terrain, or on the ground under it when it ran out of life in the air, as a
stuck `bone` drop (`BoneSpikes`, owned by `BoneShrapnel`, authoritative only; the drop renderer, saves and the wire show
it), not collectable while it stands. A mob whose body touches it takes `ShrapnelConfig.SpikeDamage` at most once per
`SpikeHitCooldownSeconds`, credited to the striker; it never hurts a player, breaks after `SpikeDurability` damage or
crumbles after `SpikeLifeSeconds` (its drop removed either way), at most `MaxSpikes` standing.

**Called swarms (locusts and scarabs).** Two of the pharaoh's weapons call insects (`Simulation/Swarms`, tuning in
`SwarmConfig`): the Bow of the Eighth Plague (`plague_bow`, `bow.swarm`) a cloud of locusts that streams after its arrow, his
khopesh (`hitSwarm`) two or three scarabs beside whatever it hits. A `Swarm` is one body that stands for all its insects: it
follows its arrow (`Follow`), hunts, feeds and fades (`SwarmPhase`), steering straight at its goal and climbing what is in the
way, with no path. `SwarmManager` (owned by `World`, authoritative side) launches them, finds their prey and lands their bites.
- **Prey** (`SwarmPrey`): only mobs are ever looked at, so no player is bitten, whoever called it. Hostile mobs that are up and in
  sight within `HuntRadius` of where the arrow struck, the struck one first, then the next when it dies. A peaceful animal only
  when the caller's own weapon hit it; a tamed one never.
- **Bites**: each insect bites `BitesEach` times for `BiteDamage`, a swarm's bites summed into one wound every `BiteGapSeconds`
  (`MobStrikes.Bite`): credited to the caller, judged as coming from where the blow or shot came from, with no shove, and the mob
  cries out at most every `BiteSoundGapSeconds`. The same caller's scarabs on one mob are one swarm.
- **Caps**: `MaxPerPlayer` insects a caller and `MaxInWorld` in all; what is over is not called. They are no mobs: they count for
  no spawn cap, cannot be hit, drop nothing and are not saved.
- **Shown** on every side from the few numbers of a `SwarmView` (`SwarmBoard`): `Particles/Swarms/SwarmFlock` makes up each insect's
  own flight or crawl and plays the buzz at the cloud (`locust_buzz`), `SwarmPass` draws them instanced. No shadows.
`SwarmManagerTests` holds the caps and who is never bitten; `visual-examples/swarm-weapons.json` (`VOXEL_TIME=147`) films it.

**Chests (I-4).** A block with a `chest` object (`slots`, `skin`, optional `loot`; `BlockType.Chest`) is a chest block entity kept by
`ChestManager` (`Simulation/Chests/`, owned by `World`, saved in `stations.json` as `Chests`). Its `ChestState` is created on
first use (`ChestManager.Open`, a break): a ruin chest (`ruin_chest_*`; the underground one rolls the table of its cave biome, see "Structure templates and ruins") then rolls its loot table with
`ChestLoot.Materialize` from the hash of its cell and the world seed, so a chest nobody touched holds no state and is never
saved. Only a chest generation made rolls: every chunk's fill ends by sealing each chest with a loot table it holds
(`WorldGen/Structures/LootChestSeal`, `ChestProfile.SealedBit`, state bit 7), and `ChestProfile.TableFor` names no table
for an unsealed one, so a loot chest a player places (from the creative catalog, or one mined out of a ruin, since every
breakable loot chest drops itself) is an empty chest. A save's restore seals the loot chests no player placed
(`ChunkRestore`, by the saved player-placed cells), so a world saved before the seal keeps its loot (`ChestTests`,
`LootChestSealTests`, the placed case in `ChestServerTests`; `visual-examples/placed-loot-chest.json`, `VOXEL_TIME=147`). An optional `chest.tiers` list of loot tables instead of `loot` (validated at load; the two are exclusive) makes a
**tiered chest** (the battle tower's `tower_chest`): its tier is state bits 2-6 (`ChestProfile.TierShift`/`TierState`/`TierOf`,
bits 0-1 being the facing) and `ChestProfile.TableFor(state)` picks the table, clamped to the last entry. An optional `chest.lock` (an `item/` name of a
loaded item, `ChestProfile.LockKey`) makes a **locked chest** (the volcano dungeon's `volcanic_chest`): it is unlocked
exactly when its `ChestState` exists, and only a sealed one is locked (a placed one opens empty for anyone). `ChestAccess.TryOpen(..., opener)`
takes one key from the opener's inventory on the first opening and refuses (null, taking nothing) without one, in
singleplayer (`ChestInput.Open`) and on the server (`ChestSessions.OnOpen`, which resends the inventory) alike; once open it
opens for anyone. A refusal toasts `ChestAccess.LockedMessage` and plays the lid's rattle (`ChestLids.Wobble`); a client,
which keeps no chest state, does so on the server's closed answer when it holds no key (`ClientSession.ApplyChestContents`),
so no wire change. The volcanic chest's last three tiers are its depth tiers' `*_heart` twins, which add a guaranteed
`ember_heart` (one chest per volcano, see "Charred" under "Biomes"; `LockedChestTests` holds that a heart tier always
holds one and a plain tier only sometimes). Every locked chest is `unbreakable`, since breaking spills a chest (`LockedChestTests`,
`ChestServerTests.ALockedChestRefusesAKeylessPlayerAndTakesOneKeyFromItsFirstOpener`).
**Chest upgrades.** Better chests are never crafted: an upgrade kit (`items/tools/<metal>_chest_kit.json`, `use.action`
`upgrade_chest`) turns the chest it is used on into the next one where it stands. `use.from` lists the chests it works on and
`use.block` the chest it makes, so the ladder is data: wooden (18 slots), copper (24), then bronze (32) or pewter (30), iron
(42) from either, steel (54), then rimesteel (66) or magmasteel (80, it glows). A kit on any other chest does nothing but
toast which chest it needs, so no tier is skipped; loot chests take none. `ChestUpgradeInteraction`
(`Interaction/Upgrades`) claims the click before the chest opens, swaps the block through `BlockInteractions.ReplaceCell`
(facing kept), grows its `ChestState` in place (`Grow`: everything stays in its slot, and whoever has it open is sent the new
slots) and spends the kit, one per press. A client claims the click and its server does the rest. A saved chest with fewer
slots than its block grows when it is next opened (`ChestManager.GetOrCreate`).
(`ChestServerTests.AKitUpgradesOnlyTheChestBelowItAndLosesNothingInIt`; `visual-examples/chest-upgrades.json`, `VOXEL_TIME=147`.)
**Barred chests.** A loot chest in a part of its structure nobody is meant to reach yet (a creative player's noclip gets
there) neither opens nor breaks. One question answers both, `ChunkManager.IsChestBarred(x, y, z)`: a sealed chest
(`ChestProfile.IsSealed`, so never one a player placed) where the world's `ChunkManager.ChestLock` holds.
`ChunkManager.IsUnbreakableAt` asks it, and with it mining, creative breaks, blasts, fire and the red look label;
`ChestAccess.TryOpen` and `ChestManager.Open` ask it too, so no hand, pipe or machine gets in. The lock is
`SiteLocks.ChestsOf`, set by `World`: a battle tower's chest until its floor is open (`TowerRules.ChestBarred`), a Lost
Garden's until every gate on the way to it has opened (`GardenManager.IsChestBarred`), a pyramid's treasury chest until its
pharaoh falls. The volcano's are `unbreakable` and locked anyway. Clients ask the same rules of what the station snapshot
told them, so nothing new is on the wire: `ChestInput.Open` rattles the chest and toasts `ChestAccess.BarredMessage` at once,
connected or not (`ChestTargets.Refuse`, which a locked chest's refusal uses as well). `TowerManagerTests`,
`GardenManagerTests`, `PyramidManagerTests`, `ChestServerTests.AChestOnATowerFloorThatIsNotOpenIsRefusedByTheServerUntilItIs`.
`ChestLoot.Materialize(profile, state, cell, seed)` and `ChestManager.NotifyBlockRemoved(..., removedState, ...)` take the
cell's state (`BlockEditor` passes `brokenState`, `Open` reads it), so opening and breaking unopened agree. A slot is a
stackable or one component-preserving instance (`ChestSlot`, `ItemStack.CloneAs`); accepted restored misc instances use
the room of the tab that lists them, while ordinary misc items remain stackable. Moves are
`ChestTransfer` (conserving, merging up to `ChestConfig.MaxStack`) behind `ChestAccess.Apply`, the same in singleplayer and on
the server. A break and the stale sweep spill the contents as drops (instances retain their components there). Over the wire
(protocol 20) the client sends `ChestOpen`/`ChestMove`/`ChestClose` and gets a per-player `ChestContents`; since protocol 166
the open and the contents name a `ChestTarget` (a chest block's cell, or a chest cart, see "Chest cart" in `railway.md`), the
reach of either judged by `ChestTargets`; `ChestSessions`
(server) judges each move against that player's open chest and reach, tells every viewer, and closes the chest when it is
broken or out of reach; once a pump (`ChestSessions.Tick`) a viewed chest whose `ChestState.Version` moved since it was
last sent (a change no viewer's move made) goes to its viewers again, so every open panel shows the truth. STACK TO NEARBY
CHESTS in the [E] panel's title row (`InventoryPanelLayout.StackButton`, `ChestInput.StackNearby`) quick-stacks into every
used chest within `ChestConfig.NearbyBlocks` of the eye, the nearest first (`NearbyChests`; an unopened loot or locked chest
holds no state and is left alone, chest carts take no part), and toasts what moved; a client sends `ChestStackNearby`
(protocol 182) and the server does the same. Right-clicking a chest is a `RightClickOutcome.Container` claim whatever is in hand (sneak places a held block against it instead);
`ChestInput` (owned by `InventoryPanelInput`) opens the `ChestView` card (`UI/Chest/`, `ChestCardRenderer`) beside the [E] list,
whose rows then deposit (one unit, with shift the whole stack, with ctrl the amount popup asks how many) while the card's rows withdraw (the same), and whose LOOT ALL and QUICK STACK buttons (`ChestMoveKind.LootAll`/`QuickStack`, `ChestTransfer.LootAll`/`QuickStack`: take everything that fits, or deposit every stackable whose id the chest already holds) sit under the search field (its query stays for the next chest opened, `ChestView.Search`, client-side only; a lantern's fuel search is its own and starts empty); the card lists its rows by name like the [E] list (`ChestView.Rows`: only the list is sorted, never the slots); they wear the same
`RarityStyle` chrome, accent bar and name color as the [E] rows (see "Rarity chrome"). The chest card takes the right side
of the panel, so the preview, equipment card and crafting list are neither drawn nor clicked while it is up. Drag and drop (`RowDragInput`, the same `RowDrag` as the [E] list): a press on a chest row lifts it (`RowDrag.FromChestSlot`), and released on the inventory panel it withdraws the whole slot (`ChestInput.Withdraw(.., 0)`), while released on a hotbar slot it withdraws the slot and shows it there (`ChestMoveKind.WithdrawToHotbar`, one move so a server does both; nothing else is auto-equipped); a listed row released on the chest card deposits what it names (its whole stack, or the tool or gear instance). A chest row released on the chest card itself, or outside the panel, changes nothing. `ChestTests`, `TowerChestTests`, `ChestServerTests`;
`visual-examples/chests.json` (`VOXEL_TIME=147`, with the `setblock`, `chest`, `chestrow` and `chestwobble` ops).

**Creative deposits.** With a chest (block, cart or mount) open, a creative player's list is still the catalog, and its rows deposit by
the same gestures: a click one unit, shift or a drag all the player owns of it (one full chest stack, `ChestConfig.MaxStack`, when it
owns none), ctrl the amount popup up to at least a full stack; a tool or gear kind's row puts in one new piece and an instance row
that instance. The row's +1/+10/+100/X buttons keep acting on the inventory. A catalog row sends `ChestMoveKind.CreativeDeposit`
(protocol 270, `ChestTransfer.CreativeDeposit`): owned units go in first, the rest is made in the chest, never in the
inventory, and what does not fit is neither made nor taken. `ChestAccess.Apply` refuses it unless the player is creative on the side
that judges the move (`ServerPlayer.Creative`). `ChestServerTests`; `visual-examples/creative-chest.json` (the `panelinput` op).

**The amount popup.** A ctrl-click on a chest (or lantern) row or, with one open, on an inventory row of a stackable, and
Ctrl+Q over an item in the [E] panel, or a ctrl-click on a crafting row, open one shared "how many?" popup beside the pointer (`AmountMenuInput`, owned by
`InventoryPanelInput`; its GL-free state and layout `UI/AmountMenu/AmountMenuView`/`AmountMenuLayout`, drawn by
`AmountMenuRenderer` over the panel and the hotbar): the item's icon, name and total, a slider, the count field, 1 / HALF /
ALL, CANCEL and TAKE / DEPOSIT / THROW / MAKE with the count. It opens on the whole stack (a craft on one), so Enter moves all
of it, as a shift-click (and Shift+Q) does without asking (`StackShares.Of`: either Shift or Ctrl key counts, shift wins
over ctrl, neither means one unit). In the world Ctrl+Q still throws the whole held stack, Shift being the sprint there.
In the popup, digits typed replace and then build the count, the wheel and the arrows step it by one (shift + wheel and
PageUp/PageDown by ten), Home/End pick one and all, Enter confirms, Escape or a click outside cancels. Its count is always
within 1 and what is there now and follows it every frame (a pickup, a viewer's move, the server's answer); it closes when
the item runs out, the chest closes or the panel closes. A single unit, a tool or a piece of gear never asks: it moves or is
thrown at once. The mouse and keys are `AmountMenuControl`, which the orb table's screen's own popup shares
(`OrbTableAmountInput`). While it is up it is the [E] panel's keyboard focus (`InventoryFocus.AmountMenu`), so the number keys, Q, E
and Tab rest and every click, release and wheel goes to it. The count is only a request: a chest move carries it
(`ChestMove.Count`, no longer cut to one chest stack by `ChestNetCodec`) and the `DropItem` intent carries it as an int
(protocol 186); the server moves or throws at most what is really there and what fits (`ChestTransfer`,
`ThrowAction.ThrowItem`). `ChestServerTests` (a chosen amount, asking for more, a full side),
`ListedThrowServerTests`; `visual-examples/amount-menu.json` (`VOXEL_TIME=147`, the `amount` op).

**Pools, tabs and room.** Two questions about an id have two answers. `Inventory.CategoryOf` is its storage: a counted stack
(Blocks, Misc) or separate instances (Tools, Gear) for whatever carries a state of its own. `Inventory.RoomOf` is the tab that
lists it (`InventoryTabs.TabOf` is the same call) and whose cap it counts against (`ToolCapacity`, 32; blocks and materials 2048
each), read from `Item.TabCategory`: a pickaxe is a counted stack in the Tools tab, each unit taking one of its places, and a
lantern an instance in the Blocks tab. Which items are tools is a rule over their JSON, see `toolsTab` in
`content-blocks-items.md`. Everything that asks whether something fits asks `RoomOf`, `RoomFor` or `CanAccept` (pickups, chests,
crafting through `InventoryCrafting.HasRoom`, bait, orbs, the server's intents), so the count on a tab is always that of its rows;
`CategoryOf` only says how to store. An inventory saved when more fitted (60 stacked pickaxes) loads whole and takes no more
until there is room: the import bounds each room's stacks and instances separately, only against an edited file. The rule
came with protocol 206, since an older client would cut the snapshot to its own caps. `InventoryRoomTests`,
`visual-examples/tools-tab.json`.

**Lantern fuel.** `Simulation/Lanterns/` owns the individual `LanternComponent`, eight-slot list storage and
fuel clock. Right-click a placed lantern to open it; crouch-right-click it to pick it up (a full Blocks tab leaves
it untouched). Both this pickup and ordinary dropped-lantern collection equip the new instance into the selected
empty hotbar slot, otherwise the first empty slot, otherwise inventory only; occupied slots and the current selection
are preserved, including on the authoritative server. That pickup takes precedence over a held lantern. Otherwise crouch-right-click opens the selected
lantern anywhere; an ordinary click in air opens it, and a click at another block keeps that block's usual
interaction/placement precedence. The shared chest card draws the list; inventory rows deposit one unit (all with
Shift, Ctrl asks how many), rows on the card withdraw. While this card is open even creative players browse their owned inventory;
grant Eternal Everfuel (`items/ores/everfuel.json`) in the ordinary creative catalog first. `lantern_fuel` admits coal,
slimeballs and Eternal Everfuel; `lantern_quarter_fuel` selects the quarter duration, `lantern_endless_fuel` the
non-consuming override (the eternal and the fragile everfuel; `LanternState.Holds` lets a save or the wire carry both).

**Fragile everfuel.** A lantern cell with no `LanternManager` entry was generated (a structure's lantern: the waystone
pavilion's, the battle tower's floors and stairwell doorways). The authoritative world stocks it with one
`fragile_everfuel` (`FragileFuel.Stocked`) the first time it opens it or a sweep finds it (`LanternManager.StockUnclaimed`,
every `LanternConfig.StockSweepSeconds` over the newly loaded chunks of the `SweptChunks` index); a
player's placed lantern always has its entry, so it is never stocked, and an emptied one keeps its (empty) entry, so it
is never stocked again. The fuel burns like Eternal Everfuel but is in the `vanishes_when_moved` tag: a withdraw deletes
it instead of moving it (`ChestTransfer.Withdraw`, so any container), and `LanternManager.Take` (the lantern lifted,
broken, blasted or swept away) strips it (`FragileFuel.Strip`). No recipe or loot makes it, and the deposit rule
(`lantern_fuel`) refuses it, so a survival player never owns one. Worldgen writes the lantern burning, and one written dark
(an older save's) becomes its lit block once stocked. `LanternTests`, `ChestServerTests`.

A lantern spends a stored lump only when its current burn is exhausted. Existing coal `fuel.burnSeconds` is reused
(60 seconds in current data), so slime lasts 15 seconds; `LanternConfig.SlimeDurationShare` owns the ratio.
An endless fuel freezes the current burn and consumes neither stored fuel nor itself. Only the selected held lantern of a
living player and loaded placed lanterns advance; unselected, chest-stored, dropped and unloaded lanterns pause,
including across restarts. Hotbar moves preserve the same instance and fuel; moving it out of the selected slot
closes its held fuel session, and clearing its new slot leaves the instance in the inventory. Placement transfers
the instance even in creative, so it never duplicates its contents.
The tooltip and the held/placed storage card above Search fuel read the same current burn fraction (empty at zero,
full with an everfuel); stored reserves remain in the list. `lantern-followup.json` covers these card states and ground pickup.
Held emissive blocks such as torches and active lanterns use `AmbientEffects.LightCells`, separate from flame
particle emitters. Each is a `FireLight`: a held block takes its own `light.color` and `light.emission` (relative to a
torch's 14), lanterns and fires the warm default. Remote held id and light status come from the server's own inventory.

**Chest model and lid.** In the world a chest is no part of its chunk's mesh: the mesher records each chest cell
(`ChunkMeshData.ChestCells` -> `Chunk.ChestCells`, the chunks holding one in `ChunkManager.ChestChunks`) and `ChestPasses`
draws it from its Blockbench model: its own when the block names one (`chest.model`, below), else the shared one, `assets/models/block/chest.bbmodel` (`ChestModel`, parsed at content load:
the groups `Base` and `Lid`, the lid hinged along its back edge and carrying the latch, and the clips `open` (hold),
`close` and `wobble`; a missing group or clip fails the load naming the file). It is turned to the cell's facing exactly
as the static block model is (`ChestModel.Root`, the state's low two bits), lit by one light sample and cast into the near
shadow cascade; it is not drawn in the water mirror. Chests on the shared model differ only in their skin: `chest.skin` (required, checked at
load) names a PNG under `assets/textures/chests/` laid out like the model's own texture (128 x 128 over 64 x 64 UV units,
two texels per model pixel like a block tile). The model embeds the wooden skin, which is what Blockbench and DevStudio
show. The JSON `models/block/chest.json` stays the block's static twin (the inventory icon, the held block, drops
and break particles). The static model simplifies the animated chest's raised feet, lock and side pulls.
**A chest with a model of its own** names it in `chest.model`, a `.bbmodel` under `models/block/` with the same two groups; the
shared clips turn its lid about its own hinge (`ChestModel.RigOf`). The upgrade ladder's seven chests are such models:
`tools/chest_upgrade_designs.py` lists their boxes and materials (over `tools/chest_model_kit.py`), and
`tools/generate-chest-models.py` writes from them the model, its skin, the static twin `models/block/chest_<name>.json` with its
tiles, and the kit's sprite.
Every chest block has a skin of its own. Those of one place are designs in `tools/chest_designs.py` (material, binding,
emblem, dressing). `tools/generate-chest-textures.py` writes the skins, updates the embedded wooden skin and cuts the six static face tiles
from each skin at two texels per model unit.
**A chest is open while it has at least one viewer** (`ChestLids`, GL-free, owned by `World`): its lid plays `open` the
moment its viewers go above zero and holds the last frame, and plays `close` the moment they drop back to zero; a lid
turned around mid-swing picks the other clip up at the matching point instead of its first frame. Each swing that starts raises `ChestLids.LidStarted` (true for open), which `World` wires to `World.Sounds` as the `chest_open` / `chest_close` sfx groups (`SfxLibrary`) played at the chest; the rattle (`ChestLids.Rattled`) plays `chest_locked` the same way, and the server world stays silent (each client sounds the lids it sees move). The viewers are the
local player's own panel (`ChestView.OpenCell`, handed to `ChestLids.Update`, so singleplayer and a client's own chest
answer at once) and, in multiplayer, every chest some player has open: `ChestSessions.Tick` hands those cells to the
server world's `ChestLids.SetViewed`, they ride the end of every `StationState` frame (protocol 38, which also keeps the
frames coming while a chest is open) and a client reads them back in `ClientMirror.ApplyNetworkStations`. Nothing is
saved: every lid is shut after a load. `ChestLids.Wobble(x, y, z)` plays the `wobble` clip, a locked chest's rattle (the
body rocks, the lid jumps against its latch), on a shut and resting chest only: a barred chest and a locked one refusing a keyless opener
plays it (see the lock above), and the `chestwobble` scenario op and DevStudio's Chest entry show it on demand. A lid is posed by `ClipPose`
(one clip at one time, no blending) through `RigPose` (see "Entity animation").
The `lid-` shots of
`visual-examples/chests.json`.

**Waystones (W-1..W-3, plans/WAYSTONES.md).** A block with `"waystone": true` (`BlockType.Waystone`; the four
`waystone_<realm>` blocks: surface, underground, hell, sky, on the shared `block/waystone` model) is a teleport point. A waystone stands two cells tall: the `waystone_<realm>` block is
its lower half (plinth and the foot of the rune shaft) and names `waystone_<realm>_upper` (the shaft's top, cap and point, on
`block/waystone_upper`, no `waystone` flag) as its `upperHalf`, so it is a `TallBlock` like the door: worldgen writes both,
mining either half takes both down and rolls the lower half's loot once. Each half's `hitbox` is its model's own boxes with
`collidesByHitbox`, so the outline and the raycast hug the obelisk, the body steps onto the plinth and stops at the shaft. The registry, the screens, the trip and the wire all key a
waystone by its lower cell: `WaystoneManager.TryGetWaystoneCell` maps either half to it (a right-click on either half opens it,
a break of either marks it lost once), and `WaystoneManager.IsWaystoneAt` holds only while both halves stand, so a lone half (a
blast's leftover, or a waystone saved before they were two cells tall: it reads as a remnant, lost to its discoverers, and
breaks like a door's orphan) is no waystone; `WaystoneArrival.StoneHeight` is where a traveler held on top stands. Worldgen-placed, and in the creative catalog (the lower half has an item, so a creative player places one anywhere and it works like a generated one; survival has no source for it)
Only a pickaxe breaks it and it crumbles into stone bricks (`loot/waystone.json`). `WaystoneManager` (`Simulation/Waystones/`, owned by `World` as
`World.Waystones`, authoritative worlds only, saved in `stations.json` as `Waystones`) keeps one `WaystoneRecord` per cell,
created on the first activation (`Discover`/`DiscoverFor`, `World.Waystones.DiscoverWaystoneFor`): a random `WaystoneNames.Generate`
name, set into the block's `waystoneName` pattern when it has one (the pyramid's "Tomb of {name}"), and the activator as first discoverer (`WaystoneManager.DiscovererOf`: the name slug, or `@local` for the local
player), the only one who may rename it (`TryRename`/`TryRenameFor`, `World.Waystones.RenameWaystoneFor`, sanitized to printable
ASCII within `WaystoneNames.MaxLength`). A break of either half (`BlockEditor.RemoveBlock`) or the sweep in `Update` (a blast
took either half) marks the record lost instead of forgetting it. Each player's discovered list is `Inventory.Waystones` (`DiscoveredWaystones`: cell plus
the name at discovery, with a `Version`), saved as `InventoryData.Waystones` (null in an older save) and carried by the
`InventoryState` snapshot; a server flags `InventoryChanged` when a discovery or rename changed it. `PlayerMana.Drain` and
`MoreThanHalf` are the teleport cost's halves.
Worldgen stands them in the shrine of a hanging terrace under some large sky islands (see "Waystone terrace" under "Strange islands"), beside ruins, one realm template each and the desert's own on the surface (`waystone_desert`; W-4, `WaystonePlacement`, see "Waystone satellites" under
"Structure templates and ruins"), in the shrine of an outpost that rolled one (see "What an outpost leads to" under
"Abandoned outposts"), and one in every desert pyramid's entry hall: the Sandstone Waystone (`waystone_pyramid`, see "The
waystone" under "Desert pyramids"), which has no item, is `siteLocked` like the pyramid round it (a client reads every
site-locked block as locked outside a conquered pyramid, so no player may carry one elsewhere) and
faces the way into the dungeon. The lower building of every jungle shrine holds one too: the Serpent Waystone (`waystone_jungle`, see
"Jungle shrines" in `layers-and-structures.md`), named "Shrine of ...", with no item either.
**The waystone screen and the trip (W-5, singleplayer).** A right-click on a waystone (`BlockInteractions.TryOpenWaystone`,
`RightClickOutcome.Waystone`) reaches `App/WaystoneInput`, which discovers it (`World.Waystones.DiscoverWaystoneFor`) and opens the
GL-free `WaystoneView` (`UI/Waystone/`, drawn by `WaystoneRenderer` in `UiPasses.RenderUI`, geometry and hit-tests in
`WaystoneLayout`): a waystone new to the player shows the **discovery popup** ("{name} has been discovered", CONFIRM, and
a pencil button, tooltip "Rename", only for its first discoverer), the pencil opens the **rename dialog** (a `TextFieldState` capped at
`WaystoneNames.MaxLength`, Enter or RENAME saves through `World.Waystones.RenameWaystoneFor`, Escape or CANCEL steps back to the page it
was opened from: the teleport list has the same pencil at the end of its title row),
and CONFIRM, or any later visit, shows the **teleport list**: the player's discovered waystones (`WaystoneRows.Build`: the
current one first and not selectable, then the standing ones nearest first, the lost ones last and greyed), each with its
realm tag (`WaystoneRealms.Classify`: hell under `HellTopY`, sky from `SkyIslandBottomY`, between them underground when it lies
`UndergroundDepthBlocks` under its column's surface from `ChunkManager.ColumnSource`) and its distance, a search field filtering
by name, a scroll list and a footer with the mana requirement (`WaystoneText.ManaLine`, red when unmet). The searched list is
shared with the map's waypoint list: `SearchListLayout` (geometry and hit-test), `SearchListState` (query, focus, scroll, the
name filter) and `SearchListRenderer`; the pencil is an `IconButtonRenderer` button (`ButtonIcon`, flat one-color glyphs under
`assets/textures/ui/icons/`, with a tooltip). The cursor is free and
the look frozen while it is up; E (when no field has focus) or Escape close it, and so do the pause menu, the death screen, a
world switch and leaving the waystone's reach or its block (`WaystoneTeleport.IsAtWaystone`, checked every frame). A row click
runs `World.Waystones.TeleportViaWaystone`: `WaystoneTeleport.TryPay` (the pure rule: not the current waystone, discovered, a registry row
that is not lost, mana strictly over half unless creative or flying, then `PlayerMana.Drain`), and on success
`WaystoneTravel.Begin` moves the camera over the destination at once (so the streaming focus follows) and holds it there each
frame, like the spawn settle, until the destination is loaded and meshed, then lands it on `WaystoneArrival.Find`'s spot (pure
over an `IArrivalCells` seam, `ChunkArrivalCells` on the live chunks: the nearest free two-cell standing spot within
`SearchRadius` columns and `SearchHeight` cells, a level spot beating a climb, facing away; on top of the waystone when nothing is
free or after `StreamingConfig.WaystoneArrivalTimeoutSeconds`; a waystone with a horizontal facing, the pyramid's, names a
look, `IArrivalCells.LookOf` read off its lower half's state by `ChunkArrivalCells`: then a spot beside or ahead of it along
the look beats one behind it, straight ahead beats beside, and the traveler faces along the look), then hands the spot to `PlayerArrival.BeginAt`, which lifts the
body out of anything it still overlaps; a landing never bills a fall (`LocalPlayer.ResetFall`).

**Arrival (spawn, respawn, `/tp`, waystone).** Physics reads an unloaded cell as air, so every jump across the world goes
through `PlayerArrival` (owned by `LocalPlayer.Arrival`, updated once a frame before the camera by `LocalPlayer.UpdateArrival`):
the camera is held at the destination (velocity zeroed, fall reset) until the cells of the 3x3 columns the body can reach are
loaded and the chunk under the feet is meshed (the mesh wait gives up after the waystone timeout; an unloaded destination holds
forever). `BeginSurface` (the first spawn) scans the spawn column down from above the tallest tree to the first height the body
collides at (`BodyCollision.BodyCollides`, so leaves and a thin snow pile are fallen through, never stood on) or the first water
surface; `BeginAt` (respawn at the respawn eye, the `/tp` command, a waystone landing) keeps the spot unless the body overlaps a
solid there, then climbs to the first free height and settles onto the floor. A sideways camera move while held (a scenario
teleport) cancels it. `PlayerArrivalTests`.
`WaystoneViewTests`,
`visual-examples/waystones-ui.json` (`VOXEL_TIME=147`).

**Waystone scrolls.** `item/papyrus_paper` is an empty scroll: a right-click with it on a waystone the player has
discovered (`bindsTo`, `Item.BindsToId`; `RightClickAction` asks `WaystoneScrolls.TryBind` before the screen opens) turns
one sheet into an `item/waystone_scroll` bound to that waystone, in the hand when it is free, and the screen stays shut. On
a waystone the player does not know the click discovers it as ever. A bound scroll (`WaystoneScrollComponent`: the cell
and the name it had, "Scroll to {name}", saved as `ToolData.Scroll`, so it moves through chests, drops and the inventory
snapshot like any instance) is read with a right-click anywhere (`use.action: "discover_waystone"`, `WaystoneScrollItem`,
`WaystoneScrolls.TryRead`): the waystone joins the reader's list under its current name without its chunk being loaded, and
the scroll leaves its `use.result`, the bare paper. One to a waystone the reader knows does nothing and is kept, and so is
one whose waystone is lost, with a toast. A creative player spends neither. Each scroll is an instance, but it counts
against the materials' room, not the tools' (`Inventory.RoomOf`). A client predicts both; the server's replay of the
`Use` decides, tells the reader by toast and resends the inventory (protocol 179). `WaystoneScrollItemTests`,
`WaystoneServerTests`.

**Waystones on a server (W-6, protocol 24).** The server is authoritative and the screens stay the client's. A connected
client's right-click on a waystone only raises its usual `Use` intent (`WaystoneInput.OpenFromStation` does nothing then): the
server's replay claims `RightClickOutcome.Waystone` and `WaystoneSessions.OnActivated` (`OpenGLTest.Server`) discovers it for
that player (`World.Waystones.DiscoverWaystoneFor` at `World.RightClick.LastWaystoneCell`), remembers it as the waystone the player stands at
(`ServerPlayer.AtWaystone`), and answers with the player's `WaystoneRows` and a `WaystoneOpened` (cell, name, may rename, new
to the player), which the client's `WaystoneMirror` (`ClientSession.Waystones`) hands to `WaystoneInput.Update` to open the
popup or the list. Each player's rows (`WaystoneNetRow`: the registry row of every waystone it discovered, with whether it may
rename it) are resent by `WaystoneSessions.Tick` whenever `WaystoneManager.Version` or its `DiscoveredWaystones.Version` moved
(`ServerPlayer.WaystoneRowsSent`), so they go out at join and a rename or a loss reaches everyone who knows the waystone
(`WaystoneManager.RefreshNames` brings the player's own list, which the map labels pins from, up to the new name with them); the
list reads the mirror instead of the client's empty registry. RENAME sends a `WaystoneRename(cell, name)`, which
`World.Waystones.RenameWaystoneFor` takes from the first discoverer only (sanitized), answered with the rows either way. A row click is
judged on the mirrored rows and pool first (`WaystoneTeleport.Judge`, so a refusal toasts its reason at once), then sent as a
`Waystone(cell)` world intent and the screen closes. The server (`WaystoneSessions.TripFor`; not operator gated, rate-limited,
editing no cell) refuses unless the player stands at the waystone it last activated (`IsAtWaystone` with its eye and
`World.InteractionReach`) and no trip is already waiting, then runs `WaystoneTeleport.TryPay` with the player's discovered list,
the registry row, `IsFree(creative, flying)` and its `PlayerHealth.Mana` (a spend marks `StatusDirty`, so the drained pool
reaches the client). An accepted trip moves the `ServerPlayer` over the destination (`WaystoneArrivalHold.HoldEye`, so its
streaming focus loads it) and issues a correction it never sends, so the client's states move nothing and are never judged
meanwhile; the held player is immune (`IsImmune`). Each pump `WaystoneArrivalHold.Step` retries `WaystoneArrival.Find` until no
cell it reads is unloaded (on top of the waystone past the timeout), then lands it: `ServerPlayer.Teleport` (the fall
forgotten), a fresh `PlayerCorrection` and the status. The client's `WaystoneMirror` remembers the trip's intent and, on the
correction that follows its accepted result, holds the camera there (`WaystoneTravel.BeginLanding`, ticked in `World.UpdateClient`) until its own streamed chunk there
is meshed, and lands facing by `WaystoneArrival.LandingYaw` off its own mirrored cells, the rule the server's spot faced by
(away from the waystone, or along its look; the yaw is not on the wire). `/tp` ends a waiting trip.
`WaystoneServerTests` (loopback), `WaystoneNetCodecTests`.

**Signs.** `block/sign` (3 planks and a branch make two, by hand) stands on a block's top facing whoever set it down, or
hangs on a side as `block/wall_sign`; any solid block holds it, a chest included. It is not a right-click activation: with a
sign in hand a crouched click places it on or against a block that would take the click itself (a chest, a station), the rule
every held block follows. A right-click with an empty main hand on a sign claims `RightClickOutcome.Sign`
(`SignInteraction.TryOpen`) and opens the edit screen (`SignInput`, `SignView`, `SignLayout`, `SignRenderer`): four fields of
16 characters, LEFT, CENTER and RIGHT over them for how the lines sit on the board (`SignAlign`, centered until picked),
Enter, Tab and Down for the next line, Shift+Tab and Up for the one before, DONE or Escape to write. The screen owns the
keyboard; walking out of reach, the sign going, death and the pause menu close it unwritten. `SignManager` (`World.Stations.Signs`)
keeps the lines and their alignment per cell (`SignWriting`), only for signs with something on them, cleaned by `SignText.Clean` (printable ASCII, cut, trimmed);
`TryWrite` asks for a living player within `World.InteractionReach` and a sign in the cell. Anyone may rewrite a sign. A
broken or unsupported sign loses its words; they are saved in `stations.json` (`Signs`). `SignTextRenderer` draws the writing
of the nearest 64 signs within 32 blocks flat on the board (`WorldTextBatch.AddFlat`), from the front only, in ink dark enough
to need no light. On a server the texts travel apart from the station snapshot (protocol 180, the alignment 181): `SignTexts` holds every written
sign and goes to a client at join and whenever `SignManager.Version` moved (`SignSessions`, `ServerPlayer.SignsSent`); DONE
sends `SignWrite(cell, writing)`, which the server puts through the same `TryWrite` and answers with the texts when it refuses.
Nothing is predicted. Tuning in `SignConfig`; tests `SignTests`, `SignServerTests`.

**Magnifying glass.** The `magnifying_glass` (`use.action: "filter_chests"`, crafted at a workbench) opens a chest search
wherever it is right-clicked (`RightClickOutcome.ChestFilter`; stations, doors and the like still take the click first, and a
chest opens only when the current search found it): `ChestFilterInput`, `UI/ChestFilter/`, `ChestFilterRenderer`. CONFIRM or
Enter searches for the typed name, CLEAR or an empty field ends the search, Escape leaves it as it was. While the glass is in
either hand, `ChestFilter` (`World.Openables.ChestFilter`) marks every chest within `ChestConfig.FilterBlocks` of the eye: one that holds
something whose name contains the term (`ChestSlot.IsNamed`, the chest card's own rule) is drawn gold (`GoldOf`), any other
(an unopened loot chest counts as no match) mildly dimmed (`LitShareOf`, down to `FilterDimmedLight`). `ChestPasses.RenderChests`
hands both to the world shader for the base and the lid (`RenderManager.SetDrawFilter`: `uGold`, `uLitShare`), which applies
them to the finished color, before the fog. The gold replaces what the lights made of the chest with `FilterGold` times the
texel's brightness over `FilterGoldFloor` and a fixed shade per face direction, and is divided by the eye adaptation's
exposure, so it is the same gold in the dark, by a torch and in daylight; the dimming scales the lit color as a whole, so no
nearby light cancels it. `visual-examples/magnifying-glass.json` (`VOXEL_TIME=147`, or 1494 for a night sky) films both kinds
in the open, in a sealed dark room and by a torch, with open lids. The matches are searched again every
`FilterIntervalSeconds`. A client knows no chest's contents, so it sends `ChestFilterTerm` and its server answers with
`ChestFilterMatches`, again whenever they change (`ChestFilterSessions`, protocol 183). Chest carts are not filtered. Tests:
the glass cases in `SignTests` and `ChestServerTests`.

**Quests (U-15).** Quests are data: `assets/data/quests/<id>.json`, one file per quest (`QuestDefinition`), loaded last
in `ContentRegistry.Load` by `QuestLoader` into `QuestRegistry.Book` (a `QuestBook` of compiled `QuestType`s). A quest's id
is its file name (saves and the wire name a quest by it; an `id` key in the file is never read). A quest has a `title`,
`description`, `icon` (a block or item, `item/`/`block/` prefix allowed, or `entity/<name>` to draw that entity's model in
its rest pose, `EntityIconRenderer` laid out by `EntityIconLayout`), `page` (a page id, below), `pos` (`[x, y]` grid steps on that page),
`gateways` (optional: `{ "<page>": [x, y] }`, the other pages it also stands on),
`parents` (quest ids), `shape` (`hex` or `circle`; default hex for a quest with no
parents, circle otherwise), `reveal` (when the quest shows in the book as a locked preview before it unlocks:
`unlocked`, the default, not before; `always`; `anyParentShown` or `allParentsShown`, while one or every parent shows, done
or not; `anyParentDone`, once one parent is done; `anyParentDoneAllShown`, once one is done and every other shows;
`QuestReveal`, worked out by `QuestLog.IsVisible` from the parents' state and memoized until a completion changes; a preview still unlocks, and makes progress, only by its `unlock` mode), `unlock` (when the quest shows its details and
makes progress, so it can be earned: `allParentsDone`, the default, `anyParentDone` or `always`; `QuestUnlock`, read by
`QuestLog.IsUnlocked`, so the progress gate, the unlock cascade's held-item check, the preview state and EQUIP all follow
it, `QuestUnlockTests`; `torches` unlocks on either parent), `readable` (default true; false hides the requirement list until it is complete), `mystery` (default false; true draws its locked preview
nameless: a bare "?" node with no icon and "???" for its title in the details panel and in a child's parent list,
`QuestLog.IsMystery`, until it unlocks; `bellows`, Hot Air, shows so once either of its parents is done, `reveal:
anyParentDone`, and unlocks with both), `anyOf` (default false; true completes the
quest once any one requirement is met instead of all) and `requirements`, each `{ "type": obtain|craft|break|place|build|kill|quench|tame|ride|waystone|learn|bind|discover|selfcast,
"item"|"block"|"entity": name, "count": n }` (count default 1; a `build` names a multiblock anchor block,
such as `mud_brick_kiln`, `alloy_furnace`, `coke_oven` or `bloomery`, the loader refusing any other block; `tame` and `ride` name an
entity that can be tamed or ridden, or none for any animal, and count each feeding that tamed (`TamingInteraction` -> `QuestLog.OnTamed`) and each
ride the authoritative side granted (`Rides.TryMount` -> `QuestLog.OnRode`); `waystone` takes only a count and reads how many waystones the player has
discovered, reread when one joins the list (`DiscoveredWaystones.Added`) and when the quest unlocks; `learn`, `bind`, `discover` and `selfcast` are the spell circles' and take only a count: a learn reads how many base aspects the player's `ArcanaStudy` knows and a discover how many spells it has first cast, both reread when the study gains one and when the quest unlocks, a bind counts each bind the authoritative side accepted, `QuestLog.OnCircleBound`, and a selfcast each accepted cast on yourself, `QuestLog.OnSelfCast`; the `circle_*` quests lead from the Codex Arcana through an alembic and an orb to a first cast and on to a first cast on yourself (`circle_self`), `QuestCircleTests`). An obtain or craft requirement may name a `tag` (a
`data/tags` file, optional `label` for its display name) instead of an `item`: any member counts and an obtain sums the held
counts across them (`copper_tin_casts` for the first-pour quest). The loader refuses, naming the file, a duplicate or blank id, an unknown or repeated parent, a parent cycle, an unknown or
missing page, a gateway to the quest's own page, a parent that does not stand on the quest's own page, an unknown
icon, item, block or entity, a count below 1, a bad shape, type or position, and a quest with no requirements
(`QuestLoaderTests`, which also proves every shipped quest can unlock).

**Pages.** The book is split into pages, one file each: `assets/data/quests/pages/<id>.json` (`QuestPageDefinition`: `name`,
`order` in the list, `icon` like a quest's), compiled by `QuestPageCompiler` into `QuestBook.Pages`; a book without page
files (the tests' small ones) is one page that nothing has to name. Shipped: `starting_out` (survival, farming, food), `adventure`
(the tower, the found maps and their bosses, minibosses, mounts, waystones, the frost, hell and the sky), `metalworks` (metal and leather), `machines` (the primitive machines) and `arcana`. A quest belongs to one page
and may stand on others too: a **gateway** (`gateways`), one quest with one state and one completion, with a place of its own
on each page (`QuestType.Places`, `PlaceOn(page)`), drawn `QuestConfig.GatewayScale` times larger, with a sign of the page it
leads to (`LeadsTo`). A line is only ever drawn between two quests of the open page: every parent must stand on its child's own page,
at home or as a gateway, which the loader enforces. The shipped gateways are `ore_chunk` and `quern` (starting out ->
metalworks), `tame` (starting out -> adventure), `spider` (adventure -> starting out), `alloy_crucible` and `kings_jaw` (adventure -> metalworks), `metal_plate`, `anvil`, `saw_bench` and `steel_parts` (metalworks -> machines),
`leather` (metalworks -> arcana) and `field_guide` (starting out -> arcana).

A page's headings are
**labels**, free text placed anywhere, one per file in `assets/data/quests/labels/<name>.json` (`QuestLabelDefinition`:
`text`, which may hold line breaks, `page`, `pos`, `size` small/medium/large, default medium, and `color`
gray/white/gold/green/red/blue, default gray; the loader refuses blank text or an unknown size or color, naming the file).
`QuestBookRenderer.DrawGraph` draws them under the edges and nodes, each line centered, scaled with the zoom
(`QuestLabelStyle`). DevStudio's QUESTS tab edits and saves these files
visually (see "DevStudio" in `dev-tools.md`).
The **Metalworks** branch (page `metalworks`) follows the station chain (the `campfire` quest in Survival, then the potter's table, the kiln, fire bricks and
coke, the smeltery and its faucet, the bloomery and bellows, the anvil and steel, one `build` quest per structure), each
gated furnace behind the quest for its found part along the ladder: `skeletons` (the tower) -> `alloy_crucible` ->
`alloy_furnace` -> `bronze` -> `bronze_kit` -> `trex_windpipe` (the T-rex) and `coke_oven` -> `coke` -> `bloomery` -> `iron`, and `bronze_kit` ->
`sealed_retort` (the pyramid, before the jungle), which with `iron` leads to `steel_bloom`; `anvil` follows `bronze`, `chain_mail` (bronze chain and a bronze tunic)
the anvil, and `trip_hammer` the water wheel and the anvil. The **Leatherworking** branch (the same page, `labels/leatherworking.json`)
the leather steps, its `leather` quest a parent of the bellows, and `centipede_leather` (obtain it and cut a
centipede tunic) after the barrel. The **Machines** branch (page `machines`, `labels/machines.json`) leaves the bronze kit for the handsaw, sets it on a workbench
(`saw_bench`, a sawn plank; the wooden shield hangs off it) and climbs the power tiers (crank, water wheel, gearbox, windmill, ore washer, stamp mill), with the wirecutter (laid on the bench), spring coiler and cutter on a line of their own from the crank
(the stamp mill needs the coiler's springs), then from the steel tools through the
steel parts to the sawmill, mechanical bellows, pipes, assembler and steam; the `workbench` quest sits in Survival, and `kings_jaw` (obtain the King's Jaw) follows `skeleton_king`.
On the electric line `insulated_wire` (from the assembler) comes before `dynamo`, which is wound with it.

On the **Adventure** page the bosses behind a found map (`broodmother`, `pharaoh`, `magma_elemental`) are `unlock: always`, so beating one without its
map still counts, and the Lost Garden's two are `mystery` until its map is found. The wiki's hand-written guides `wiki/game/metalworking.md` and `wiki/game/leatherworking.md` walk the same steps
and name each step's quests, so a renamed or moved quest is renamed there too.

The rules are `QuestLog`'s (GL-free, one per player; `QuestLogTests`):
- a quest is **unlocked** once every parent is complete (a root always is); the book shows complete and unlocked quests only,
  and an edge only between two shown quests;
- only an unlocked, open quest makes progress; one event never also counts for a quest it just unlocked;
- `obtain` reads the held count **only when an item is gained**: `Inventory.Gained` (raised by `Add` and `AddInstance`,
  never by `Import`) feeds `QuestLog.OnGained` once the log is `Bind`-ed; when a quest unlocks, its obtain requirements check
  what is already held once (this can cascade). Nothing polls the inventory;
- the **Arcana** branch (page `arcana`, label `labels/arcana.json`) starts at crafting the Codex Arcana (`codex_arcana`): the `circle_*`
  quests above it, and the wooden staff, the spell table and the crystal staff (`arcana_*`) below;
- `craft` counts results through `Inventory.Crafted` (the crafting list's `TryCraft`), and directly through
  `QuestLog.OnCrafted` the last hit of any work station (`BlockInteractions.WorkStationHit`'s `quests`, passed by
  `LeftClickAction` and the server's `IntentReplay.HammerFor`: a forged head, a scraped hide, a cut leather piece) and flour
  wetted into dough (`QuenchInteraction`); `quench` counts the cold pieces of hot metal the player threw into water
  (`HotMetalQuench` -> `QuestLog.OnQuenched`); `build` counts a hand-pressed multiblock (`TryConvertMultiblockByHand` ->
  `QuestLog.OnBuilt`, the anchor id); `break` counts the mined cell only (`LeftClickAction.BreakMined`, `World.Actions.BreakBlockFor` on a server; never the
  torches and pebbles it held up); `place` counts the selected block (before a wall mount renames it) in
  `BlockPlacer.PlaceAgainstFace` and the item-use path (`WorldItemUse`); `kill` credits the striker of the blow that takes a
  mob from alive to dead (`MobStrikes.StrikeMob`, `World.Accounts.QuestsOf(PlayerHealth)`);
- a quest completes when every requirement reached its count, raising `Completed` once.

The break, place and craft hooks read `PlayerContext.Quests`, which is null where nothing is authoritative (a client's mirror,
the server's own camera), so a prediction never progresses a quest; a client's inventory is never bound. Singleplayer:
`LocalPlayer.Quests`, bound by `World` after the saved player and any starter kit are in (so the kit completes nothing).
Server: `ServerPlayer.Quests`, imported and bound in `Restore` (after the kit); a change sets `QuestLog.Changed` and
`PlayerSessions.SendChangedQuests` sends the player its whole state (`NetMessage.QuestState`, protocol 51, `QuestStateCodec`),
also on join. The client's `LocalPlayer.ApplyQuestSnapshot` toasts each quest the snapshot newly completes (not on the first
snapshot after joining) and imports it (`ServerPlayerQuestTests`). Progress persists as `PlayerSaveData.Quests`
(`QuestSaveData`: completed ids and per-quest counts by id; an unknown id is dropped with a warning).

**The quest book ([P]).** `QuestBookInput` (owned by `GameplayInput`) opens it from a clean play state (no chat, pause menu,
death screen or other panel); P, E and Escape close it, and it counts as a panel (`PanelOpen`): the cursor is free, the look
frozen, the hotbar and the world's clicks stand aside. A left press that travels `QuestConfig.DragThreshold` pans, a release
that never traveled clicks the quest under the pointer: its details show, and a gateway opens the page it leads to, centered
on its node there (`QuestBookView.Click`; a click on empty space clears the selection, one in the details panel keeps it), and the wheel zooms about the pointer (`QuestBookLayout.ZoomAbout`, clamped to
`QuestConfig.MinZoom..MaxZoom`). A page pans until its quests are just out of sight and no further: `QuestBookLayout.PageBox` is the
box round its shown quests out to the nodes' rims (its labels while it shows none), and `KeepInSight` stops the pan where that box
touches the edge of the canvas. `QuestBookView` holds to it on every drag, zoom, page change and jump, and `QuestBookInput` once a
frame for a resized window (`QuestPanningTests`; `visual-examples/quest-pan.json`, `VOXEL_TIME=147`). DevStudio's editor pans freely. In creative, Shift+left-click on a quest earns it and every quest it depends on (`QuestLog.ForceEarn`, each a real completion with its toast and unlock cascade) and Shift+right-click unearns it and every quest that depends on it (`QuestLog.ForceUnearn`); on a client the edit goes to the server as the `CreativeQuest` inventory intent, applied to that player's own log only when the server lets it be creative, and the log comes back as its `QuestState` (`QuestForceTests`).
**The page list** down the left edge (`QuestPageList`, drawn by `Widgets/QuestPageListRenderer`, shared with DevStudio) has a
row per page: icon, name, done / total of the quests that belong to it (`QuestPageStatus.Tally`; a gateway counts on its own
page only, so the rows add up to the header's tally) and a lamp while one of them is new: unlocked, open and not yet seen on
an open page. A click, the number keys, Up / PageUp and Down / PageDown change the page. Under the list a row names the equipped
quest; a click on it, on a completion toast (or P while one shows) or on an unfinished parent in a locked quest's details goes to that
quest: `QuestBookView.GoTo` opens its page and centers its node with the details showing. The open page, each page's pan and zoom and
the seen quests are the local player's `QuestViewData`, so they are where they were on the next open, and singleplayer saves
them in `QuestSaveData.View` (a save from before the pages keeps its equipped quest); a page never opened yet is framed to show
all of it. None of this goes over the wire: a client keeps its own. `QuestBookRenderer` (in
`UiPasses.RenderQuests`, after the HUD pass) draws an opaque grid backdrop, the edges between shown quests (green into a
complete quest), the hex or circle node frames (tinted by state, a check badge when complete, a gold ring when selected;
a locked preview, `QuestLog.IsPreview`, gets a dark frame, its icon shaded over and a "?", and its details panel shows only
"Locked" and the parents left to finish, "???" for one not shown yet, with no EQUIP) with the icon inside, the header
tally, the controls hint and, for the selected quest, the details panel: title, state, wrapped description and one row per
requirement (`QuestText.Line`, wrapped under itself when too long for the row, `have/count`, green when met; an `unlock`
row draws no item icon, so it never names an item to study). An open, readable quest shows an EQUIP button at the foot of the
panel (UNEQUIP when it is the equipped one). **The equipped quest** is `QuestViewData.Equipped` (one id, so one at a time,
saved with the view in singleplayer, per session on a client; no wire change): `QuestTracker` (GL-free,
`QuestTrackerTests`) holds the rules, and while playing `QuestBookRenderer.DrawTracker` (in `UiPasses.RenderQuests`, hidden
with the HUD and under the map screen) lists just its requirements (icon, line, `have/count`) under the minimap, no title or
description; a requirement line too long for its row wraps under itself in the body font and the row grows to fit, so
none is ever cut. A quest that completes is unequipped the next frame (`QuestTracker.Current` clears a stale id).

**The completion toast.** Each completion queues a card in `LocalPlayer.QuestToasts` (`QuestToastQueue`, one card at a time:
slide in `ToastSlideInSeconds`, hold `ToastHoldSeconds`, slide out `ToastSlideOutSeconds`), ticked in
both `World.Update` and `UpdateClient`; as each card starts, `quest_complete.wav` plays centered
(`SfxLibrary.QuestCompleteGroup`). The card (accent bar, node frame with the icon, "Quest Complete!", the title) is drawn
bottom-right by `QuestBookRenderer.DrawToast`, over the world or the book, hidden with the HUD.

**The Field Guide.** The early book (`items/tools/field_guide.json`, `use.action: "field_guide"`, by hand from 2 bark, 2 vine and a
branch; quest `field_guide`) that lists what its reader came to know, and that the Codex Arcana is made from. It is held,
posed and opened like the codex (`HeldBook.IsAny*`; `HeldBook.Is*` stays the codex alone, which is what scans), in bark covers.
Nothing is kept in the book: what is known lives in the player's `Inventory`, so a second copy, a lost one or the codex
shows the same pages.

- **What counts.** A block or item is known from the first time it is obtained or mined (`Inventory.Knows`, above), a
  creature from the first hit its player lands on it, by hand, spell or anything thrown or shot, blocked blows and pets
  included (`PlayerHealth.Struck`/`NoteStruck`, `Simulation/Discovery/CreatureDiscovery`, `Inventory.Creatures`, entity file names in
  `player.json`), and a multiblock once every block it is built of was obtained. All of it is decided on the authoritative
  side and rides the inventory snapshot. A save from before the lists counts what it holds.
- **A scan counts too** (`Simulation/Discovery/ScanDiscovery`, called by `BookScans.Complete` for every scan that stands, of
  something already studied as well): a creature as if hit, a block or item as if obtained, so it also counts toward a
  multiblock's blocks. A block without a page of its own opens the one the guide lists for it (`PageOf`): a multiblock's
  part its structure (whose page is then open whatever blocks were obtained), a wall torch or a lit lantern the block it is
  picked as, a standing vessel or a pebble pile its item, else the one thing its loot table can give (kelp, a crop's
  seeds, a stump's log); one that gives several things, or none, opens nothing. Moments have no page, and what the guide
  leaves out stays out. Everything studied in a save is noted as it loads (`SavedPlayerPools`).
- **The notice.** `UI/Guide/DiscoveryNotices`
  watches the sets and toasts "New: Stone", "New creature: Deer" or "New structure to build: Bloomery".
- **What is listed** (`GuideCatalog`, `GuideEntry`): the four `GuideSection`s, sorted by name. Blocks and items are what the
  creative catalog shows (`InventoryTabs.TabOf`) minus what its JSON keeps out (`"guide": false`, and loot chests); creatures
  are every kind but `ambient` and `fixture` ones; multiblocks are every anchor block (`BlockType.Multiblock`). The totals are
  these lists' lengths. An unknown thing is counted and never named, except multiblocks, which are listed gray.
- **An entry's page** (`GuideNotes.Describe`): the tooltip's text, equipment's numbers as bars (`GuideStats`, each against the
  best known thing of the same kind, so a bar never hints at what is still to be found), how it is made and which creatures
  leave it (`GuideSources`, unknown ingredients and creatures counted, not named), and in the codex the aspects of a studied
  thing and its deeper text (`GuideLore`, the `lore` field of block, item and entity files): it opens once the thing was
  scanned, and at once for a thing that carries no aspects.
- **A creature's foods** (`tame`, `TameSpec.Foods`): once researched (`GuideLore.IsResearched`, the same gate as the deeper
  text), its page lists every food, tag members included, as rows of two icons and names; before that only the foods its
  reader has held, and a line saying research tells the rest. With the codex in hand, the look-at label of a studied
  creature shows the food icons under its aspects (`LookAspects.Foods`), so they appear as the scan completes. Both are
  derived from the study a client already has.
- **A multiblock's page**: its use, its blocks' counts, the fitting it needs, and its blocks in 3D
  (`GuidePlanRenderer`, the block icons' own meshes from `BlockCubeCache`), all from `MultiblockPattern`, which reads the same
  JSON the converter builds by. It opens whole, the front turned a little aside and marked on the ground; the slider or the
  wheel sets the top layer shown, those under it stay, and a drag turns it (`PlanPose`: one scale for every pose, so it never
  leaves its room). A cell that may stay empty, the inside of a shell, holds its block at half size.
- **Show in world** (`Interaction/Ghosts/MultiblockGhost`, `World.Ghost`, `App/Book/GhostInput`, drawn by `GhostPass`): the
  book closes and the outline follows the block looked at; a right-click fixes that block as the front bottom left corner, the
  front toward the player. While it follows, every cell is an outline: pale for a missing block, green for a right one, red
  for another block in the way. Once fixed (`MultiblockGhost.LookOf`) a missing block shows as itself, translucent, a right
  one not at all, and only a wrong one, or a cell under a fluid, keeps its outline; a cell that may stay empty asks for
  nothing. `GhostBlocks` meshes the missing blocks with the chunk mesher (`GhostBlockGeometry`, `CellBatchMesher`) on a
  worker, again only when the set of them changes, outlined until the mesh is in. It draws them after the clouds in two
  sweeps, depth then color, so no inner or hidden ghost face shows, with a block-light floor and a share of a pale color no
  light touches (`HudConfig.GhostBlock*`), so they read at night and in caves. Opacity and that share are balanced against
  each other: less opaque, sunlit ground outshines a dark block, and more of the pale share washes it out by day. Judge both
  with `visual-examples/ghost-blocks.json`, at `VOXEL_TIME=147` and `1494`. The structure stays until
  the book is opened again, which turns to the structure's page with STOP SHOWING on it. It is this client's alone, never
  sent or saved, and only drawn while either hand holds either book.
- **State, layout, input, drawing**: `GuideView`, `GuideLayout`, `GuideInput` (through `BookInput`, which gives the search field the
  keyboard), `GuidePageRenderer`, `GuideEntryRenderer`, all inside the codex's menu (`BookMenuView.IsCodex`, tab `Guide`).

Tests: `DiscoveryTests`, `GuidePageTests`, `HeldBookTests`, `MultiblockGhostTests`,
`GhostBlockGeometryTests`, `BookScanServerTests`; film with `visual-examples/field-guide.json` and, for the scans,
`visual-examples/scan-discovery.json` (both `VOXEL_TIME=147`).
**Fishing (F-9).** The fishing rod (`items/tools/fishing_rod.json`, a `rod` object: `RodProfile`, see the item schema in
`content-blocks-items.md`; crafted at a workbench from branches, spider silk or yarn and a bone) is a 3D item (`heldModel`
`models/item/fishing_rod.bbmodel`) with durability. Its line is drawn by code like a bow string (`PlayerPasses.DrawRodLine`, the
geometry GL-free in `Player/Posing/FishingLine`): from the model's tip (`RodProfile.Tip`, the held model's highest cube
top through `HeldModel.ToSpriteSpace` and the drawn matrix) to the hook, which dangles `FishingConfig.LineDangleBlocks`
under the tip with its bait while nothing is cast; a slack line sags by `LineSagPerBlock` of its length (at most
`LineMaxSagBlocks`) and a fish on the hook pulls it taut. The renderer reads each player's `AnglerLook` (where the line
ends, whether it is taut, the bait) through `World.Angling.LookOf`. DevStudio draws the same dangling line, hook and the bait
`DEV_STUDIO_BAIT=<item>` names (`DEV_STUDIO_SELECT=fishing_rod`). The bait rides the rod's own stack as a `RodBait`
component (`Simulation/Fishing/RodBait`: the bait item and how many), saved as `ToolData.Bait` by name.

*Bait.* Crouch + right-click with the rod opens the bait menu (`App/FishingInput`, `UI/Fishing/BaitMenuView`,
`BaitMenuLayout`, `Rendering/Overlays/Fishing/BaitMenuRenderer`): a card per bait kind held (an item with a `bait` object),
TAKE OFF and CLOSE. Picking one moves every unit of it onto the hook and gives the old bait back (`RodBaiting.Apply`, the
`FishBait` intent on a client, predicted); each landed fish eats one (`RodBaiting.Consume`). A bait's `range` widens the
reach the lure draws fish from and its `bite` raises the bite chance.

*Cast and lure.* Holding right-click with the rod winds up like a bow draw (`FishingCast.ChargeOf`, full over
`CastChargeSeconds`); a release under `CastMinCharge` casts nothing, otherwise the lure leaves at the rod's `castSpeed`
times `PowerOf(charge)` (`FishingCast.Launch`), so a longer hold throws further. The lure (`FishingLure`, GL-free) falls
under `LureGravityScale`, floats on water with a stiff, fast buoyancy (`LureBuoyancyStiffness`, `LureRiseSpeed`, the
plunge killed at `LureFloatDrag`), rests on solids and burns in lava. Right-click again, outside a fight, reels it in;
so does putting the rod away, the lure going past `MaxLineBlocks` or `LureMaxSeconds`. The bobber is drawn from
`models/item/fishing_bobber.bbmodel` with a short leader to the hook and its bait (`PlayerPasses.RenderLures`), and the
rod's line runs to it (`AnglerLook.Of`).

*Attraction and the bite.* `FishingManager` (the authoritative side: `World.Fishing`, ticked in `World.Update`) runs one
`FishingSession` per angler. A lure that has floated `LureSettleSeconds` draws one fish at a time: every
`AttractIntervalSeconds` the nearest calm fish (`Fish.TakesLure`) within `LureRangeBlocks` times the bait's range across the
water, and `LureDepthBlocks` under it, swims to it (`Fish.DrawTo`), up out of its cruising height over the bed; within `BiteReachBlocks` it bites at `BiteChancePerSecond` times the bait's bite. A bitten lure is that
fish's alone (`FishingLure.TryBite` refuses every other). A drawn fish that noses about the lure `LureLoseInterestSeconds` without
biting (its clock starts over when it gets there) swims off and shuns lures `LureShunSeconds`; a threat scares it off (see "Fish" in `entities.md`).

*The reel minigame.* A bite starts a `FishingMinigame`: a bar from -1 to 1 with a zone of ±`ZoneHalfWidth`; the marker
starts at 0 and the fish pulls it toward a random end, turning now and then, at `PullOf(body height)`. Left-click pushes
it left and right-click right (while it runs, the buttons drive it and never blocks: `GameplayInput` skips breaking and
using, `InputEvents` blocks the scroll). In the zone the catch fills over `CatchSeconds`; out of it a timer runs (drawn as
the red strip) and at `OutsideLimitSeconds` the fish gets away; past either end the line snaps. A loss spooks the fish
(`Fish.Spook`) and leaves the lure out, free for the next fish. A catch rolls the fish's loot, tosses it from the lure to
the angler (`FishingManager.CatchToss`), eats one bait, wears the rod and reels the line in. The bar
(`FishingBarState`, drawn by `Rendering/Overlays/Fishing/FishingBarRenderer` at `UI/Fishing/FishingBarLayout`) stays up
`ResultShowSeconds` naming the outcome.

*Multiplayer.* The server owns the lure, the bite, the fish and the outcome. A client sends `FishCast` (the charge),
`FishReel`, `FishInput` (the held buttons, only on change) and `FishBait` intents; lures travel as `NetEntityKind.Lure`
entries (owner, bait, floating and bitten flags) mirrored by `LureMirror`; the angler alone is sent its bar each pump
(`NetMessage.FishingState`, `ServerSide/FishingSessions`, one null once it is down); the player list carries each player's
held bait so everyone sees it on the hook. Covered by the `FishingManagerTests`, `FishingMinigameTests`
and the loopback `GameServerTests`/`NetworkEntitySyncTests` cases; filmed by
`visual-examples/fishing.json`.

**Character looks.** What a player's character looks like is a `PlayerLook` (`Player/Look/`, immutable, GL-free): a style id per
`LookSlot` (hair, beard, eyes, nose, mouth, ears, eyewear, shirt, waist, pants, socks, shoes), the colors picked per `LookColor`, the
`BodyType` (male, female), the bust (0 to `MaxBust`, shown on a female body only) the `LookSide` one-eyed eyewear is worn on and
the eye that is closed for good, if any (`ClosedEye`). It is saved in the
settings file (`GameSettings.Look`, `"hair": "short"`, `"hairColor": "#5A3A22"`), edited on the main menu's character page (see
"The character page" in `launch-and-saves.md`), and is not a setting a reset touches. A style id is
1 to 32 of `a-z`, `0-9`, `_` and `-` (`PlayerLook.IsStyleId`); one this build does not have is kept but shown as the slot's
default. On a server everyone sees everyone's look (see "Character looks" in `multiplayer.md`).

- **Colors** (`LookColors`): a slot's art has a main color and may have an accent (the iris, the lips, a sole, leggings). The
  features of the face have the skin as their main color. A color nobody picked is null in the look and shows the worn piece's own
  (`color`, `accent` in its file): always ask `LookStyles.ColorOf(look, color)`, never `Picked`. `LookColors.ArePieces` tells the
  slots whose color belongs to the piece (clothes, eyewear) from those where it is the character's (hair, face).
  `LookColor.LeftEye` is the iris of the wearer's left eye alone; not picked (null) it is in the color of `Eyes`, both eyes'.
- **Two bodies**: a style may carry a `female` object (its own `name`, `paint`, `model`, `color`...; art in `<id>_female.*`), which
  `LookStyles.Of` returns for a female character under the same id, so a look never holds a pair that does not go together.
- **Underwear** (`tools/generate-player-underwear.py`, all paint) is worn by everyone, always: `LookSkin` lays
  `LookStyles.Underwear` over the skin before any other piece, in its own colors (the picked ones when it is all that is worn).
  It is the shirt style `none` ("No Shirt": nothing on a male, a cropped top on a female through `female`) and the pants style
  `underwear` (boxer shorts, briefs). So no cut of a shirt, no bare texel and no style id this build does not know leaves a
  female character without her top, on any client. The body's own skin is a plain mannequin.
- **Figures** (`TorsoShape`, GL-free): a female body keeps the skeleton, the boxes and the UVs of the male one, with a waist
  0.35 units narrower on either side and a bust of up to 1.45 units. The shape moves points of the torso's front by where they
  lie (x, y), over one grid of flat facets, and is laid on the `Torso` part of the body and of every style model alike, cut
  along that grid: a hem, a strap or a scarf keeps its distance to the chest, and a new garment needs nothing for it. The meshes
  are kept per style and shape in `PlayerFigures`. Under a chest piece the torso is the modeled one
  (`PlayerFigures.BodyOf`), so nothing pokes through a tunic. `PlayerFigure.Drape` also gives the pose that figure
  (`PlayerModel.TorsoShape`): `HairSwing` and `BeardPose` hang clear of the chest, and `ChestClearance` turns an arm whose
  forearm would sink into it forward about the shoulder. A bow's hands stay on the arrow's line, so only its elbow swings
  clear (`BowPose.ApplyArm`); aimed at one's own feet that arm still sinks up to 1.2 units into the fullest chest.
  `visual-examples/player-figure.json` films both bodies, every bust, shirts, hair, tunics and the first-person view.
- **One-eyed eyewear** (`oneEye`) is modeled on the right eye and mirrored for the left (`PlayerFigures.MeshesOf`).
- **Eyewear** (`tools/generate-player-eyewear.py`, all models on `Head`): glasses, sunglasses, goggles, a visor, a blindfold and the
  one-eyed eyepatch, monocle and scouter, the frame or cloth in the main color, the lenses, strap or chain in the accent. What is before the
  eyes lies between z -4.25 and -4.6, past every nose's bridge and the caps' nose guards. A lens is a single sheet drawn with its
  texture's alpha: a character's texels are blended down to `PlayerFigure.HoleAlpha`, and the eyewear is drawn last, over the
  armor (`PlayerPasses.DrawPart`); it writes depth, so nothing drawn later shows through it. Straps run over the ears outside the
  shell of short hair, the temples of glasses under it. Under head armor only the elements that lie wholly before the cheek plates and
  under the brow show (`LookStyle.UnderCap`), so a frame or strap is split at z -3.16; the rest is inside the cap, and all of it
  is gone under `equip.hidesFace`. `visual-examples/player-eyewear.json` films every piece, with hair, noses, ears and every cap.
- **Eyewear that is worn**: an accessory for the eyes names the style it shows as (`equip.eyewear`: the goggles, the night vision
  visor; `ItemLoader.ValidateGear` refuses an unknown one). While it is worn the character shows that style, in the colors it comes
  in, in place of its own eyewear, or where it has none; of two the one in the first slot shows. `ArmorLook.Eyewear` says which (its id
  follows the armor's in `PlayerList`, protocol 252) and `PlayerPasses` hands it to `PlayerFigures.Of`, whose figure lays it over the look
  (`PlayerLook.WearingEyewear`): the look itself, saved and sent, never changes, and a one-eyed piece keeps its side. The main menu's
  character page shows the look alone. `ArmorLookTests`; `visual-examples/eyewear.json`.
- **Glow** (`glow` in a style with a model): its accent texels glow at that strength (`LookTint.AccentMask` as the texture's mask in
  `EmissiveTextures`), as the eyes of `night_vision` do. Not in the UI's figures.
- **Lids and blinking**: eyes drawn open have `"lids": true` and, beside `<id>.png`, the same paint with the lids half down and
  shut (`_half.png`, `_shut.png`: `LookStyle.Lids`), and eyes that wink (`"winks": true`) `_wink.png`, the eye they always keep
  closed. `tools/player_eye_lids.py` derives them: the lash line comes down over the opening of each column to its middle or its
  lower edge, brow, bags and tears stay; what the rule draws badly is drawn by hand there (`HALF`, `SHUT`). Eyes drawn shut (`happy`,
  `calm`) have none, so they neither blink nor close. `LookSkin.Paint(body, look, lids)` lays the eyes one by one, the wearer's left
  from the texture columns before 48, each from its own paint (`LookSkin.EyePaint(look, side, lids)`) with its own iris: the
  eye `LookStyles.ClosedEye` names (the picked one, else a wink's left) always from the closed one. What shows of an open eye is
  the paint's pure blue texels and its near-white ones; the lashes, the lids and the tears are none of these.
  *When* is `EyeBlink.At(clock, seed)` (GL-free, tuning in `BlinkConfig`): one blink per beat of the mean gap at a hashed moment, now
  and then a double one, open at clock 0. The clock is the pose's own (`PlayerModel.PoseTime`, so it stands still with the
  animations), the seed the wearer's key in `PlayerFigures`, i.e. the player's id: nothing is sent, and no two players blink
  in step. `PlayerFigure.Drape` sets the lids, so every pass must call it before it binds `Skin`; the half and the shut texture are
  painted once each, when a figure first needs them. The page's tiles are never moved on, so they stay open and never pay for it,
  and the dead do not blink. DevStudio mode `blink`; `visual-examples/player-eyes.json`.
- **Styles are data**: `assets/data/look/<slot>/<id>.json` (`name`, `order` in the list, `paint`, `model`, `color`, `accent`,
  `accentName`, `oneEye`, `lids`, `winks`, `coversLegs` on pants that hide the socks, `female`), loaded by
  `Content/Look/LookLoader` into `LookStyles`. With `"paint": true` the style lays `assets/models/player/<slot>/<id>.png` over the
  body's skin, in the body's own UV layout and size (`skin.png`): cloth that hugs the body and so fits under every armor. With
  `"model": true` it has `<id>.bbmodel` beside it: geometry of its own (hair, a hood), in groups named after the body parts it moves
  with (`PlayerModel.AllParts`), each pivoting where the body's part does. A style may have both, or neither ("none").
- **Facial hair** (`tools/generate-player-beards.py`): a shell along the jaw with tapered locks over it, the mouth (x -1.15..1.15,
  y 23.3..24) and the ears left free. What hangs far below the chin (`long`, `braided`) is in a group `Beard`, drawn with the head
  (`PlayerModel.HeadParts`) but turned back against its pitch by `BeardPose`, so it hangs before the chest instead of going
  through it; its pivot is `BeardPose.Hinge`. `stubble` is a see-through paint: a paint covers the skin by its alpha.
- **The features of the face** (`tools/generate-player-faces.py` writes all four slots; the body's own head is blank). Eyes (shapes
  and expressions, brows included) and mouths are paints on the head's north face, drawn in the script as texel art: eyes above
  row 20, mouths from row 21, so a fringe and a beard leave them readable. The iris and the lips are accents; closed eyes and
  mouths without lips have none. A glint is on the viewer's left in both eyes, all else mirrors unless a style draws its two eyes
  apart (`smug`). A nose is a model on `Head` over a small paint of its shadow: above y 25.4 it stays within z -4.2, where
  glasses sit, and it ends near y 24.5, over a mustache; only `pointed`, `hooked`, `long` and `clown` come out through a
  cap's nose guard. Ears are models on `Head`, hidden under head armor: `round` and `small` lie on the head, the others are leaves
  along a path (`Feature.ear`) that comes out through the hair (the elf and goblin ears through every style, the pointed ones not
  through an afro). The script refuses faces that lie on each other or on the head, `PlayerLookTests` checks the finished noses and
  ears again.
  `visual-examples/player-faces.json` films every style.
- **Scars** (`tools/generate-player-scars.py`, `Scar`, `Scars`): healed cuts on predefined places (`ScarPlace`, most of them on
  each side), any number at once. A scar is `assets/data/look/scars/<id>.json` (`name`, `order`, `place`, `side` of the wearer)
  and the paint `assets/models/player/scars/<id>.png` in the body's layout, all in grays: a light core with a dark notch on the
  side away from the light, so it shows on every skin. Two exclude each other when they share a place or when their texels meet or
  touch (`ScarOverlap`: at least one texel of skin between them), measured once at load where the texels lie on the body: `BodySheet`
  knows the place of every texel, since faces that meet on the body may be far apart in the sheet and the other way round. The two arms
  and the two legs have rectangles of their own in the sheet, so a scar shows on one side only. The art leaves all places room
  beside each other but for the long eye cut, which runs through what may lie under the same eye.
  - *Worn*: `PlayerLook.ScarIds`, saved as `"scars": "abs_claws,nose_cut"` and sorted, so the order they were picked in does not
    count. `WithScar` refuses one that a worn one excludes, and one over `MaxScars`; the settings file and the wire go through it.
    The settings are read before the content is, when nothing can be measured yet, so `ScarIds` leaves out what turns out excluded.
    An unknown id is kept and not shown. `Scars.Toggle` is the page's click, `Scars.InTheWay` the scar that refuses one.
  - *Painted* (`ScarPaint`): `LookSkin` lays them on the bare skin, under the underwear, the socks and everything over those, then
    again over the paints of the eyes, the nose and the mouth where their texel is skin (gray: brow, lid, shadow; darker than 64:
    a lash; the lips), so a cut parts the brow, stops at an open eyeball and runs on across a shut lid. Beards and hair go over it.
  - *On the nose*, which is a model before the face: `ScarPaint.CarryOnto` gives each texel of its texture the shade of the scar
    straight behind it on the front of the head (`BodySheet.OnFace`), in the texel's own color. A new nose needs nothing for it.
  - *Hidden* (`ScarCover`): the slot whose piece covers more than three quarters of a scar, told from the paints; for the page's line.
  - `visual-examples/player-scars.json`.
- **Coloring** (`LookTint`): a gray texel (R = G = B) is a shade of the slot's color, gray 160 the color itself, darker its
  shadows (turned a little toward blue), lighter its highlights; a pure blue texel (R = G = 0) is the same in the slot's accent. Any other texel keeps its own color, so the white of an eye, a button or a sole is drawn slightly off gray.
  In a style's paint a pure green texel (R = B = 0) is bare (`LookSkin`): the skin, or the sock on it, shows there through whatever an earlier paint laid
  on it, as bare feet and sandals do under long trousers.
- **Shoes** come from `tools/generate-player-shoes.py`: low-poly models on the shins around the body's foot (toe to z -2.1), over
  a paint that darkens the foot inside the shoe. Each has one accent (soles, laces, fur, cuffs), a material drawn in blues by
  `accent()`, whose default is the color the material was drawn in. A pair overlaps between the feet, so the inner edge is painted dark, and every
  sole is one flat color underneath, the same the body's sole gets, because the two lie in one plane (y 0). The script refuses
  faces that would flicker and pieces below the ground.
- **Socks and tights** (`tools/generate-player-socks.py`, sharing `player_shoe_kit.py`) are paints laid on the skin before the
  pants and the shoes, so those cover them and a shoe's bare texels show them; sheer tights cover by their alpha. Cuffs, folds and
  leg warmers are models on `Shin*` or `Thigh*`, an element per band: `SockFit` (GL-free) draws only the elements that begin above
  the shoe's highest point, and none under pants with `coversLegs`. The rows of the shin's paint next to the knee are drawn once
  more on the joint (see "The body"), so a sock ends right at the knee or below y 3.85 of the shin, or a second edge shows on
  top of a bent knee; and the rows at y 1.5 to 2 are one color, since the top of the foot samples the line between them.
  `visual-examples/player-socks.json` films every pair, over each shoe, under long pants and armor, and moving.
- **Drawing**: `PlayerFigures` (one in `PlayerPasses`, one in DevStudio) keeps a `PlayerFigure` per wearer, the body texture painted by
  `LookSkin.Paint` (three from its first blink on) plus a tinted texture per style model, rebuilt when its look changes; the meshes are shared. `DrawPart` draws a
  part's body, layers and armor with one matrix in every pass, shadows and the mirror included. Worn armor hides the hair and
  clothes models of the parts it covers (`PlayerFigure.Shown`), never a beard, nor the nose unless the piece has
  `equip.hidesFace` (the pharaoh's mask), and leaves the front of the eyewear; armor on the legs hides a skirt and the
  waistband of the pants too.
- **Pants and skirts** (`tools/generate-player-pants.py` draws them all): cloth that hugs the legs is paint, loose legs, pockets and
  slim waistbands are models on `Torso`, `Thigh*` and `Shin*` (a belt is a style of the waist slot). `coversLegs` is set on what leaves no
  lower leg to see; all others leave the feet's texels clear, so socks show. A skirt's cloth is in a group of its own, `Skirt` (`SkirtDrape.Part`, pivot in
  the middle of the hips), modeled over straight legs. It is no rigid part: `Player/Posing/SkirtDrape` (GL-free, from the frame's
  pose) moves every point of it, the front over the leg that is forward, the back over the one behind, the sides stretched between
  them, below the knees the same over the shins, spread out astride a mount and lifted by a fall. A figure owns its skirt's mesh
  (`SkirtMesh`), and every pass that draws a body calls `PlayerFigure.Drape(model, pitch, armor)` first; it uploads only when the pose
  changed. The cloth bends at its vertices, so give it rows about every 2 units (one at the knee, y 6) and a column at x = 0, keep
  its front and back flat out to |x| 3.4, and at least 0.4 off the legs. No leg may cross the cloth in any
  movement; `visual-examples/player-pants.json`
  and `player-skirt-swim.json` film them.
- **Hair under a cap**: an element of a hair model on the Head that lies wholly below `LookStyle.CapEdge` (24.5 units) stays
  visible under a cap (`LookStyle.UnderCap`), the rest is hidden. So a style keeps what sticks out below a cap (tips on the neck, a
  hanging length) in elements of their own that stay within the cap's neck plate (z 3.35 to 3.85, down to y 22.55) until they come out under it.
- **Short and medium hair** (13 styles, order 10 to 130) is written by `tools/generate-player-hair.py`: a shell on the skull (`dome`,
  `band`) under tapered locks (`lock`, `crown`, `nape`) or tufts (`puff`), the skin embedded. It refuses a model with two faces in one
  plane, which would flicker. `visual-examples/player-hair.json` films them all, with a cap and looking up and down.
- **Shirts** all come from `tools/generate-player-shirts.py` (shapes, cloth and checks in `tools/player_shirt_kit.py`), one function
  per shirt: edit that, never the files. Cloth that hugs the body is paint; what stands off it (hems, cuffs, collars, a hood, a cape)
  is the model, whose texture is embedded in the `.bbmodel` because `<id>.png` is the paint. A shirt that reaches below the torso
  (the tunic) hangs its skirt on the thighs, so it follows the legs. Hems stand up to 0.8 units off the torso between y 11 and 14:
  a pants waistband stays inside that. The script refuses a model whose faces would flicker against each other or the body.
  Faces on the front of the torso are cut at x -2, 0, 2 and y 15, 17, 19, 21 (`BENDS`), where the cloth can bend over a bust.
  `visual-examples/player-shirts.json` films every one.
- **Shirts with pants**: every shirt goes with every pants style. The band of shorts and loose trousers is slimmer than any shirt, which
  is worn over it. A skirt's band (4.4 by 2.42 units) is wider than a plain shirt's hem, which is tucked into it (keep such a hem
  within 4.3 by 2.36, and ending above the band's lower edge at y 11.65: the cloth below it swings), and slimmer than what is worn
  over a skirt (vest, sweater, tunic, gi: at least 4.5 by 2.6 down to y 11.4). No shirt or pair of
  shoes may share a plane with any pants style, back to back included, since nothing is culled;
  `visual-examples/player-clothes.json` films them together, in their own colors and with picked accents, and
  `player-clothes-motion.json` running.
- **Belts and sashes** (`tools/generate-player-waist.py`, on `player_shirt_kit.py`): models on `Torso`, what hangs down (the ends of a
  sash, a rope, a chain, the gi's belt) in the group `Skirt`, so it lies over the legs as a skirt does. A piece is modeled on the
  bare torso, whose surface is at x 4 and z 2, and knows of no shirt: `WaistFit` (GL-free) measures how far the models of the worn
  shirt and pants reach in front, behind and at the sides over the piece's own height, and moves what lay on the skin out to
  there (points inside the body by their share, so a band is one solid block without a gap at its edge); hanging ends stand off as
  far as anything they passed on the way down, over a skirt a little farther the lower they hang. It is
  worn over everything, a poncho too, which it gathers in. `TorsoShape`
  is laid on after that, as on the shirt under it, so keep a piece below y 15.3, where the bust begins. `PlayerFigures` keeps the meshes per piece,
  shirt, pants and shape. Armor on the chest or the legs hides all of it. Over every shirt and
  pants on both bodies: no shared plane, no cloth before it, and the ends clear every skirt.
  `visual-examples/player-waist.json` films every piece from all sides, `player-waist-motion.json` running, crouching and riding.
- `visual-examples/player-shoes.json` films every shoe style close, from all sides and walking.
- **Long hair** (`tools/generate-player-long-hair.py`, orders from 200) sits on `Head` and hangs in parts of its own, which
  `Player/Posing/HairSwing` swings: `HairBack` and its end link `HairBackEnd` down the back, `HairL`/`HairR` and theirs before the
  shoulders. A chain follows the head where that carries it off the body, else hangs along the torso, and is always held clear of
  it; running, falling and turning swing it (all from the pose's own smoothed state, so every client sees the same). A style's
  group must have the joint `HairSwing.PivotOf` gives. `PlayerModel.HeadParts` lists the head with these parts, and every pass
  draws `PlayerFigure.HeadParts`, the ones the character has: a view that draws the head must go through it. A cap covers
  only `Head`, so hanging hair still shows below it, except under a piece with `equip.hidesHair` (`ArmorLook.HidesHair`: the fur
  hood, the pharaoh's mask), which wraps the head and hides all hair. The ties are the styles' accent ("Hair Tie"). Every style stays out of the torso in every pose;
  `visual-examples/player-long-hair.json` films them all standing, `player-long-hair-motion.json` three of them moving.
- **The body** (`player.bbmodel` and `skin.png`, both written by `tools/generate-player-body.py`; change the script, never the
  files): the forearm, the shin and the thigh end in an eight-sided head about their own pivot that turns inside the part above,
  and every lower segment is a hair (0.06 units) narrower than the upper one, so a joint stays closed at any bend and no two
  parts share a plane. The neck is a half
  ball under the head for the same reason, seen while the head tilts. Each original box face keeps its rectangle in the skin,
  since the clothes are painted in that layout: a joint head folds back over the rows next to the joint, a foot squeezes its
  sides into the shin's. A texture edge stays a hair inside its rectangle.
  The pivots and the forearm's lowest point (`PlayerModel.HandDepth`) are fixed: poses, held items and armor
  hang on them; the thumb stays within 1.7 units of the bone, under the gloves.
- `visual-examples/player-body.json` films the body: its sides, bent elbows, armor, the moves and the first-person view.
- `visual-examples/player-look.json` films several looks side by side: its `standin` steps take an `index` and a `look`, and
  `character` sets the local player's look for the run. `PlayerLookTests` checks every style against the body. `visual-examples/player-beards.json` films every beard, looking down and
  under caps too.
