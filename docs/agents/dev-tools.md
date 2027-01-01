# Dev tools: env vars, scenarios, DevStudio, profiler

`VOXEL_*` environment variables, every `VOXEL_SCRIPT` scenario op, DevStudio (tabs, timeline, `DEV_STUDIO_*` variables) and the `X` frame profiler overlay. Recipes live in the `visual-verify` and `dev-studio` skills.

The `player` action `use` starts a normal right-click. Following `wait` steps advance a timed use. `shoot` looses the held
bow's arrow at the draw in `"charge"` (0..1, a full one by default; `visual-examples/charged-shots.json`).
`visual-examples/eating.json` exercises a main-hand meal and an offhand meal. `drinking.json` does the same for the drinks, `scan-glow.json` films the codex's shimmer on a block and a kiln, `sky-ruin.json` stands the sky ruin on stepped ground beside runs, corners and crossings of walls. The `player` action `letgo` lets a timed use go
early (`RightClickAction.ReleaseUseCharge`). `age` (`{ "op": "age", "age": "steel" }`) makes the player reach an age, whose look the UI takes (`visual-examples/ui-ages.json`). `character` (`{ "op": "character", "look": { "hair": "short", "hairColor": "#5A3A22" } }`) gives the player a look for the run (never saved); a `standin` takes the same `look`, and an `index` to have several. `standin` (`{ "op": "standin", "pos": [x, y, z], "yaw": d, "block": name,
"action": "use", "wear": [names], "name": text }`, all but `pos` optional; `"name": ""` leaves out the name over the head) puts another player, drawn as a remote player, with its eye at
`pos`, holding `block` and wearing the gear named, and feeds it what a client would be told: `use` starts the held item's
timed use, `letgo` ends it early (`BowLowered`) and `landed` is the server's word that it took effect (`Punch`).
`visual-examples/bandage.json` (`VOXEL_TIME=147`) films the bandage wrap in first person, from the side and in F5, the heal
moment (aura and fading strip), a let-go at half way frame by frame, a press right after, a stand-in wrapping, healed and
letting go, and with bronze sleeves and gloves.

