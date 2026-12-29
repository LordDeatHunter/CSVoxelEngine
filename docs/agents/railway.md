# Railway: freely laid track and the carts on it

Source: `OpenGLTest/src/Railway/` (file list in `layout-3-src-saves-worldgen.md`), drawn by
`Rendering/Actors/RailPasses.cs`, tuned in `Config/RailConfig.cs` and `assets/data/railway/track.json`, tested in
`OpenGLTest.Tests/Railway/` and `Networking/ServerSide/RailServerTests.cs`, filmed by `visual-examples/railway.json`,
`railway-night.json` and `railway-chest-cart.json`.

## Track is a graph beside the blocks

**The graph** (`TrackGraph`, `World.Railway.Graph`) holds nodes and spans, not cells. A node (`TrackNode`) has a
position (the bed, the top of the ground it stands on), a yaw (one of the sixteen `TrackHeading`s) and a grade (rise per
block of run), and a list of spans off each side (`Plus` leaves along its direction, `Minus` against it). A span
(`TrackSpan`) joins a side of one node to a side of another; its curve (`TrackCurve`) is a cubic Bezier whose handles
leave each node along its direction, sampled every quarter block into an arc-length table, so distance along a span is
real length (`PointAt`, `DirectionAt`, `MinRadius`, `MaxGrade`). Two spans meeting at a node share its point and its
tangent, so joints have no gap and no kink. The graph indexes the cells each span passes (from `TrackGraph.BodyLift`
over the bed) and the chunk columns it crosses; it never writes a cell.

**Switches.** A node side with more than one span is a switch; its selected span (`TrackNode.Selected`) is the way a cart
takes unless its rider steers (A/D pick the leftmost or rightmost way at the next fork). A right-click on the node
(`RailClicks`, within half a block past the aimed block) turns it to the next way; the set way's first piece is drawn
gold (`RailPasses.AddSwitchWays`).

**Looks.** `TrackLook.New` (iron on oak) for laid track, `TrackLook.Old` (rusty, gray wood) for worldgen's.

## Laying (`RailClicks`, `TrackPlanner`, `TrackRules`)

With rails in hand (an item with `"rail": "track"`): the first right-click on the ground sets the start, the bottom middle
of the open cell over the aimed block, leaving along the look snapped to sixteen headings. A click within
`TrackPlanner.NodeSnapBlocks` of a track end starts from that end instead, along its direction (a click on a through node
starts a branch, making a switch). The second click plans and lays the span. The planner keeps the start's heading and
picks the end's as twice the turn to the chord (a circular arc), snapped to a heading; the grade follows the chord.
Between the clicks the ghost (`RailwaySystem.Ghost`, the local player only, none while seated) draws the planned span
green, or red with the one reason it is refused, which the look-at label shows in place of the block's name
(`LeftClickAction.LookAt`: "Lay track: N rails" or the reason). Before the first click a short run of track shows the
start it would set (`RailwaySystem.NextStart`, `RailPasses.AddStart`): blue on free ground, green where it goes on from a
track end. An end looked at from the side goes on past itself.

**Turning.** Left Ctrl (crouch) and the wheel with rails in hand turn the end placed next by a heading a notch
(`InputEvents.OnScroll`, `RailwaySystem.TurnLocal`, `RailClicks.Turn`): the start before it is set, the span's end after.
A joint keeps the track's line (two spans may not meet in a kink), so there a notch swaps the side the start leaves by and
does nothing to an end that joins. A turned end makes an S, which `minRadiusBlocks` judges like any curve: one notch needs
about 8 blocks of span, two about 15. Placing an end spends its turn. A crouched click still places after a turn; a
crouched click with no turn made, or back at the start, drops the start.

**The rules** (`TrackRules.Judge`, numbers from `data/railway/track.json` through `TrackLimits`): not shorter than a
block, not longer than `maxSpanBlocks`, no tighter than `minRadiusBlocks`, no steeper than `maxGrade`, two free cells over
the bed all along (`Blocked`), ground within `supportDepth` under the bed with gaps up to `maxBridgeBlocks` bridged
(`NoGround`), every cell loaded (`NotLoaded`), the end within reach (`OutOfReach`), and the rails to pay
(`NoRails`; a span costs its length over `blocksPerRail`, rounded up, given back when it breaks).