`VOXEL_RENDERER=opengl|vulkan` picks the renderer for one start, over the setting and without saving it (see "The Vulkan
renderer" in `rendering.md`); every scenario runs on both. The scenario page `restart-prompt` of `menu` shows the settings page
with the popup a renderer change opens, and `borderless-settings` the page with Borderless picked, so Resolution disabled
(`visual-examples/window-mode-settings.json`); the scripted window itself stays windowed.

`VOXEL_SEED=<whole number>` picks the seed of the storeless world a script, spawn or look override starts (`LaunchMode.Seed`; default 1337), so a spot from a player's own world can be filmed. Setting the `VOXEL_SPAWN` environment variable to `x,y,z` (three comma-separated floats, e.g. `-40,-107,-75`) starts the camera eye at exactly that world position instead of on the surface at the origin, which is handy for inspecting a specific cave or feature without flying to it; an unparseable value is ignored with a console warning. `VOXEL_LOOK` takes `yaw,pitch` in degrees (two floats, e.g. `-90,-20`; yaw 0 faces +X so the default `-90,0` faces -Z, and pitch is clamped to ±89 exactly as the mouse look is) and pins the initial facing, so a scripted verification run frames the same thing every time. `VOXEL_TIME` takes a number of seconds and is added to the window clock before the lighting pass reads it (`Program.timeOffset`), which jumps the day/night cycle straight to noon, dusk or night for a screenshot instead of waiting out the orbit (one full cycle is `SkyConfig.DayLengthSeconds`, 2400 s, lighting time 0, where a storeless script world starts, is mid-morning, so on the lighting clock noon is about 294, sunset about 1014, midnight about 1494 and sunrise about 1974 (the sun is up for `SkyConfig.DaylightShare` of the cycle); the clock is the window time plus `VOXEL_TIME`, so a shot taken a minute into a scenario is lit a minute later than the value, and `VOXEL_TIME=147` is a high morning sun rather than noon). All three parse once at startup and ignore garbage with a console warning. `VOXEL_SPAWN` and `VOXEL_LOOK` (like `VOXEL_SCRIPT` below) skip the main menu and play a storeless, unsaved world; `VOXEL_TIME` alone still boots to the menu and replaces the just-past-dawn start of every new world opened from it (see "Launch flow" above). Setting `VOXEL_SCRIPT` to a scenario JSON path (see `OpenGLTest/visual-examples/basic.json`) runs a scripted visual test instead of playing: `teleport`/`look`/`wait`/`walk`/`mine`/`place`/`fly`/`creative`/`give`/`spawn`/`grow`/`select`/`screenshot` steps drive the real update functions through a scripted keyboard and save numbered PNGs to `visual/<name>/` (`screenshot` takes an optional `hideHud`; `place` takes an optional `"sneak": true`, a crouched click; `give` takes an optional `rarity`, `common`..`legendary`, that rolls each gear piece at it with `GearRoller.Roll`, seeded by the step, and leaves it unworn, while a `give` without one puts gear on); `select` picks a 1-based hotbar slot like the number keys; `swaphands` is the F key (the selected slot's item to the offhand, the offhand's back); `champion` (`{ "pos": [x, y, z], "trait": "searing" }`, the trait optional) turns the live mob nearest that column into a champion (`MobDirector.MakeChampionNear`; `visual-examples/champions.json`); `guard` (`{ "on": true|false }`, default on) raises or lowers the guard as a held right-click does (`LocalGuard`; `visual-examples/guard.json`); `pour` (`{ "on": true|false }`, default on) presses and holds right-click, running the chain on the press (a crucible on a mold binds its pour, a sap extractor on a tap hole starts its tap, `RightClickAction.SetUseHeld`), or lets it go, and a `give` of a crucible with `"metal": "copper"` hands one filled with that molten metal to its capacity (`visual-examples/crucible-pour.json`); `throw` is the Q key (one of the selected slot's items thrown from the eye along the view); the UI ops film the list-based UIs through `IScenarioUi` (`ScenarioUi`, the same input components a player reaches): `panel` and `circle` (`{ "open": true|false }`, default open; the circle screen needs a staff in hand, and `"slot"` shows that 1-based staff slot) open or close the [E] panel and the circle screen, `learn` (`{ "aspect": "fire" }`) writes an aspect into the player's arcana study, `orb` (`{ "aspect": "fire", "place": "heart" }`, or a ring place 1 to 4, or no place for the first free one) lays an orb into the open circle as a drop does and `bind` presses BIND (a refused bind stops the run; `visual-examples/spell-circle.json`), `tab` (`blocks`, `tools`, `misc`, `gear`, `crafting`; the old tabs read as the new controls: a category shows that category's filter chip alone, `gear` also turns the side panel to EQUIPMENT, and `crafting` turns it to CRAFTING and points the following `row` and `search` steps at the crafting list and its search: a `row` there makes the item, or opens a row with a choice) and `row` (1-based, plain lists and search results only, so a survival player) pick like clicks, `search` types into the item search (or the recipe search after a `crafting` tab step; `"clear": true` empties it first, since the text stays between panel openings), and `hover` (`{ "pos": [x, y] }` in canvas units, or `"clear": true`) holds a scripted pointer that the hovered row and the tooltip read instead of the mouse (and the open [M] map, which names the place under it; `visual-examples/volcano-map.json`, `VOXEL_TIME=147`, films a volcano map's read, toasts, spend and pin that way); give each a short `wait` after `panel` (its fade takes about 0.2 s), and `visual-examples/inventory-ui.json` (`VOXEL_TIME=147`) is the baseline that films the panel on every tab, a search, a picked row, the crafting list, a hover tooltip and the spell builder, and `visual-examples/inventory-search.json` (`VOXEL_TIME=147`) films the survival Craft count, a survival search, a hovered result's tooltip and the same search in creative with its catalog buttons, and `visual-examples/inventory-rarity.json` (`VOXEL_TIME=147`) films one rolled piece of every rarity on the Gear tab twice, a tooltip on each row and a rare blade on the Misc tab, and `visual-examples/workbench-upgrades.json` (`VOXEL_TIME=147`) films a workbench plain, with a saw and with both upgrades (front and side), and the Wooden Gear and Goggles cards before and after; `damage` hurts every live mob, or the player's own pool with `"target": "player"`; `effect` (`{ "op": "effect", "effect": "burning", "target": "mobs"|"player", "scale": 1 }`, target `mobs` by default) applies a status effect through `StatusEffects.Apply`, the name checked only when the step runs (an unknown one is warned and skipped); `aim` (`{ "op": "aim", "entity": "galeraptor" }`, the entity optional) turns the look at the nearest live mob (of that kind; `ScenarioAim.TryLookAt`) and does nothing when there is none; `watch` (`{ "op": "watch", "entity": "crow", "perched": true, "yaw": 0, "pitch": 5, "distance": 2.5 }`, all optional) stands the flying camera off the nearest such mob, with `perched` only a bird that sits, looking at it along that yaw and pitch (`ScenarioAim.StandOff`); `swing` (`{ "op": "swing", "seconds": 0.55, "keys": ["D"] }`, keys optional) is one tap of the attack button, held for the first frame only, then the step's seconds for the swing to land (a blade tells a tap from a hold, so `mine` only ever raises it for a heavy blow); `raptor` (`{ "op": "raptor", "attack": "swoop" }`, or `volley`, `gust`, `boulder`) makes the nearest galeraptor start that attack on the player now (`World.Director.BeginRaptorAttack`), and `visual-examples/raptor-attacks.json` films each of the four on a sky island while `raptor-fight-sword.json` and `raptor-fight-bow.json` film a whole fight in first person (`VOXEL_TIME=147`); `sandworm` (`{ "op": "sandworm", "move": "leap" }`, or `call`, `quicksand`, `coil`, `circle`, `ridge`, `spit`, `tailslam`, `stand`, or `spew`, `lob`, `brood`, `bow`, `reel`, a stand that begins with it) makes every sandworm begin that move on its next dig whatever its range and cooldown (`SandwormBrain.Order`; one that stands already does it next), and `visual-examples/sandworm-revamp.json` and `sandworm-stand.json` film each; `pharaoh` (`{ "op": "pharaoh", "move": "pull" }`, or `combo`, `combospin`, `summon`, `curse`, `sandstep`, `throw`, `obelisks`, `scarabs`, `storm`, `judgment`, `ward`) makes every risen pharaoh do that move next and, from then on, nothing of his own accord, his dice falling the same every run (`PharaohCombat.Order`), and `visual-examples/pharaoh-moves.json` and `pharaoh-rage.json` film each; `channel` (`{ "op": "channel", "seconds": 1.2, "yaw": -60, "pitch": -8, "circle": "light:_,_,_,_", "shots": 8, "shotAt": 0.6, "name": "sweep" }`, `VisualTest/ScenarioChannel`) holds the right button for `seconds` as a player does, so the held staff's selected spell is channeled through the real cast path (an optional `circle` is bound into the staff's selected slot first, for free: `visual-examples/spell-forms.json` films the spray, the boulder and the beam from the eye and the shoulder; `"charge": 1.5` lets the button go after that many seconds, which casts a charged spell, and `visual-examples/forms-a.json` films the seven newer forms, a charge and the trait combinations on a test world; `"sneak": true` makes it a sneaking hold, which casts the circle on yourself once per step, and `visual-examples/self-casts-a.json` and `self-casts-b.json` film every heart on yourself in survival (third person from the side, three in first person) while `self-cast-echo-cave.json` films the echo ping inside a cave, all with `VOXEL_TIME=147`), while the look turns evenly to the optional `yaw`/`pitch`; `shots` consecutive frames are saved from `shotAt` seconds in (`NN-name-01` and on), which is how a beam is shown to follow the view on every frame (`visual-examples/staff-beam-sweep.json`, `VOXEL_TIME=147`); `waystone` (`{ "op": "waystone", "action": "open", "pos": [x, y, z] }` right-clicks the waystone at that cell, discovering it; then `confirm`, `rename`, `type` with a `"text"`, `submit`, `back` (Escape), `close` or `teleport` with a 1-based `"row"`) drives the waystone screen through `WaystoneInput` like a player's clicks, and `visual-examples/waystones-ui.json` (`VOXEL_TIME=147`) films the discovery popup, the rename dialog, the list with a lost row, its search, a short trip and the list with the mana spent, while `visual-examples/waystones.json` (`VOXEL_TIME=147`) flies to a natural satellite of each realm on the default seed (the surface pavilion, the sealed underground crypt from inside, the sky arch and the hell ember ring), films each from outside and beside its waystone, discovers all four and films the four-realm list and a trip home; then the window closes. `fly` turns creative flight on (or off with `"on": false`, `Camera.TestSetFlight`) so a scripted camera can hover over a spot instead of falling. `creative` turns creative mode on
**without** flight (or off with `"on": false`, which ends flight too, as the C key does): the
player still falls and lands, but a drop from a mid-air teleport costs no health. Put it first in
any scenario that teleports a walking player above the ground, and turn it off again before a
`mine` step that should take real hits (creative breaks on the first hit). `spawn` places a mob through `World.Director.SpawnEntity`: `{ "op": "spawn", "entity": "goblin", "pos": [x, z] }` snaps the feet onto the terrain (`ChunkManager.TryGroundHeight` + 1), while `"pos": [x, y, z]` is an exact feet position, an optional `"size"` (an integer from 1, default 1) is a slime's size and an optional `"tier"` (an integer from 0, default 0) is a cave mob's depth tier (0 leaves a cave mob the tier of its feet, `CaveDifficulty.TierAt`); the entity name (`slime`, `goblin`, `hellbrute`, `cinderwitch`, `galeraptor`, `cloudgolem`, `shardling`, `sporeling`, `magmaborn`, `cinder_knight`, `ashcaller`, `magma_elemental`, `spider`, `spider_broodmother`, `scorpion`, `sandworm`, `skeleton` (the archer), `skeleton_warrior` or `skeleton_king`, the last spawned unbound to any
tower; a skeleton rolls its outfit like a pile's) is checked only when the step runs, so parsing stays registry-free. `visual-examples/slime-sizes.json` (`VOXEL_TIME=147`) films the three slime sizes side by side and mid-hop. `kiln` stands a kiln with `{ "op": "kiln", "block": "mud_brick_kiln" | "alloy_furnace", "pos": [x, y, z], "state": facing, "fuel": n, "crucible": true, "lit": true }` (the anchor cell and facing as the converter would leave them, `fuel` units of coal, an empty crucible, lit when asked), `bloomery` builds a loaded (and optionally lit) bloomery with `{ "op": "bloomery", "pos": [x, y, z], "state": facing, "ore": n, "fuel": n, "lit": true, "heat": 0.55 }`, `"bellows": true` also sets a bellows against each of its tuyeres, `anvil` an anvil (or any work station named by `"block"`, such as `potters_table`), with `"metal": "bloom", "count": n` that many of a forge metal stacked on it and with `"select": "<result>", "hits": n` that recipe picked (a block or an item) and already hit n times, `hammer` lands one gap-free hit on an anvil, and `forge` drives the anvil's recipe list through `ForgeInput` (`{ "op": "forge", "action": "open", "pos": [x, y, z] }` with the station's tool in hand, a bronze hammer on an anvil or an empty hand on a potter's table, then `pick` with a 1-based `"card"`, or `close`; `"action": "metals"` opens a smeltery's metal list instead, with an empty hand, and `pick` picks the metal its faucets pour); `stationtools` drives a crafting station's window of tools (`{ "op": "stationtools", "action": "open", "pos": [x, y, z] }`, then `hover` or `take` with a 1-based `"slot"`, or `close`; `visual-examples/workbench-tools.json`), `orbtable` drives the orb table's screen through `OrbTableInput` (`{ "op": "orbtable", "action": "open", "pos": [x, y, z] }`, then `pick` with an `"aspect"` id or none to clear, `infuse` with `"on"` default true, `put` the first carried orb it fills and `take` with `"what"` empties/filled/partial, both with `"count"` default all, `ask` for the amount popup on the empties, or `close`; a press that would do nothing fails the run); `sideconfig` drives a pipe's side configuration and a machine's screen through `SideConfigInput` (`{ "op": "sideconfig", "action": "open", "pos": [x, y, z] }` with a wrench in hand, then `set` with `"side"` north/south/west/east/up/down, `"role"` pull/push/both/none, `"linked"` and `"port"` (a station port's name or `auto`), `recipes` (a machine's recipe grid, `"open"` default true; a step also brings the screen up to date, which no frame of a scenario does), `pick` with a
`"recipe"` (a machine recipe's file name, or `auto`), or `close`; `visual-examples/pipes.json`, `visual-examples/sawmill.json`); `visual-examples/smeltery.json` (`VOXEL_TIME=147`) films the alloy furnace charged with copper, tin and sand, the metal list, a faucet pouring into an ingot mold and the full cast; `visual-examples/bloomery.json` (`VOXEL_TIME=147`) films the tuyere hole, two landings on a bellows blowing a cold fire good and a pickaxe head hammered out, and `visual-examples/anvil-forge.json` (`VOXEL_TIME=147`) the stacks, the recipe lists, a pick and the hits that forge it. `chat` drives the chat input through `ChatInput` like a player's keys (`{ "op": "chat", "action": "type", "text": "/gi" }` opens the chat if needed and types; then `tab` and `backtab` (Tab and Shift+Tab, the command autocomplete), `send` (Enter) or `close`), and `visual-examples/chat-commands.json` (`VOXEL_TIME=147`) films the command-name popup, a narrowed item list, Tab cycling, the coordinates step, the usage hint and a `/summon` and `/help` run. `quests` drives the [P] quest book through `QuestBookInput` (`{ "op": "quests", "action": "open" }`, then `close`, `page` with a `"page"` id, `select` (opens the book on that quest's page, centered on it), `click` (a click on its node on the open page: a gateway opens its other page), `complete` or `earn` with a `"quest"` id (`equip` equips an unlocked, unfinished quest as the details panel's EQUIP does, so its requirements ride under the minimap; `complete` completes an unlocked quest as if its requirements were met, so its toast and children follow; `earn` completes it and every quest it depends on, the creative Shift+click, `QuestLog.ForceEarn`; `visual-examples/quest-mystery.json`), `zoom` with a `"factor"` and an optional `"at": [x, y]` canvas point, or `pan` with `"by": [x, y]`, a drag's canvas travel; the quest id is checked only when the step runs), `visual-examples/quest-pages.json` (`VOXEL_TIME=147`) films the pages, the lamps and a gateway from both sides, and `visual-examples/quests.json` (`VOXEL_TIME=147`) films the roots alone, a completed root revealing its children with the toast, a selected quest's details, a secret quest, a zoomed and panned view, the same view after closing and reopening, and the toast over the world. `map` drives the [M] map screen through `MapInput` (`{ "op": "map", "action": "open" }`, then `close`, `center`, `zoom` with a `"factor"` and an optional `"at": [x, y]`, `pan` with `"by": [x, y]`, `teleport` with `"at": [x, y]` (a creative right-click there; `visual-examples/map-teleport.json`), or `square`/`round`, which set the minimap's shape and save the settings like the screen's button), `waypoint` drives the waypoints over the open map through `WaypointInput` (`"action"`: `create` with an optional canvas point `"at": [x, y]`, `name` or `search` with `"text"`, `color` with a 1-based palette `"row"`, `confirm`, `back` (Escape), `list`, `show`, `share`, `edit` or `delete` with a 1-based list `"row"`, each one click, so a waypoint goes on the second `delete`, and `take`, a click on the newest waypoint card in the chat log; `visual-examples/waypoints.json`, which also films the compass and a death), `compass` drives the compass's panel (`"action"`: `open` with a compass in the main hand, `toggle` with an icon `"kind"` such as `waypoint`, for this run only, or `close`), a `player` step's `"action": "respawn"` presses the death screen's button after a real death (`damage` on the player), and `visual-examples/minimap.json` (`VOXEL_TIME=147`) films the square minimap, a brick ring and a waystone appearing on it after their remesh, mob pins, the round shape, the map screen following, zoomed, panned and zoomed out, and the cave slice underground; `visual-examples/tower-map.json` (`VOXEL_TIME=147`) films a tower map's toast and rim pin, three marked towers on the zoomed-out map, and the marks left after `towerdefeat` fells the nearest tower's king. `menu` (`{ "op": "menu", "page": "multiplayer", "sample": true }`) shows a main-menu page (`main`, `worlds`, `create`, `edit`, `confirm-delete`, `settings`, `multiplayer`, `add-server`, `direct-connect`, `confirm-delete-server`, `host`, `character`) or the `loading`/`saving` screen in place of the world, shows the loading screen over the world and lets its mosaic reveal the game (`reveal`: played at its real speed, or held at `"progress": 0..1` of the reveal for a still; `visual-examples/loading-reveal.json`, `VOXEL_TIME=147`, films the menu's and the loading screen's picture of one snapshot, eleven stills of the reveal, eleven of the plain ground's and one real play), opens the pause menu (`pause`, `pause-settings`) over it, or puts the world back (`close`), through `ScenarioMenus`; the `character` page takes a `"tab"` (a `CharacterCategory`, such as `body`, `facialhair` or `eyewear`) and a `"character"` object (`CharacterPageStep`: a `style` whose tile is clicked, `body`, `bust`, the eyewear's `side`, `twoColors` for an iris of its own per eye, `closedEye` (the button of its row, from 0), `accent` to color the accent, `default` for the piece's own colors, `rows` to scroll, a `hex` text, the preview's `yaw` and `zoom`, `randomize`, `leave`), and nothing it does is saved (`visual-examples/character-page.json`); `"sample": true` first fills the menu's world and server lists, fields and notice with long made-up entries (in memory only), `"backdrop": "snapshot"` or `"none"` puts the snapshot the run's pause menu took (`ScenarioMenus.SnapshotPath`, the scripted world having no save folder) or nothing (black) behind the menu, `"tab": "general"` or `"graphics"` opens that settings tab, and a `hover` lights a menu button. `visual-examples/ui-gallery.json` (`VOXEL_TIME=147`) films the black and the snapshot backdrop, every menu page with the sample, the pause menu, its settings, the loading and saving screens, and a quest's details with it equipped and its tracker under the minimap. `visual-examples/wildlife.json` (`VOXEL_TIME=147`) spawns deer, boars and a dire boar in goblins.json's clearing and films them calm under a flying camera, then reacting once the player lands among them, and `visual-examples/wildlife-flyers.json` (`VOXEL_TIME=147`) does the same for three crows and a dragonfly (aloft, resting on the ground, attacking); `visual-examples/wildlife-sleep.json` (`VOXEL_TIME=840`, a minute before sunset) films a herd and two crows awake, lying down one by one through the dusk and asleep in the last light. `visual-examples/hell-mobs.json` (`VOXEL_TIME=147`) spawns a hellbrute and a cinderwitch in a lamp-lit hell cavern and films them idle, casting and swinging, and `visual-examples/cave-mobs.json` (`VOXEL_TIME=147`) spawns each cave sub-biome's mob at its `cave-biomes.json` spot and films it idle and attacking. `visual-examples/skeletons.json` (`VOXEL_TIME=147`) spawns two skeletons in goblins.json's open forest clearing (a tower floor's dressing walls block a shot's line of sight) and films them idle, drawing and loosing an arrow, an arrow in flight and raking; `visual-examples/skeleton-warrior-dagger.json`
(`VOXEL_TIME=147`) films a skeleton warrior's held copper dagger three-quarter from its right, idle, walking and through
the stab. `garden` (`{ "op": "garden", "at": "room", "floor": 1, "index": 0 }`, `ScenarioGarden`) moves the camera into the Lost Garden nearest it, by its layout instead of by coordinates: `air`, `hill` or `mouth` from outside, a space (`entrance`, `hub`, `hall`, `room`, `stair`, `approach`, `bosshall`, `treasury`), a room of one purpose (`keyroom`, `puzzleroom`, `fightroom`, `restroom`), a `statue`, or a `gate`, `keygate`, `puzzlegate`, `fightgate` or `symbolgate` of that floor (1 to 3, 0 for any), the `index`th of its kind from 0. `puzzle`, `piece` and `hint` stand in the room of a puzzle, two blocks before its `index`th piece (flowers in the order that solves them; the pull stone is the last of the dials; a hidden wall's is its patch; a waterfall's are the pedestal and the pool) or before its mural, `onpiece` stands on top of it, and `gaze` looks past the head of the `index`th statue of a `watching` room to the button all of them watch (piece 0; the decoys are 1 and up); `bloomhall` and `staghall` hover by the boss in the hall of the nearest garden that has the Old Bloom or the Antlered One (`visual-examples/lost-garden-life.json` films the room mobs, both fights and the treasuries they open); `kind` (`flowers`, `hidden_wall`, `counting`, `holding`, `watching`, `channels`, `path`, `climb`, `waterfall`) names the puzzle, with no `floor` either upper floor does, and the step goes to the nearest garden that has such a puzzle, not just the nearest one (wait for it to load). A `path`'s tiles count along its way: an index past its end is its last tile, -1 a tile that gives way. `visual-examples/lost-garden-puzzles.json`, `lost-garden-puzzles-b.json` and `garden-watching-statues.json` use them. `visual-examples/lost-garden.json` (`VOXEL_TIME=147`) films one with it, with `/conquer lost_garden` through `chat`. `statue` (`{ "op": "statue", "pos": [x, y, z], "yaw": -90, "headYaw": 40, "headPitch": -20, "holds": true, "sign": "moon", "item": "item/apple" }`, `ScenarioStatues`; all but `pos` optional) stands a garden statue with its lower cell at `pos`, no garden needed, its `yaw` read like the camera's and its head's angles from its body (positive to its left and up); `statuecrumble` breaks every one stood so; `visual-examples/garden-statues.json` (`VOXEL_TIME=1494`) films every pose, a gift given and taken, and the crumbling. `gardenplay` (`{ "op": "gardenplay", "do": "finish", "at": "puzzlegate", "floor": 1 }`) does to that garden what players do, in singleplayer: `finish` the room at a place, or what opens the gate there (every room of the floor for the `symbolgate`), put a waiting `key` on the floor's ring, `click` a gate, or `solve` a puzzle of a `kind` whose answer a scenario cannot know (`channels` turned until the water runs, `holding` statues given what they want); `visual-examples/lost-garden-gates.json` films every gate, a key, a fight and the floor's scene with it. `towerclear` (`{ "op": "towerclear", "floor": k }`, floor 0 by default) clears floor `k` of the battle tower around the camera through `World.Landmarks.ClearTowerFloor` (its piles depleted, its bound skeletons killed, nothing owed), so its door opens on the next update; `visual-examples/battle-tower.json` (`VOXEL_TIME=147`) uses it to film a floor's piles, the skeletons they raise, the sealed gate and the opened stairwell, then a dark floor before and after three `setblock` torches. `setblock` (`{ "op": "setblock", "pos": [x, y, z], "block": name, "state": n }`) writes one cell of a loaded chunk (`"air"` clears it, whatever stands there; another block goes only where a placement may, into air, a fluid or a block a placement replaces); `visual-examples/mob-water-mirror.json` (`VOXEL_TIME=147`) uses it to lay a raft in the open sea and films a Skeleton King, a skeleton and a deer on it reflected in the water. `hidebody` (`{ "op": "hidebody", "on": true }`) turns the Hide Body in First Person setting on or off for the rest of the run without saving it. `bloom` (`{ "op": "bloom", "strength": 0 }`) sets the Bloom setting for the rest of the run without saving it, for before/after pairs (`visual-examples/bloom.json`). `fancyleaves` (`{ "op": "fancyleaves", "style": "balanced" }`, or `fast`, `fancy`; without `style`, `"on"` true or false is fancy or fast) sets the Leaves setting the same way and applies it at once (`LeafStyle.Apply`, which remeshes the leaves; a scripted run skips the gameplay frame that would); `fringedistance` (`{ "op": "fringedistance", "level": 0 }`, 0-3 for 32, 64, 128 blocks and All) sets the Leaf Fringe Distance the same way (nothing remeshes), `florapush` (`level` 0-3: Disabled, Player Only, All Players, All Mobs) the Plants Move Away setting (`visual-examples/flora-push.json`, `VOXEL_TIME=147`), and `visual-examples/fringe-distance.json` (`VOXEL_TIME=147`, `VOXEL_DEBUG=1`) films a forest at every level and ends on two rounds of 12 s holds per level at the perf-lab worldgen pose; `graphics` (`{ "op": "graphics", "preset": "low" }`, or `medium`, `high`, `ultra`, `recommended`) picks a graphics preset the same way, without saving, and applies its leaf style; `visual-examples/graphics-settings.json` (`VOXEL_TIME=147`) films both settings tabs, each preset, Custom after one edit, the recommended preset, the pause menu's Graphics tab and the world on Low and on Ultra; `visual-examples/fancy-leaves.json` (`VOXEL_TIME=147`, `VOXEL_DEBUG=1`) films an oak and a forest in all three styles and ends on two rounds of 15 s fancy/balanced/fast holds over the forest for an interleaved framerate read. `towerdefeat` (`{ "op": "towerdefeat" }`) marks the Skeleton King of the tower around the camera killed through `World.Landmarks.DefeatTower` (`TowerManager.DefeatAt` -> `MarkDefeated`), so the real collapse runs; `battle-tower.json` ends on the ruin it leaves, and `visual-examples/tower-collapse.json` (`VOXEL_TIME=147`) films the collapse itself (its rubble chips and the bricks it throws off, mid-fall, at the foot of the wall and on the finished ruin). `goblincamp` (`{ "op": "goblincamp", "pos": [x, z] }`) pitches a night's goblin camp at once on that column's ground
(`MobDirector.PitchGoblinCamp`: its lit fire and its goblins), night or not; `visual-examples/goblin-camp.json`
(`VOXEL_TIME=1494`) films one. `climate` (`{ "op": "climate", "gauge": "cold"|"heat", "level": 0..1 }`) sets the local player's climate gauge outright (`ClimateExposure.Set`), so a shot shows an exact level; out of creative the gauge then runs on from there (`visual-examples/climate-frost.json` films the frost crystals at 40, 70 and 100 %, a hit flash and the melt; `frostburn-vein.json` a frostburn vein). `altar` (`{ "op": "altar", "pos": [x, y, z] }`, an exact cell, required) right-clicks a tower altar through `World.Landmarks.UseAltar` and shows its toast (the ritual begins only once every floor is cleared); `visual-examples/skeleton-king.json` (`VOXEL_TIME=147`) clears the default tower's floors with `towerclear`, then films its altar, the ritual, the Skeleton King's rise and boss bar, its slam, its bone volley and a summon. `visual-examples/goblins.json` (run it with `VOXEL_TIME=147`) spawns two goblins in a flat forest clearing under a flying — and therefore immune — camera and shoots `windup`, `stones` and `charge`. `grow` grows a tree on the live world: `{ "op": "grow", "species": "oak", "pos": [x, z], "steps": n }` snaps the column onto the terrain (`ChunkManager.TryGroundHeight` + 1) and calls `World.Trees.TryGrowTree`, which hands it to `TreeGrowthWriter`: the writer rebuilds the tree rooted in that column from its wood state bytes (`TreeGraph.FromWorld`), or plants a sapling on the topmost ground at or under the aimed cell (never on a cloud or an overhang above it) when the column holds none of that species, runs `n` (> 0) pulses of `TreeGrower.GrowFurther` and writes the difference back (see `### Trees`). Like `spawn`, the species name is checked against `TreeSpeciesRegistry` only when the step runs. `visual-examples/trees.json` (run it with `VOXEL_TIME=147`) frames the oak, spruce and cactus, a cut limb and the leaves decaying after it, a felled trunk, grown oaks, saplings, a baobab and a stone pine, the baobab's wide-trunk cuts and fall, and the stone pine's bare limbs under their leaf pads. `visual-examples/wiki-*.json` (surface, far-biomes, highlands, water-land, hell, sky, night) are the wiki's screenshot scenarios, generated with their captions into `wiki/data/screenshots.json` by `tools/generate-wiki-shots.mjs` (each has its own `VOXEL_TIME` in its header; the night scenario starts in full night); `npm run shots` in `wiki/` converts the PNGs to the committed WebP. Scenario parsing is covered by `VisualScenarioTests`; prefer a scenario over ad-hoc scripts for screenshot verification. `drop` (`{ "op": "drop", "block": name, "count": n, "pos": [x, y, z] }`, `count` optional, 1 by default) pops `n` loose drops of the id at that point through `DropManager.SpawnAt`, as a broken block's loot pops, to film drops and their piles; `"pile": true` drops one pile of `n` instead. `throw` throws one of the selected item as Q does, or with `"all": true` the whole stack as Ctrl+Q (`visual-examples/drop-piles.json`, `VOXEL_TIME=147`). `fish` (`{ "op": "fish", "action": ... }`, a rod in hand) drives fishing: `menu` opens the bait menu and `bait` (with an `"item"` file name) picks a bait through `FishingInput` as a click does, `cast` (an optional `"strength"`, the wind-up 0..1, default 1) casts, `bite` forces the nearest calm fish onto a floating lure (`FishingManager.ForceBite`; a fish that already bit by itself passes, none near a floating lure stops the run), `hold` (`"side"`: `left`, `right` or `none`) holds the minigame's buttons and `reel` reels in; `visual-examples/fishing.json` (`VOXEL_TIME=147`) films the bait menu, the baited hook, a cast bobber with its line and the reel bar over the open sea. `VOXEL_DEBUG=1` starts with the X debug line already on, so such a run logs FPS, position and the profiler breakdown once a second.

`launch` (`{ "op": "launch", "block": "item/bone", "pos": [x, y, z], "velocity": [x, y, z], "gravity": 0 }`) sets a
loose projectile of that item flying from `pos` at `velocity` (blocks per second) under `gravity` of the throw gravity
(1 when omitted; 0 flies it straight) through `ThrowAction.Launch`: harmless, owned by no one, and it lands as a drop
like a throw. A slow one without gravity holds still enough to film a flight look up close;
`visual-examples/projectile-models.json` (`VOXEL_TIME=147`) films the `throwModel` items that way (a bone's tumble and
an ember shard frame by frame, both at speed five blocks off), then a cinderwitch's real ember bolt and a spawned
Skeleton King's bone volley from the orbit camera.

`view` (`{ "op": "view", "mode": "first"|"shoulder"|"orbit"|"side" }`) sets the camera mode. `"side"` is a
scenario-only framing (`Camera.TestFrameFromSide`): the camera stands to the player's right and looks across the lane
ahead of it, while the player keeps aiming along its own look, so a cast is filmed in profile.

`chestfill` (`{ "op": "chestfill", "pos": [x, y, z], "block": "item/flint", "count": 3 }`) puts items into the chest at that cell
and `glassfilter` (`{ "op": "glassfilter", "text": "flint" }`, `""` clears) sets the magnifying glass's search term as its
screen's CONFIRM does; the glass has to be in a hand for it to show (`visual-examples/magnifying-glass.json`).

`chestwobble` (`{ "op": "chestwobble", "pos": [x, y, z] }`) plays the locked-chest rattle on the chest at that cell
(`ChestLids.Wobble`; ignored while its lid is open or moving), what a locked or barred chest answers a hand with;
`visual-examples/chests.json` films it with the lid's open and close.

`amount` (`{ "op": "amount", "action": "take", "row": 1 }`) drives the "how many?" popup (`AmountMenuInput`) as a player
does: `take` a 1-based chest row, `deposit` or `throw` a 1-based inventory list row (each opens the popup at the `hover`
pointer, and a step that does not open it stops the run), `type` the digits of `"text"`, `press` a button named by `"text"`
(`one`, `half`, `all`, `cancel`, `confirm`) or `wheel` it `"row"` notches; `visual-examples/amount-menu.json` films a take, a
deposit and a Ctrl+Q throw.

`panelinput` (`{ "op": "panelinput", "action": "click", "hold": "shift" }`) works the open [E] panel at the `hover` pointer through the
handlers a player's hand reaches: `click` (with `"hold"` `shift` or `ctrl`), `press` and `release` (a drag when a `hover` between them
moved the pointer), `rightclick`, `key`, the number key of the 1-based hotbar `"slot"`, and `delete`, the Delete key;
`visual-examples/creative-chest.json` and `inventory-grid.json` use them.

`site` (`{ "op": "site", "action": "show", "block": "sawmill" }`) gives a big machine's ghost as its row in the crafting list does;
`"action": "place"` sets it down where the player looks. The `place` op then brings parts to it (`building-site.json`).

`book` (`{ "op": "book", "action": "hold" }`) drives the held Codex Arcana or Field Guide (it must be in hand: give it last, into the
selected slot): `hold` and `release` press and let go of right-click as `BookHold` reads it (the hold runs from
`LocalPlayer.UpdatePlayerModel`, so the scan fills in a scenario); `menu` opens the menu on `"page"` `aspects`, `study`
or `spells`; `close` shuts it; `aspect` chooses the aspect `"item"` names; `study` studies the carried item `"item"`, or a creature outright when `"item"` is its `mob/<entity>` key;
`discover` records the spell circle in `"text"` (`heart:a,b,c,d`, `_` for an empty seat) as cast; `rename` names the
spell in `"row"` with `"text"`. `visual-examples/arcana-book.json` (`VOXEL_TIME=147`) films the book in the hand, a
block scan frame by frame, a learned aspect, a mob scan, every menu page and the Deep Cave moment. The guide's pages, in
either book: `guide` turns to `"page"` `blocks`, `items`, `creatures` or `multiblocks` and, with `"item"`, to that known thing's
page (a creature by its file name); `search` types `"text"` (into the study page's field when that page is open); `layer` shows the plan up to layer `"row"` (1 on the
ground); `turn` drags it `"row"` texels to the right (negative: left); `notes`
turns a structure's page over; `show` presses SHOW IN WORLD or STOP SHOWING; `fix` right-clicks the block looked at as the
outline's corner; `meet` notes creature `"item"` as hit. `visual-examples/field-guide.json` (`VOXEL_TIME=147`, a flat test
world) films them all in both books.

The railway's ops (`track`, `cart`, `ride`, `cartspeed`, `railturn`; `visual-examples/railway.json`, `railway-breaking.json`, `railway-night.json` and `railway-chest-cart.json`) are listed in railway.md, the electric networks' (`wire`, `charge`; `visual-examples/electricity.json`) in electricity.md. `passenger` (`{ "op": "passenger", "entity": "camel" }`) seats a stand-in rider, drawn as a remote player, in the first
free seat behind the front of the nearest ridden mount of that kind (`World.Others.AddStandIn`), for a two-rider shot in
singleplayer. `tickspeed` (`{ "op": "tickspeed", "scale": 30 }`) runs the random tick, the weather draw and the drying racks that many times
faster (`RandomTickManager.Speed`, `DryingRackManager.Speed`; 0 holds them still, 1 is play), so a snowfall or a melt can be filmed in seconds;
`visual-examples/snowfall.json` (`VOXEL_TIME=147`) uses it with `/weather snow` to film a village spot before, during and
after a snowfall and a torch and a lava pool melting the frozen plain's snow. `guiscale` (`{ "op": "guiscale", "scale": 0.5 }`, 0 = Auto, else one of `GameSettings.GuiScales`) sets the
GUI scale for this run, never saved. `barrel` (`{ "op": "barrel", "pos": [x, y, z], "contents": { "liquids": { "water": 750 }, "items":
[{ "name": "item/bark", "count": 2 }], "progress": 0.4 } }`) sets down a barrel holding that, as a save writes it. `rack` (`{ "op": "rack", "pos": [x, y, z], "block": "windcedar_drying_rack", "item":
"item/raw_venison", "count": 2, "dry": 0, "salt": 2 }`) sets down a drying rack with a load: `count` of `item` (the rack's first
recipe without one), the first `dry` of them done, `salt` units rubbed into the rest one after another. `tame` (`{ "op": "tame", "entity": "camel", "saddle": true, "chests": true, "wild": true, "pos": [x, y, z] }`) tames the animal of that
kind nearest the camera (only an untamed one with `"wild"`) as a lucky feeding would, owned by the singleplayer
player, puts a saddle on it with `"saddle"`, empty chests on a kind that carries them with `"chests"` (`chest` with `"mode": "mount"` opens them), and moves it to the body center `pos` when given, so a ride can be filmed
without waiting on the feeding's odds; `visual-examples/mounts.json` (`VOXEL_TIME=147`) uses it to film feeding, a
saddle going on, a camel ridden in first person and from the shoulder, getting off, a dragonfly flown and landed, and a
tamed camel without a saddle.

The **DevStudio** (`dotnet run --project OpenGLTest.DevStudio -c Release`, same working-directory
rule) previews held items, entities, trees, machines and statues and edits the quest graphs. Its left panel
(`Widgets/SectionPanel`) opens one section at a time. A drop-down across the panel's top names every section in full:
one row whatever their number, so the viewport loses no room to it. Under it is a search field (`Widgets/SearchField`,
one for all sections, each list keeping its own query; Enter or Escape leaves it). `SearchList.Matches` is the one
matching rule: a display name or a content key, ignoring case. Items and blocks show the game's own hover tooltip
wherever their icon is drawn (`Widgets/StudioTooltip` over `ItemTooltip`), the quest page's icon row and requirement
icons included. `StudioSections` (GL-free, tested) holds what every section shows. **ITEMS** is the item grid with the
display sliders, and the player body: its mode buttons are **every player animation**
(`OpenGLTest.DevStudio/PlayerPreviewState.cs`, GL-free and tested): the poses IDLE WALK RUN SNEAK JUMP
S-JUMP LAND SWIM FLOAT SURFACE FLY, and the swings and reactions PUNCH HEAVY SLICE BACK CUT B-CUT CHOP THROW HURT EQUIP DEATH, CAST (the staff gesture), SELF (the staff cast on yourself: raised, then folded toward the chest with its tip turned back), LEDGE (the grippy gloves' ledge hold: a hang, half a climb, the slide back, a hang and the whole climb onto the top at the game's speeds), RIDE, FLY RIDE and FLAT RIDE (seated on a ground mount, on a flyer and on a broad flat back, `RidePose`), POUR (a crucible's pour held, then let go: lowered, tipped on the palm and righted again), TAP (a sap extractor held to a tap hole on a trunk ahead and taken away again), BOOK (the Codex Arcana held open, raised for a scan in the middle of the cycle; the book is posed in every mode while the Codex Arcana is the selected item, its page ink is not drawn here) and the dodges SLIDE L, SLIDE R, SLIDE B, SLIDE BL and SLIDE BR,
which replay on their own after a short rest. Each only feeds the real `PlayerModel` the inputs and
triggers the game does, so what shows is exactly what the game poses (a jump loop with the landing, a
swim that strokes as long as forward is held, a throw that charges, holds and releases, a death that
falls over and gets back up). **Use this tab first for any player animation change**: it is faster
than a scenario and shows the body from any orbit angle (the VIEW button switches to first person).
The blade modes (SLICE, BACK, CUT, B-CUT, CHOP) with a slice or sword item selected also draw the **slice
trail**: `PlayerPreviewState.Trail` is fed once per fixed step on the preview's own clock through the
`SliceTrailSampler` the program installs (posed with the display sliders' live values), so a scrub rebuilds
exactly the trail playing would have, and a paused or finished clock holds it as it stands.
The studio is drawn with the game's own UI kit (`StudioWidgets` over `BevelRenderer`: slim cast frames, plate buttons,
polished plates for whatever is on, sunken grid slots, titles in the display face and everything else in the body
face, one-line text shrunk then cut and paragraphs wrapped), on a canvas scaled to fit a 1600x900 reference
(`UiCanvas.ScaleFor`, the game's Auto GUI scale), so a larger window gets a larger UI; every layout and hit-test is
in canvas units. The right panel is sized to what its section
edits, and the animated sections (ITEMS, ENTITIES and MACHINES) share a **dock** along the bottom of the viewport: one chip per
animation mode (the player's, or the selected entity's clips) over the **timeline**
(`AnimationClock`, GL-free and tested): a **Progress** slider (seconds into the current play; dragging it
scrubs, and the clock stops while it is held), a **Speed** slider (x0 to x4 in steps of 0.1, 0 pauses) and a
**LOOP** toggle (on: a one-shot starts over and a continuous pose wraps; off: the play runs once and holds its
last frame). The clock steps the state in fixed 1/60 s slices, and a scrub restarts the state
(`IPreviewDriver.Restart`: a fresh `PlayerModel` / mob, already settled unless the mode shows the spawn) and
steps it up to the time, so scrubbing lands on exactly the frame playing would (a test asserts it for every
mode). Both preview states are drivers: each mode has a `Duration`, the clock turns their own replay off
(`Replay`) and owns it. `DEV_STUDIO_SPEED` / `DEV_STUDIO_LOOP` set the playback options at startup.
The `lantern` scenario op runs the actual right-click chain and opens its claimed lantern through `ChestInput`;
use `tab`, `search` and `row` to move owned fuel through the normal list. `held-lanterns.json` films empty/torch/lit
held lighting, storage, tooltip and placed access at night. DevStudio `DEV_STUDIO_SELECT=lantern` previews the
same raised carry pose and gravity-aligned hanging matrix as the game.

**ENTITIES** lists every `EntityRegistry` entry, each row with the entity's portrait (`Widgets/EntityPortraits`: the
quest book's entity icon taken once through `IconCapture` at the pixels it covers and kept as a texture until the UI's
scale changes; the QUESTS grid draws the same ones), and draws the selected one part by part
through its `EntityAnimator` (`DebugSceneRenderer.RenderEntity`). The shared chest model, then every chest's own (`chest_<name>`), is listed last, the shared one as "Chest"
(`DEV_STUDIO_SELECT=chest`) with the modes OPEN CLOSE WOBBLE: no entity, so each clip plays alone on its own clock,
exactly as a chest's lid shows it in the game (`EntityPreviewState.PoseParts`, a `ClipPose`), in the model's own
(wooden) skin. The mode buttons are data-driven: one
per clip in the selected model's `.bbmodel`, in file order, plus HURT (hurts the mob: the hit flash,
its recoil and the `hurt` clip as an overlay, listed once when the model has that clip). A wild animal's SLEEP
mode is not played as a one-shot: the preview puts the real `Animal` to sleep the way a client's mirror is told
to (`MirrorNetPosture` with `Animal.AsleepBit`), so it lies down, breathes and gets up as in the game. A mount (an entity with a `mount` object) also lists SADDLED:
the animal tamed and saddled (`Animal.MirrorBond`), standing idle with its saddle on (and its chests, where it can carry them); every other mode draws it wild,
without one, as the game does. For the goblin
they read IDLE WALK THROW MELEE HURT DEATH SPAWN, for the hellbrute IDLE WALK MELEE HURT DEATH SPAWN and for
the cinderwitch IDLE WALK THROW HURT DEATH SPAWN (its cast is named `throw`), for the skeleton IDLE WALK MELEE SHOOT
HURT DEATH SPAWN. A goblin, a hell mob, a skeleton or a
slime is previewed as the real `Goblin` / `Hellbrute` / `Cinderwitch` / `Skeleton` / `Slime` object driven like a client drives a mob it does not simulate (`Mob.AnimateMirror`, and
`NetworkSetState` for the walk velocity), so what the game layers on the clips shows too: the spawn pop,
the hit recoil, the death, the rigged mob's body pose (`RiggedMob.BodyEffect`, applied to every part, the
held flint and the entity file's `held` item, the skeleton warrior's dagger) and the slime's spring squash. The clipless slime offers IDLE HOP HURT SPAWN DEATH (it hops on
a hidden floor toward the camera and restarts). One-shot clips replay after a short rest, and the
preview consumes their events itself. Every entity is shown head toward the default camera: the model is turned by
`FacingYaw` and the previewed mob is given that yaw as its `Facing` (a crawler also a floor heading), so its body,
flinch and death agree with what is drawn. The dung beetle is authored head at +Z (it walks ball first, backward),
so `FacingYaw` does not turn it. The GL-free, tested state behind the tab is
`OpenGLTest.DevStudio/EntityPreviewState.cs`.

**MACHINES** (`Machines/MachineSection`) has two tabs, each a `MachinePreviewState` (GL-free and tested) whose rows carry
the block's icon. MACHINES lists every block whose model has moving parts (the shafts, wheels and powered machines;
the water wheel once, standing on its rim, never its flooded twin) and
the arcana works, MULTIBLOCKS every block with the multiblock renderer, drawn assembled (the stamp mill is on both).
`MachineSceneRenderer` draws the selected one as the world does. A block with parts keeps its housing still and each part
posed by `PartPose`: RUN (the network turns and the machine works), IDLE (it turns with nothing to work, so a working
stroke runs out to its rest) and STOPPED (the network stands, from mid-stroke: every part holds). A kiln-like multiblock
(the kiln, the alloy furnace, the boiler) and the bloomery are LIT, with their ember beds where the game lays them, or
COLD. The alembic's gas (`ArcanaWorkPreview`, the first fusion's two parents, drawn by the game's `ArcanaGasQuads`) is
RUN (a smelted batch lands every `SmeltSeconds`), STIR (two layers fuse with the swirl) or IDLE (they only roll), and the
orb table's orb fills (RUN) or is full (IDLE). All of it is on the shared timeline, and FACING steps through the block's
placed shapes. `DEV_STUDIO_SELECT=machine/<block>` opens the first tab that has the block, `multiblock/<block>` the
MULTIBLOCKS one (`DEV_STUDIO_ANIM=<mode>`, `DEV_STUDIO_FACING=<shape state>`).