**Breaking.** Track nearer than the aimed block is mined before it, with a pickaxe only (`Interaction/RailMining`, owned by
`LeftClickAction`): while the button is held each swing is a blow (`RailwaySystem.HitTrack`) that adds the tool's block
damage up to `RailConfig.TrackHardness` in the player's `TrackMining`, which also paces the blows (`TrackMining.GapSeconds`)
and forgets them after `TrackMendSeconds` or on another section. Any other tool swings and shows the red X; a creative
player breaks at once with anything. What breaks is a `TrackSection`: the rail aimed at and one on each side. `TrackCut`
takes it out of the span, leaving each end that is long enough as a span of its own with a new end node at the cut, set to
by a switch that was set to the span; the rails are shared by length, none made or lost, and carts on what stays move over
(`CartManager.Rehome`) while one on the section derails. The aimed section is tinted with rails or a pickaxe in hand
(`TrackMark`), hops at each blow and shows the blocks' break sprite (`RailPasses.RenderCracks`, `uPlanar` in
`break-vertex.glsl`). Track also breaks when the world changes under it: `TrackWatch` hears every cell write
(`CellWriteHook.Track`, reported from `Chunk`'s writers) and judges the spans in and over that cell at the next update,
cutting out the blocked section or the stretch that hangs too long (`TrackRules.Supported`'s gap) and dropping its rails in one pile at its middle;
the stubs are judged again. A player's solid block is refused in a cell track keeps free (`BlockPlacer`,
`RailwaySystem.KeepsFree`).

## Carts (`Railway/Carts/`)

**Motion** is a fixed 60 Hz step (`CartClock`, at most `MaxStepsPerFrame` a frame; the draw blends the last two steps),
so it is the same at any frame rate and on the server and its clients. Each step (`CartMotion.Step`): gravity along the
slope, rolling friction and air drag, the rider's push (W, slowly, up to `PushMaxSpeed`) or brake (S), track drives,
the top speed clamp, then the advance along the span; past its end the cart takes the next span off that side (the
switch's way or the rider's pick). At the end of track a cart stops; a buffer stop (a block with `"railBuffer": true`
beyond the end) throws it back at `BufferBounce`; without one a cart faster than `TipSpeed` tips its rider out ahead
(`CartRiding.Release`). Curves lean it by speed squared over radius (`LeanShare`, eased, capped). A cart whose point is
not loaded waits (`ICartWorld.IsLoaded`).

**Bodies** (`CartBodies`, server and singleplayer): a cart moving into a player or a mob shoves it aside and, above
`HurtSpeed`, hurts it by its speed; carts bump each other. Walking into a standing cart pushes it; a hit pushes it along
the aim, and `HitsToBreak` hits within `HitDecaySeconds` break it into its item (a chest cart spills its load,
`ChestManager.SpillAt`).

**Riding** (`CartRiding`, `CartSeat`): right-click a plain cart with no rail item in hand to sit in it. `Camera.Seat`
runs before `Camera.Ride`: the eye sits `SeatEyeHeight` over the cart's blended pose and the body faces the cart's way
(`CartSeat.BodyYawOf`, the mounts' `RidePose.YawOf` rule, sitting pose `MountKind.Ground`). Ctrl gets out (the Dismount
intent); a standing spot is found beside the cart (`StandingSpot.TryFind`). Mobs are not carried.

**Drives and buffers.** A track drive (`blocks/machines/track_drive.json`, power machine `"drive"`, placed like a shaft) under or
beside the track within `DriveReachBlocks` pushes a cart along its axis toward `DriveSpeed` (scaled by its network's
speed) while its network turns, and brakes a cart to a stop while it stands still (`RailWorld.DriveAt`). The iron drum in its open
top turns with the network (the model's `rotor` part), so a running drive shows.

**Chest cart.** A chest cart (`"rail": "chest_cart"`) carries `RailConfig.ChestCartSlots` slots (`Cart.Chest`, made by
`CartManager.Add`, saved with the cart). A right-click on it opens them in the chest screen: `RailClicks.TryUse` claims the
click and names the cart (`ChestCartClicked`), and `ChestInput.OpenCart` opens the panel on `ChestTarget.OfCart(id)`;
sneak passes the click on to the held item, as at a chest block (a chest cart is never ridden). The chest screen, the
server's `ChestSessions` and the chest messages name what they have open by a `ChestTarget` (a chest block's cell, a mount's
chests or a cart id), and `ChestTargets` holds the one reach rule both kinds share; for a cart that is `RailwaySystem.CartChest`: a chest
cart in reach (`CartChestInReach`, a chest's slack included), its point loaded, rolling no faster than
`RailConfig.ChestOpenMaxSpeed` to be opened (an open one stays open while it rolls on in reach). Several players may look in
at once, the server judges every move, and the panel closes when the cart leaves reach, breaks or its chunk goes. A broken
chest cart spills its load once and forgets it (`Cart.Chest` is null after), so no open screen can take from it.

**Not built.** Coupling carts into a train and loading a stopped chest cart from pipes.

## Items, blocks and recipes

`items/tools/rail.json` (`"rail": "track"`), `items/tools/minecart.json` (`"cart"`), `items/tools/chest_minecart.json`
(`"chest_cart"`): the item schema's `rail` string (`ItemLoader.ParseRail`, `Item.Rail`, `RailRole`); `RailItems.Of`
finds the item of a role. Blocks `track_drive` and `buffer_stop`. Workbench recipes: 16 rails from two iron plates and
two oak planks, a minecart from five iron plates, a chest minecart from a minecart and a wooden chest, a drive from a
shaft, iron plates, iron springs and planks, a buffer stop from planks and a plate. Quest `quests/railway.json` (after "forged").

## Saves and the wire

**Saves.** `StationSaveData.Railway` (`RailSaveData` in `stations.json`): nodes (with each switch's set way), spans,
carts (span, distance, speed, chest load) and the columns worldgen has laid; `RailSaves.Capture`/`Restore` skip a
damaged entry (and a cart whose span is gone) and keep the rest.

**Multiplayer.** The server decides everything; a client predicts nothing that writes. Laying, switching, setting a
cart and sitting down ride the existing `WorldIntent.Use` replay (`RightClickAction` -> `RailClicks.TryUse`, the start
kept per player id); a strike on a cart or a blow on track is `WorldIntent.RailStrike` (the id, `Material` 0 for a cart, 1
for a span, and for a span the distance along it in `Charge`), one per blow: the client counts its blows for the progress it
shows, the server counts them again by the same `TrackMining` and cuts the track. The wheel's turn is `WorldIntent.RailTurn`
(the steps, 0..15; protocol 173); the rider's keys are `WorldIntent.RailSteer` (`CartInput.Pack`), sent when they change; Dismount leaves a cart.
The server streams the graph's journal as `NetMessage.RailTrack` (`RailSessions.Pump`, every change to every client) and
a column's spans in answer to a `ColumnRequest` (`RailSessions.SendColumn`), and the carts within 192 blocks of each
player as `NetMessage.RailCarts` at the entity pace (`RailSessions.BroadcastCarts`). A client's `CartManager` is a mirror:
it steps a shadow cart from each snapshot and eases the drawn cart onto it, so watchers see smooth motion. The server
holds a rider on its seat (`CartRiding.UpdateServer`, `HoldsRider` accepted by `PlayerSessions`) and clients pin remote
riders to their carts (`PinRemoteRiders`). Protocol 165.

## Worldgen's entry point

`TrackGenerator.Layout` is the hook for generated railways: a pure, deterministic, thread-safe function of a chunk column
(it reads the seed itself) returning the `GeneratedSpan`s that start there (start and end points, yaws, grades, look;
`TrackLook.Old` for rusty lines, a missing span is one it leaves out, and an optional `Cart` kind to stand on the span's
middle). `TrackGeneration` (built with the graph and the `CartManager`) asks it once per column as the authoritative
world loads chunks and lays the spans into the same graph, joining ends that meet within a hundredth of a block, and
adds their carts. It asks in the background, a batch of columns at a time (`World.Searches`), since a layout at a new
place plans whole stations, and lays the answers on the main thread; a layout must therefore be thread-safe. The laid columns are saved, so broken old track stays broken and a cart taken away stays gone. The
layout carves its own room (player rules are not checked) and keeps each span under the limits. `WorldSeed.Apply` sets
it to the underground railways' `RailTrackLayout.SpansAt` (see "Underground railways" in `layers-and-structures.md`).

## Scenario ops

`track` (`pos`, `yaw` in degrees, `to`, optional `"mode": "old"` and `"embank": "<block>"`, which first builds the ground
up under the span so it can climb), `cart` (`pos`, `"mode": "chest"`), `ride`, `cartspeed` (`speed`) and `railturn`
(`steps`, the wheel's notches; `visual-examples/railway-breaking.json` films it with the mining of track), in
`VisualTest/ScenarioRails.cs`; `chest` with `"mode": "cart"` opens the nearest chest cart's chest
(`visual-examples/railway-chest-cart.json`). A `place` with `"sneak": true` is the sneak-click.

**Sounds.** Existing ones only: `land_metal` (laid), `break_metal` (broken), `hit_metal` (cart hit), `insert_wood`
(switch), `swoosh` (tipped out).