**STATUES** (`StatuePreviewState`) poses a Lost Garden statue on its plinth, one grid entry a carved sign, with sliders for
the head's yaw and pitch (stopping where the neck does), the arms (0 hanging, 1 held out, the wrists turning on the
way) and the last tremor, and a button that lays each of the holding puzzle's gifts into its hands. `DEV_STUDIO_SELECT=statue/<none|moon|sun|star>`,
`DEV_STUDIO_STATUE=<yaw>,<pitch>,<arms>` (degrees, degrees, 0..1).

**TREES** lists every `TreeSpeciesRegistry` species and grows the selected one pulse by pulse over a
flat grass plane, at a fixed seed (`WorldSeed.Default` at first; DevStudio never calls
`WorldSeed.Apply`). The Step slider runs 0..the species' `MaturityStepsMax` and scrubs the growth
deterministically: each step is regrown from scratch in a fresh `VirtualTreeSpace` through
`TreeGrower.GrowSteps`, so dragging back and forth shows the same tree at the same step. STEP - and
STEP + move one pulse, MATURE jumps to the step this seed rolls for maturity
(`TreeGrower.MaturityStepsAt`, which is also where selecting a species lands), and REGROW (NEW SEED)
bumps the seed and keeps the step. Features (the buttress fins) apply only from that maturity step
on, so the mature step is exactly the worldgen tree (`GrowToMaturity`). Flat ground has no carved
cells, so the roots feature never shows here. The tree is rasterized with `TreeRasterizer` and meshed
by `CellBatchMesher` (`OpenGLTest/src/Chunks/Meshing/CellBatchMesher.cs`): the real chunk mesher run over scratch
chunks at the cells' real chunk positions, padded by a ring of empty chunks, so thin tree-wood tubes,
wide-trunk shells, the pixel-rim bevel, leaves and the biome tint look as in game, with no clipping at
16-block seams. `TreeMeshes` rebuilds the meshes only when the state's `Version`
moves, and `ToDisplaySpaceTint` rebakes the biome-tinted vertex colors for DevStudio, which
samples its atlas without the sRGB decode. The camera frames the union of the current and the
fully grown tree's bounds (`TreePreviewState.FitDistance`), so it stays steady while you scrub, and
the wheel off the grid zooms that framing. The GL-free, tested state is
`OpenGLTest.DevStudio/TreePreviewState.cs`.

**QUESTS** edits `assets/data/quests/*.json` (see "Quests (U-15)"), one page of the book at a time. The page list over the
canvas's left edge (`QuestPagePanel`, the in-game list's rows: quests that belong there + gateways visiting, a lamp for
unsaved edits) opens a page by a click, as do 1-9, PageUp and PageDown; every page keeps its own pan and zoom, and new quests
and labels land on the open one. With a selection each row shows MOVE (takes the selected quests or label to that page,
opening it: they keep their layout beside what is there, a quest the old page still depends on stays there as a gateway, and
the parents come along as gateways) and GATE (makes the selected quests gateways to that page, or takes them off it again,
refused while a quest there depends on one). A gateway is dragged on each page on its own, and a double-click on it opens its
other page. Linking to a quest that is not on the child's page makes the parent a gateway there (`QuestPlacement`). The page
files themselves (name, order, icon) are edited by hand. The canvas between the panels is the in-game book's
own drawing (`QuestBookRenderer.DrawGraph`, every quest shown, none complete) over the quests as edited: click a node to
select it (a click on empty canvas that does not pan clears the selection; Ctrl+click adds a node to the selection or
takes it out; shift-drag on empty canvas draws a box that selects every quest whose node center is inside it), drag it
to move it (dragging any quest of a multi-selection moves the whole selection, keeping its layout; a click without a
drag narrows the selection to that quest) (snapped to `QuestEditorState.SnapStep`, Alt for none), shift-drag to move every quest linked to it
(`QuestEditorState.ComponentOf`: its parent links followed both ways, so an unlinked quest stays put), right-drag from one node to another to make the second depend on the first (dropped on empty canvas, it adds a
quest there that depends on the first, a self link, a duplicate or a cycle is refused), click a line to select that link (the panel names which quest depends on which, SWAP DIRECTION turns it around unless
that would close a cycle, DELETE LINK or Delete removes it), double-click empty canvas to add a quest there, drag empty canvas (or middle-drag anywhere) to pan, wheel to zoom. The
top bar adds a quest or a label at the view center (a new file once saved), undoes, redoes, saves and reverts. A label
(see "Quests (U-15)") is also added by a shift-double-click on empty canvas, selected by a click on its text (gold
outline), dragged to move it, and edited in the right panel: TEXT (`\n` types a line break), SIZE and COLOR dropdowns,
SAVE / REVERT / DELETE LABEL (Delete too); labels save, revert and undo like quests (`QuestLabelDocument`, both on the
generic `EditorDocument`), and the selection box and group drags stay quest-only. With several quests selected the right panel lists them instead (icon and title, the wheel
scrolls a long list, a click on a row opens that quest alone) over DELETE N QUESTS; Delete removes every selected quest
as one undo step. The right panel edits the selected quest's id (committed on Enter or leaving the field; a rename
follows every parent link), title, description, shape (AUTO/HEX/CIRCLE), readable, any-of, UNLOCK (the `unlock` mode, a
dropdown), SHOW (the `reveal` mode, a dropdown; on a root, which the game always unlocks and shows, both read ALWAYS and
are disabled, and the editor keeps a root's fields empty, so a root that gains its first parent starts at the defaults
while a quest that already has parents keeps its settings), icon and requirements: a type
dropdown (the reusable `UI/Widgets/DropdownState`, drawn by `DropdownRenderer`) picks any requirement type (`QuestRequirementFields.Types`), the target field takes an item (or `#tag`, which adds a label field), a block
or an entity, `-`/`+` set the count (the icon of what is named stands beside them), PICK arms the left grid for the target (NEXT MOB steps a kill through the registered
entities), and a plain grid click sets the icon. The QUESTS section's left grid has ITEMS / BLOCKS / ENTITIES toggles under the search field, which matches the quest name too (`QuestIconPicker`); entities show as their model in its rest pose, turned to face the screen's left from slightly above (`UIRenderer.EntityIcons`, the same renderer as the game's quest book), and can name a kill requirement or the icon (`entity/<name>`). A grid entry dragged onto the panel lands on what is under it, outlined gold where it fits and red where it does not (`QuestEditorState.Accepts`: obtain, craft and quench take an item or a block, break, place and build a block, kill, tame and ride an entity; a tame or ride with an empty target means any animal): a requirement row names it, the rest of the requirements area adds a fitting requirement (obtain an item, break a block, kill an entity, as one undo step), and the icon row sets the icon; dropped on the canvas an entity adds a quest that shows it and asks to kill it. Dragging a grid slot onto the canvas adds a quest where it is dropped,
with that icon, titled after it and asking to obtain it. UNDO and REDO (Ctrl+Z, and Ctrl+Y or Ctrl+Shift+Z) step through `QuestEditHistory`: every change that alters the
quests is a step (one typed field or one drag is one step, a refused edit or a save none; REVERT ALL is a step too), and a
new change after an undo drops what was undone; an undo never touches the files, so a quest saved since reads as unsaved
again. Delete removes the selected quest and every link to it, Ctrl+S saves,
Escape clears the selection. Every edit recompiles through `QuestLoader.Compile`: an error is listed in red under the
canvas and its quest ringed, and SAVE ALL refuses until it compiles. SAVE ALL writes only the changed quest files through
`QuestWriter`, in the shipped files' layout, so an unedited quest writes back unchanged (`QuestWriterTests`), and deletes
the files of deleted quests and the old file of a renamed one (a deletion or rename touches the disk only on save). Each
`QuestDocument` keeps its quest as its file holds it (`Saved`, under `SavedId`), so a quest with unsaved edits is known (a
gold corner mark on its node, `*` after its heading): SAVE QUEST writes that quest's file alone, refused when the files
would then not load (a rename its saved children still name: save all instead), and REVERT QUEST puts back its saved
version, id and links included, or removes a quest never saved. REVERT ALL (click again on CONFIRM? within 3 s) re-reads
every quest file from disk. Closing with unsaved edits only logs a warning. The rules are
`OpenGLTest.DevStudio/QuestEditorState.cs` (GL-free, `QuestEditorStateTests`), the page is `QuestEditorPage.cs` and its canvas
`QuestEditorCanvas.cs`. The game
reads the files at startup, so restart it to play an edit.

Environment variables for scripted captures (`StudioLaunch`):
- `DEV_STUDIO_SELECT=<item|entity|species>` tries the item grid first, then an entity by name or
  display name (switching to ENTITIES), then a tree species by file name (switching to TREES). A
  `tree/` prefix (`TreePreviewState.NamePrefix`) skips the first two, which is how `tree/cactus`
  reaches the species past the `cactus` block. `entity/<name>` (`EntityPreviewState.NamePrefix`) goes straight to
  the entities, for one that shares its name with an item (`entity/training_dummy`). `quest/<id>` opens QUESTS with that quest selected and
  framed, and a bare `quest/` opens it with nothing selected. `machine/`, `multiblock/` and `statue/` are under
  their sections above. An unknown name logs a warning.
- `DEV_STUDIO_SEARCH=<text>` types into the search field of the section the others opened.
- `DEV_STUDIO_SECTIONS=1` starts with the section list dropped down.
- `DEV_STUDIO_POINTER=x,y` holds the pointer at a canvas position (of 1600x900 in the default window), so a capture
  shows a hover look or a tooltip.
- `DEV_STUDIO_TREE_STEP=<n|mature>` pins the TREES step (an integer, clamped to the slider range,
  or `mature`). Without it a selected species shows its mature tree.
- `DEV_STUDIO_TREE_SEED=<n>` grows the TREES species from that world seed (as REGROW steps it), applied
  before the step, so `mature` shows that seed's worldgen tree.
- `DEV_STUDIO_ANIM=<clip|hurt|hop|spawn|death|...>` picks the entity mode, or on MACHINES the block's. An unknown mode logs a
  warning listing the valid ones.
- `DEV_STUDIO_PLAYER_ANIM=<mode>` picks the player animation (`idle`, `blink` (standing until the first blink is over), `walk`, `run`, `sneak`, `jump`,
  `sprint jump`, `land`, `swim`, `swim idle`, `surface`, `fly`, `punch`, `heavy punch`, `slice`, `slice back`, `cut`, `back cut`, `chop`, `axe`, `axe split`, `hammer`, `throw`,
  `hurt`, `equip`, `death`, `cast`, `book`, `bandage` (the selected heal item's wrap, on its use time, to the heal and the fade), `bandage abort` (the same let go at 55 %), `channel` (a cast into a held channel's pose and out; a staff's blossom opens with it), `glide` (under the first registered glider: opened, a turn each way through a dive, folded), `parachute` (the same under the first registered parachute, leaning to each side), `guard`, `shield guard`, `heavy`, `whip` (the selected whip wound up, held to the full and cracked at its range), `whip cancel` (let go in the wind-up), `slide left`, `slide right`, `slide back`, `slide back left`, `slide back right`) and selects the ITEMS tab. An unknown mode logs a warning listing them.
  With a pickaxe selected, `punch` previews its mining arc at its own hit interval.
- `DEV_STUDIO_SPEED=<0..4>` and `DEV_STUDIO_LOOP=<0|1>` set the timeline's speed and loop at startup.
- `DEV_STUDIO_SHOT=<png path>` saves one screenshot and closes. Without `DEV_STUDIO_SHOT_AT` it
  fires on an early frame, so a one-shot is caught near its start.
- `DEV_STUDIO_SHOT_AT=<seconds>` (with `DEV_STUDIO_SHOT`) steps the simulation a fixed 1/60 s per
  frame and captures once that much animation has run, so a given instant of a swing is the same every
  run (a slice's strike is at about 0.4 s into a mode, its first play starting at once). Run it from
  `OpenGLTest/` like the game: `DEV_STUDIO_PLAYER_ANIM=slice DEV_STUDIO_SHOT_AT=0.3
  DEV_STUDIO_SHOT=visual/debugger/slice.png dotnet run --project ../OpenGLTest.DevStudio -c Release`.
- `DEV_STUDIO_VIEW=first` starts the ITEMS view in first person.
- `DEV_STUDIO_BAIT=<item file name>` (e.g. `worm`) hangs that bait on a held fishing rod's hook; without it the hook is bare.
- `DEV_STUDIO_ORBIT=yaw,pitch[,distance]` pins the orbit camera in degrees (the default is 30,12) and optionally its
  distance in blocks (default 4.5, up to 20; a boss needs ~13): yaw 0 sees the
  player from behind (the model faces -Z), 90 from the side, 180 from the front, which is where a limb coming
  off the body shows.
- `DEV_STUDIO_LOOK=yaw,pitch` pins the first-person look angles.

The app opens a window and grabs the mouse. Controls: WASD to move, mouse to look, Space to jump, `C` to toggle creative mode (placing costs nothing, breaking drops nothing; double-tap Space toggles flight, but only while creative — flight is noclip and Space/Left Ctrl move up/down while flying), Left Shift to sprint (1.5x on foot, 10x while flying), hold left-click to punch first, then mine: a mob (a slime or a goblin) inside the forward punch cone (3 blocks, 30° half-angle, line of sight required; only the nearest is hit) takes the held item's `entityDamage` (1 bare-hand, 2 for the primitive tools, 5 for the copper tools, 6 for the obsidian dagger) and a knockback shove instead of being mined through (an item declaring `attack: "slice"` — the obsidian dagger — instead swings a two-phase blade sweep: each click hits the nearest two mobs in the forward hemisphere of the same reach, the buffered return swing lands at half power, and the arm and blade are carried across the front; an item declaring `attack: "sword"` — the iron sword — swings a three-swing chain instead: a diagonal cut and a rising back cut over the same hemisphere, hitting the nearest three, then an overhead chop on the one mob under the aim at the highest power and a heavier shove, each continued by a click let go while the last one plays or shortly after it ended, while a button held down charges the heavy blow instead, see `SwordCombo`/`SwordSwings`/`HeavyCharge`), while a clear cone mines the targeted block (hit-based: one hit per the held item's `tool.hitDelayMs` (300 ms bare-handed or with no declared pace; punches stay at 600 ms), deals the item's `blockDamage`, 0.5 bare-hand (both only on a block the item is a right tool for: any other item mines like the bare hand, see the block `tools` row in content-blocks-items.md), against the block's float `hardness`, declared in its JSON - 5 for most blocks, 8 for malachite ore, 24 for a full-cube trunk of the `tree_wood` logs and 1 for leaves; a tree-wood cell scales its block's `hardness` by the thickness in its `WoodState` (`Mining.HardnessOf`: `hardness * (tipHardness + (1 - tipHardness) * thickness / WoodState.FullCube)`, so the thinnest wood keeps `wood.tipHardness` of it and placed, detached wood is as hard as a trunk), and `0` means it pops on first contact like a pebble; a block with `requiresTool` and a `tools` dict needs a listed tool tag at or above its required tier, and the wrong tool whiffs for 0 damage and no progress; damage resets if you release, switch target or switch tool; instant while creative, which ignores the gate; a click with no block under the crosshair still swings the fist); a stepped crack-sprite overlay drawn on the block's faces via `break-*.glsl` from `assets/textures/environment/break_progress.png` (8 stacked 32x32 frames, the top one blank); each hit pops the block out and back via `SelectionPasses.RenderBlockPop`), right-click to place the selected block or, when the selected slot holds an item with a `use` action, to use it (the bucket scoops a water source and pours it back out — see the item schema below; with a spell staff held, right-click casts its selected spell slot instead and never places, and Left Ctrl + mouse wheel cycles that slot while the plain wheel still moves the hotbar; right-clicking a spell table with a staff in hand opens the circle screen instead, where clicks lay orbs into a circle and pick a slot and BIND/CLEAR write it, E or Escape closes it, the wheel and world clicks are held off while it is open, and without a staff a toast says to hold one), 1-10 to pick one of the 10 hotbar slots, `E` for the inventory: two panels side by side. The **inventory list** on the left has four filter chips (BLOCKS, TOOLS, MISC, GEAR, each with its shared cap, 2048/8/2048/64): each chip toggles its category, and with none on the list shows them all, grouped by category and name-sorted (`InventoryView.Filters`, `InventoryTabs.Entries`); its search field names the owned items of the shown categories, ranked with prefix hits first; hovering any listed row, a search result included, shows the item's tooltip; click a row to preview, click a hotbar slot to equip, same item again to unequip, or right-click a row or a result to equip it in one click (`RowEquip`: a tool or a stackable into the selected hotbar slot, gear worn or taken off). The **side panel** on the right has two pages (`SidePage`): CRAFTING, with its own recipe search (a recipe whose result or ingredient matches; Up/Down pick a row and Enter clicks it) and the crafting list, one row per item (see "The crafting list" in `recipes-and-metalworks.md`), and EQUIPMENT, the worn gear's slots and stats with the picked item's preview; a survival player only ever sees the items it holds an ingredient of, in the list and the recipe search alike, and the CRAFTING button counts the makeable out of those; an open chest's card takes the side panel's place. The world keeps running and `E`/Escape closes it, and a focused field takes the keyboard so typing never moves the player. `C` creative mode turns the same list into the **whole item catalog** (`CreativeCatalog`) - clicking a row grants one, each row's `[+1]` / `[+10]` / `[+100]` button grants that many, and a red `[X]` clears the id's counts (`Inventory.RemoveAll`), all through the ordinary `Inventory.Add`; a tool or gear kind never stacks (`Inventory.IsInstanceKind`): its row always reads 0 and carries only the grant buttons, and each owned instance is a row of its own right under it, whose only button, `[X]`, removes that one instance (`Inventory.RemoveTool`, the instance form of the `CreativeClear` intent) and whose body picks it (`InventoryPanelLayout.ShowsCatalogButton`); a search's item results list the same rows with the same buttons - while the crafting page keeps listing every recipe and its count reads craftable/total. `T` opens the chat (type, Enter sends, Escape closes, the arrow keys walk sent messages; while it is open the keyboard is captured so the player never moves while typing, and the cursor is free with the look held, so a click places the input's caret and a click on a link in the log, such as `/locate`'s coordinates, fills the input with its command without sending it) and works in singleplayer and on a server. `X` to toggle debug logging
           (FPS/position/water state to console), `P` to open the quest book (drag to pan, wheel to zoom, click a quest for its details, 1-9 or the list for a page; see "Quests (U-15)"), Escape to open the pause menu (it freezes a singleplayer world only; connected, the world runs on behind it) (RESUME / SETTINGS / SAVE & QUIT;        Escape on its settings page steps back to it, and on the main page resumes). SAVE & QUIT presents a `Saving...` frame, calls `World.SaveAndDispose` on the next update and returns to the main menu's worlds page. None of these keys act while a world is still loading.

`X` also raises the **frame profiler overlay** under the FPS counter, and prints the same
snapshot to the console once a second so a headless run's log carries it. Its header rows include
`mem <MB>  heap <MB>`: the process working set (GL driver buffers included) and the managed heap,
sampled once a second (`mem ws/heapMB` on the console line). Console writes go
through the async `Log` queue (`OpenGLTest/src/Core/Log.cs`), so a slow terminal never stalls the
frame that logged; `Log.Shutdown` drains it on exit. Each row is a section
of the frame — `camera`, the three `chunk*` rows from `ChunkManager.Update`, `lod`, `entities`,
`fluidWake`, `fluidTick`, `leafDecay`, `randomTick`, `raycast`, `breaking`, plus the `progUpdate` input shell (`GameplayInput.Update`) and the
`player` spawn/animation shell on the update side (right-click use/place work and console
logging (`DevDiagnostics.LogDebugLine`) are split out as `usePlace` and `debugLog`, and the autosave of a store-backed world is
the one `save` row, see "Saves" below), then `lighting`, `shadowNear`/`shadowFar` (the two
cascades: `ShadowPass.RenderShadows` times itself, split at the far cascade's FBO bind because
`TIME_ELAPSED` ranges cannot nest, so their sum is the whole shadow pass; `shadowFar` is
the share of the far casters due that frame, about the same every frame, and the whole far box on a frame that has to draw a
map at once — see "Far shadows glide" in `rendering.md`; the GPU
query ring is `ChunkDrawBatch.Slots + 2` deep, past how far the CPU can run ahead, so a GPU-bound frame's results
still arrive instead of reading `--`), `reflect`,
`lodPass` (the far terrain), `worldPass`, `entityPass`, `aoPass` (contact AO, see below), `waterPass`, `selectPass`, `postPass` (the tonemap resolve, see
"Linear lighting" below), `uiPass` on the render side,
and the `rendShell`/`screenshot`/`publish` frame shell —
with its average and worst millisecond cost over the last second; `other` is the wall time no
section claimed (buffer swap, window pump, OS/GC jitter). The header carries the frame time and FPS, the CPU
sum against the GPU's own `TIME_ELAPSED` measurement of the whole frame (`--` until the first
query comes back), GC collections per second and the loaded/visible chunk counts. CPU timings are
collected every frame; per-pass GPU timing is gated (`GpuTimingGate.ShouldTime`, latched once per
frame in `GpuPassTimer.BeginGpuFrame`) — every frame while the overlay is up, and one frame in
`PostProcessConfig.GpuTimingIdleInterval` while it is down, which keeps enough samples in each
once-a-second window that the snapshot standing when `X` is pressed already carries GPU figures.
The caveat is that a pass which does not run every frame (`selectPass`) can collect no samples at
all across an overlay-down window and read `--` in that first snapshot. The overlay's own glyph
draws land in `uiPass`, so compare that row with `X` on and off before reading it as a baseline.
Under the table an info block (`UI/Hud/DebugInfoLines`, built by `WorldRenderer.DebugInfo` only while the overlay is up) shows the
eye column's surface biome (`LocalPlayer.EyeSurfaceBiome`, which a client mirrors from the server's status, so it needs no seed; "Bamboo forest" inside one, `EyeInBambooForest`),
the sun and block light at the eye cell (`EntityLight.Sample`), the chunk and the local cell of the feet, and the facing (octant,
compass heading, pitch). The targeted block's id, state byte, chunk and cell are the look-at label's debug lines
(`TopStripRenderer.DrawLookLabel`). `visual-examples/debug-overlay.json` (run with `VOXEL_DEBUG=1`) films it.
`Program.OnLoad` and the `RenderManager` constructor each print one startup line — build
configuration, debugger, GC mode and CPU count, then the GL
renderer, vendor and version (a 4.6 core context, or the Vulkan device and driver) — so a measurement always
records which build and which GPU produced it. Timing lives in `OpenGLTest/src/Core/FrameProfiler.cs`;
wrap new work in `FrameProfiler.Begin`/`End` (main thread only) rather than adding another ad-hoc
stopwatch.

**Deep profiling.** The console line adds two things the overlay has no room for: every section ends in
`xCalls^maxCalls` (Begin/End pairs per frame, window average and worst frame), which tells one large call
from many small ones, and the header carries `gcp <ms> max <ms> g<gen>` (the window's summed blocking GC
pause and its longest single GC with that GC's generation, so a hitch that lands in a random section can be
pinned on the GC). `VOXEL_TRACE=<file.json>` (`Core/TraceRecorder`) keeps every section call on the main
thread plus `TraceRecorder.Zone` spans on any thread (`chunkGen`, `meshBuild`, `lodBuild`, the `light.*`
split of the `lighting` row, and `gc0/1/2` pauses) and writes a Chrome trace at exit, for
https://ui.perfetto.dev or `tools/profiling/analyze-trace.py <log> <trace>` (per-call percentiles, worst
frames with their sections, worker busy time); off it costs one bool test. For method-level hotspots on
every thread, run the game under `dotnet-trace collect --profile dotnet-sampled-thread-time,gc-collect -o
x.nettrace -- ./bin/Release/net10.0/VoxelEngine.exe` (a global tool), `dotnet-trace convert --format
speedscope` it (pass absolute paths; it appends `.speedscope.json`), then
`tools/profiling/speedscope-hotspots.py <file> [focus...]` (per thread group: exclusive and inclusive share of
busy time, children of each focus method) and `speedscope-callers.py <file> <thread-signature> <method>`
(which engine callers a runtime frame such as `ZeroMemoryInternal` or `Monitor.Enter_Slowpath` comes from).
`visual-examples/perf-explore-surface.json` and `perf-explore-underground.json` are the matching fly-around
scenarios (settle, cruise, 10x sprint, on foot; cave biomes, shallow caves, hell). The `lighting` row is
mostly `light.fence`, `ChunkDrawBatch.BeginFrame`'s fence wait: CPU time spent waiting
for the GPU to catch up, so a large `lighting` with an idle CPU means a GPU-bound frame, not slow lighting.

**Benchmarking.** `python tools/perf-bench.py run` is the measuring tool for a performance claim; the `X` overlay is for
looking around. It plays `visual-examples/perf-bench.json` (about a minute: settled at spawn, a sprint flight that streams,
the settled cave biomes) and prints per phase the fps, the 1% low, p50/p99/worst frame, CPU work without the fence wait, GPU
time, GC, whether the CPU or the GPU held the frame (the share of frames that waited on the GPU fence), the costliest CPU and GPU rows, and what the slowest frames spent their
time in. `--exe before=<root> --exe after=<root> --rounds 4` runs two Release checkouts interleaved (every other round
backward) and gives each row's difference with a 99% interval and a verdict (FASTER, SLOWER or noise). `--arms` compares inside
one process, which is far more sensitive than two runs: `--arms "high;high,shadows=off"` prices graphics options that are read
per frame (not the leaf style, which remeshes, and render scale only alone: it rebuilds its targets on every switch and disturbs the arm after it), and `--arms 2` alternates prototype code that
branches on `FrameArms.Current` (tag it `// TEMP-DIAG` and strip it). `--env [NAME:]KEY=VALUE` sets a variable for every build or for
one, to compare a runtime knob on the same checkout (the tool clears every other `VOXEL_*` variable first), such as the
renderers: `--exe gl=. --exe vk=. --env gl:VOXEL_RENDERER=opengl --env vk:VOXEL_RENDERER=vulkan --rounds 4`. `report <folder>` prints a finished run again. Under it
sit `VOXEL_FRAMELOG=<file.csv>` (`Core/FrameLog`: one row per frame, every section's CPU and every pass's GPU time booked to
the frame that issued it, the fence wait and the GC pause apart; it times the GPU every frame without the overlay, whose own
glyphs cost `uiPass`) and `VOXEL_ARMS` (`Core/FrameArms`: blocks of frames per arm; the report drops the frames after a
switch). A `VOXEL_TRACE` timeline splits the big sections into zones: `world.walk/sort/fill/draw`, `shadow.mobs/walk/sort/fill`,
`mobs.gather/draw/update/separate`, `lod.cover`, `map.scan`, `caves.walk`, `lanterns.sweep`, `fires.stations/lavaVents/torches`,
`light.fence` and the `lodScan` worker. A scenario's `mark` steps name the phases; `travel` is skipped. `--scenario perf-hosted` measures hosting: a scenario with a top-level `"hosted": true` hosts a throwaway world of the default seed (`App/ScriptedHost`, in the temp folder) and plays it as the joined client, and the rows `hostWorld`, `hostNet` and `clientNet` hold the server's world, its network pump and the client's network frame (`FrameProfiler.BeginWhole` keeps the server world's own sections out of the client's rows). Keep other GPU work off the machine during a run.

**Where each far-LOD size begins.** `VOXEL_LOD_TINT=1` (`Lod/LodLevelTint`) colors the levels apart: 2-block cells red, 4 yellow, 8 blue, a chunk a
block magenta, real chunks as they are. The color is baked into the meshes, so it works on both renderers and is set for a whole run.

**A small card.** `VOXEL_GPU_MEMORY=<card MB>[,<shared MB>]` caps what the Vulkan renderer's sparse pages may take of the card and of
the memory it shares with the system, to try the paths of a full one (see "The Vulkan renderer" in `rendering.md`).

**Worldgen minus a feature.** `VOXEL_WORLDGEN_OFF=trees,noisecaves,towers` (`Config/WorldgenSwitches`) generates the world
without the named features, to price what each one costs a frame: the names are the `*Enabled` flags of the worldgen config
classes without "Enabled", in any case (a class with a bare `Enabled` goes by its class name: `scorch`, `spire`). Each
feature switched off logs a `Worldgen: ... is off` line, so a misspelled name shows by its missing line. Unset, the world is byte-identical. It is another world,
so use it with scenarios only, never on a save.

**Test worlds and the perf lab.** A scenario with a top-level `testWorld` object plays in a
`Chunks/Sources/TestWorldSource` instead of worldgen, so a capture measures one feature alone instead of
everything worldgen overlaps. Its fields (`TestWorldLayout.Parse`): `floor` (`{ "top", "block", "fill",
"thickness" }`, defaults sea level, grass, dirt, 4; omit it for a void), `pad` (`[x, y, z]` or false; a void
gets one stone at the origin at sea level to stand on), `padBlock`, `biome`, `farLod` (default: on over a floor,
off in a void), `naturalMobs` (default false: `MobCaps.NaturalSpawns` goes off and the scenario's `spawn`
steps are the only mobs) and `shapes`, stamped in order (a later one wins a cell): `{ "shape": "box", "block",
"min": [x, y, z], "max": [x, y, z] }`, `{ "shape": "sphere", "block", "center": [x, y, z], "radius" }` and
`{ "shape": "cylinder", "block", "center": [x, z], "y": [y0, y1], "radius" }`; `"block": "air"` carves, and an optional `"state"` is the cells' state byte (a stair's facing, a beam's axis).
`structures` stamps structure templates over the shapes: `{ "name", "pos": [x, y, z], "turns": 0-3 }`, `pos` the lowest
north-west corner of the template's box. Each
column reports its topmost solid cell and topmost fluid cell as its height and water level, so the ground snap,
the fluid wake and the far LOD read the test world, and a `water` box dug into the floor lies still like a lake
(keep the floor deeper than the pool, or its bed is the void and it drains). The floor sits at sea level
because the planar water mirror only reflects there (`RenderManager.WaterPlaneY`). The player spawns standing on
the origin column. `spawn` and `grow` take an optional `"grid": [nx, nz]` and `"spacing"` (default 8) that
repeat the step over a grid from `pos`, and `mark` (`{ "op": "mark", "name": "water-view" }`) logs
`perf-mark <name>`. `tools/perf-lab.ps1 [-Scenario a,b]` runs `visual-examples/perf-lab/*.json` (void, flat,
flat-nolod, water, shapes, trees, mobs, workshop (1,600 drive shafts, in view and out of it), fell (three mahoganies felled; the fell frame is the `breaking` row), gravel-sheet (one block mined under 4,608
hanging gravel blocks; `visual-examples/gravel-cascade.json` with `VOXEL_SEED=639535579` is a natural one) and the
generated world as the reference) with `VOXEL_DEBUG=1`, averages
the `perf` lines after each mark (the first dropped, as its window straddles the mark) and prints one row per
phase (frame, fps, CPU, GPU, chunks, the costliest sections) plus a `results.csv` with every section. Compare
rows of one run (machine clocks drift between sessions), and set the generated world's settled row against
the sum of the isolated ones. To price a graphics feature, `-Graphics 'high;high,shadows=off'` runs every scenario
once per variant back to back and `-Repeat 3` interleaves rounds (round 1 of every variant, then round 2), adding a
summary over the rounds with the GPU column's range. Each variant is a `VOXEL_GRAPHICS` value
(`Settings/GraphicsOverride`, applied by `DevDiagnostics.ApplyGraphicsOverride` after the saved or recommended
graphics are in, never saved unless the settings page saves): comma-separated tokens applied in order, a preset
(`low`, `medium`, `high`, `ultra`, `recommended`) or `option=value` with a `GraphicsOptions` member name, case
ignored (`shadows=off`, `cloudopacity=0`, `reflectionindex=2`, `fardistance=0..3`, `leaves=fast|balanced|fancy`, with `fancyleaves=on|off` still accepted); unknown tokens are logged and skipped. Without it a
scripted run uses the settings file, which differs per machine and session, so pin `high` for comparable rows. On a
shared machine the whole-frame `gpu` column swings with other processes' GPU work; compare per-pass GPU rows, or
alternate the two cases inside one process.

**Releases (GitHub Actions).** `.github/workflows/release.yml` builds and publishes game builds, and only when asked:
a push to `master` where **any commit message of the push contains `[release]`**, or a manual run (Actions tab, "Release",
"Run workflow"; it releases the branch's head commit). Anything else skips the job. It installs the .NET 10 SDK, runs the
headless tests **informationally** (`continue-on-error`: master carries known failures, so a red test run never blocks a
release; read the log), then `dotnet publish`es the game (`OpenGLTest/VoxelEngine.csproj`) and the dedicated server
(`OpenGLTest.Server`) for `win-x64` and `linux-x64`, self-contained (no .NET install needed) and precompiled
(`PublishReadyToRun`: the first minute of a game otherwise runs on unoptimized JIT code, and a local build hitches 1 to 10 ms now
and then while the JIT replaces a busy method on the main thread; see "How to measure" in `plans/PERF.md`). The csproj copies `assets/`
next to the executable and the game reads it from its working directory; the server publish carries the game assembly and
`assets/` too, where `AssetRoot` finds them. Each build is zipped (`VoxelEngine-<rid>.zip`, `VoxelEngine-Server-<rid>.zip`)
and attached to a GitHub Release tagged `build-<yyyymmdd>-<short sha>`, whose notes are the push's commit messages. To
release: end a commit message with `[release]` and push it to master.
