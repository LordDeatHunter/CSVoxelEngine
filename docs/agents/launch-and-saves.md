# Launch flow and saves

The main menu / loading / playing flow, the save folder layout, and the persistence rules (chunk save ordering, autosave, teardown). Moved out of AGENTS.md; text unchanged.

**Launch flow.** The game boots to the **main menu** with the cursor free (`Program` owns an
explicit `AppScreen` of Menu / Loading / Playing / Saving; every page rule, key rule and store
call lives in the GL-free, tested `MainMenuController`, drawn by `MenuRenderer.DrawMainMenu`
through `UiPasses.RenderMenuFrame`, which writes framebuffer 0 directly with no HDR pass,
lighting or GPU timer). Behind the menu is a backdrop (`MenuBackdropRenderer`): the most recently played
world's `backdrop.png` (`WorldBackdrop.Latest`, re-read whenever the main page or the worlds list opens), drifting
slowly, nearly clear on the main page and dimmed behind the other pages' panels, or the look's floor (`SkinSheet.Floor`) when
no world has one. The loading and saving screens show the snapshot of
the world being loaded or saved instead (`WorldBackdrop.Of`, whichever world was played last), a little
blurred; with none (a new world, a server) a plain dark ground. A world's snapshot is taken each time
its pause menu opens (`BackdropCapture`: the frame's world image before the UI pass, shrunk to
`LoadingMosaicConfig.SnapshotWidth` and kept sharp, written on a worker). `BackdropImage.ForLoading` blurs it for the loading
screen (a snapshot no wider than `SoftenedWidth` is an older, already blurred one that shows as it is) and `BackdropImage.ForRow`
cuts the small picture on the world's own row (`WorldPictures`: read on a worker, uploaded when ready). SAVE & QUIT makes the
menus forget all of them, so the next draw reads the files again (`MenuRenderer.ForgetSnapshots`).
**The main page** (`MainPageLayout`, `MainPageRenderer`) has the game's name in its frame at the top left (`UiLook.Title`, a picture),
a stem running down from it and START, MULTIPLAYER, CHARACTER, SETTINGS and EXIT as plates on its branches, each with its
`HeaderIcons.Entries` icon; the right stays free for the backdrop. Under the pointer an entry's plate polishes while metal runs down
the stem into its branch (`MainPageLayout.Pour`, `UiConfig.MenuPourSeconds`, eased per entry by `HoverTweens`, so it draws back
from one while it runs to the next; nothing runs in the oak look).
**The list pages** (worlds, multiplayer, host) share `MenuListLayout`: one centered panel as tall as its rows, up to the screen, where
the list starts to scroll; a row is a picture, the name over a detail line, and its buttons. It is built from the view
(`MenuListLayout.Of`) by the draw, `MainMenuLayout.HitAt` and the wheel alike. The form pages are one compact card in `MainMenuLayout`.
START opens the worlds page, a scrollable list from `WorldStore.TryList()`
(most recently played first) with PLAY / EDIT (rename) / DELETE (a confirm popup, DELETE /
CANCEL) on every row, plus CREATE and BACK; an empty list says so, while the Worlds and Host pages
report failed root listings with the saves-folder notice instead of presenting them as empty. The
dedicated-server prompt also reports a failed listing without offering to create a world from that
empty result. CREATE opens a name field
(placeholder `Unnamed World`, which is what an empty field becomes; the store makes a taken name
unique with the smallest free numeric suffix, `WorldNames.Unique`); create and rename require a
successful world listing and report a saves-folder error if it fails. A missing root is still an
empty listing. The form also has a seed field (empty =
random, an integer is used verbatim, any other text is FNV-1a-hashed by `WorldSeedParser`).
Enter confirms the create and edit pages (never the delete popup), Tab switches field, and ESC
steps back one page and does nothing on the main page. CHARACTER opens the character page (below). SETTINGS and EXIT are the pause menu's
(the settings page is shared: the one `MenuInput.SettingsPageOpen` predicate drives the slider drag
and its save on both menus). The settings page has two tabs, General and Graphics (`SettingsRows.Tabs`, a chip strip
under the title; `SettingsMenuView.Tab`, `MenuInput.ShowSettingsTab`), each showing its settings at once in two columns
of section cards (`SettingsLayout`, whose `HitAt` only hits the open tab's rows): a toggle is a sliding switch, a slider
a track with a knob, an options row steps back on its left arrow and forward on its right arrow, its value or its label
(`SettingsLayout.OptionStep`), and a button row has one button (`ButtonRow`, saved after the press).

**The character page** (CHARACTER on the main page; the look is edited nowhere else, not in the pause menu) edits
`GameSettings.Look` (see "Character looks" in `player-systems.md`). Its rules are `CharacterController`'s
(`MainMenuController.Character`), its state `CharacterView`'s, its geometry and hit test `CharacterLayout`'s, all GL-free in
`UI/Menus/Character/`; `CharacterPageRenderer` draws it and `CharacterInput` (built by `MenuInput`) carries the mouse to it. A
tab per `CharacterCategory`, in two rows (`CharacterCategories.Rows`: the body and the head over what is worn), lists its
options as tiles, each drawn on the character: every style of the tab's slot (`LookStyles.In`, so a new style file appears by
itself, under the name the character's body gives it), or for BODY the skin tones. Edits change
only the draft the preview wears: SAVE writes the look and the settings file, RESET is `PlayerLook.Default`, RANDOMIZE is
`RandomLook`, and BACK or Escape leaves, asking first (DISCARD / CANCEL) when something is unsaved. The preview
(`Turntable`) turns by itself until it is dragged or zoomed.

- **Choices over the tiles** (`CharacterChoices`): rows of buttons a tab has besides its tiles, namely MALE / FEMALE and a female
  body's bust on BODY, and the wearer's LEFT EYE / RIGHT EYE while the eyewear worn is `oneEye`. EYES has TWO COLORS (OFF / ON: a color
  for each iris; ON starts from the present one, or from the left eye's last one of this visit) and CLOSED EYE (NONE / LEFT /
  RIGHT; without NONE for eyes that wink, where it is the eye that winks). For eyes that are drawn shut both rows are disabled
  (`CharacterChoice.IsOpen`) and the color card says why. The tiles' well starts under them. The same class has the quiet line that says socks are hidden under pants that cover the legs.
- **SCARS** lists the scars of one region at a time (`ScarRegion`: the row FACE / TORSO / ARMS / LEGS, `CharacterView.Region`). Its tiles
  are switches: a click puts a scar on, in place of another kind on the same place, or takes it off (`Scars.Toggle`). Each is a
  close-up of its place (`FigureShot.Tile(Scar)`, the scar in the middle) with that scar alone and nothing over it
  (`CharacterCategories.ForTile`), under the place's name (`ScarPlaces`). One that a scar of another place is in the way of is
  dimmed, says which and takes no click (`CharacterOption.InTheWay`). The line over the tiles names a worn scar of the region that the
  clothes hide (`ScarCover`). The card at the right has CLEAR SCARS; RANDOMIZE gives few characters one or two.
- **What the picker colors** (`CharacterParts`, from the worn style): the piece, its accent, or both, in which case two small tabs
  replace the card's heading (SHOES | `accentName`). Eyes and mouths are colored by their accent only (the iris, the lips);
  with two eye colors the tabs are LEFT EYE | RIGHT EYE, the wearer's. A nose,
  ears, a mouth without lips and a piece whose art takes no color (`LookStyle.TakesColor`) have no picker, only a note.
- **Whose color it is**: a piece of clothing or eyewear (`LookColors.ArePieces`) comes in its own colors; those the player gave it
  come back with it for as long as the page stays open (`PieceColors`, which RESET empties), and its tile shows them. DEFAULT COLOR
  sets a piece's color and accent back to its own (null in the look), as does picking exactly that color; the before swatch is
  the saved color only while the saved piece is worn. Skin, hair and eye colors stay whatever the style, and a beard in the
  hair's color follows the hair until it is given its own.
- **Tiles** are framed per tab (`FigureShot.Tile`) and leave off what would hide the part (`CharacterCategories.ForTiles`): eyewear
  over eyes, a beard round a mouth, hair over ears, long pants and shoes over socks.
- **RANDOMIZE** (`RandomLook`) dresses either body: few beards on women, eyewear on one in five, two eye colors or a closed eye on very few, socks mostly where the legs
  show, pieces in their own or a preset color; the shirt `none` and the pants `none` and `underwear` are never drawn.
- **Color picker** (`ColorPickerState`, `ColorPickerLayout`, `ColorPickerRenderer`; reusable): a saturation and brightness
  square, a hue strip (both held at their edges when a drag leaves them), a before and after swatch (a click on the first brings
  the old color back), a hex field and preset swatches. It keeps the place of its handles (`Hsv`), so a color dragged through
  black or gray keeps its hue. The hex text is read every frame (`ReadHex`): a color applies as it is typed, anything else is
  ringed in red and changes nothing.
- **Drawing**: `CharacterFigureRenderer` draws a `PlayerFigure` in the UI pass, with depth and the ui program's `uLight` (0 on
  every other draw), in a frame described by a `FigureShot`. The preview is wearer `PlayerFigures.Preview`, the tiles the keys
  below it (`CharacterTiles`): a changed color would repaint every tile, so at most two are rebuilt a frame. Leaving the page
  frees them all.

**Renderer** (Display card, `GameSettings.Renderer`, OpenGL by default, saved by name): OpenGL or Vulkan (see "The Vulkan
renderer" in `rendering.md`). The window is made for one of them, so a change only applies on the next start: picking the one
that is not running opens `RestartPrompt` over the page (`SettingsMenuView.Prompt`; while it is up the page under it takes no
clicks). RESTART saves the settings, leaves the world the way SAVE & QUIT does and starts the game again (`Platform/Relaunch`,
after the window is gone); LATER or ESC keeps the pick for the next start. On a machine without what the Vulkan renderer needs
the pick is undone and the popup says why. `RendererChoice.Start` decides at startup: `VOXEL_RENDERER` over the setting, and
OpenGL with a console warning when Vulkan cannot run.

**Window Mode** (Display card, `GameSettings.WindowMode`, Windowed by default, saved by name): Windowed, Borderless (no border,
over the whole monitor at the desktop's resolution) or Fullscreen (the monitor to itself, at the desktop's resolution and
refresh rate; alt-tab minimizes it), on the monitor the window is on. `MenuInput.SyncWindowSettings` applies a pick on the next
frame through `WindowManager.ApplyDisplay` and `Platform/DisplayMode`, which calls GLFW itself (Silk.NET's fullscreen only
knows the primary monitor). `glfwSetWindowMonitor` keeps the GL context and the Vulkan surface; the renderers follow the resize
it raises, and the Vulkan swapchain is made again when it reports itself out of date. The order of the calls matters on Windows:
a maximized window is restored first, the border goes before the size on the way to Borderless and comes after it on the way back.
What the window became is read back, and a mode that did not take leaves it Windowed, in the settings too, with a console warning.
Going back to Windowed takes the place the window last stood at while its title bar is still on a monitor, else the middle of the
work area with the title bar in reach; a new resolution centers it again. At startup the window stays hidden until it is in its mode.
**Resolution** is the size of the Windowed window only: in the other modes its row is disabled (`OptionsRow.Disabled`, which
gives the reason in the value column; grayed, no hit) and names the window's size, and the pick is kept. A scripted run
(`LaunchMode.BypassesMenu`) starts Windowed whatever mode is saved. A minimized window reports a size of 0, which the
render targets and the camera's aspect ignore.

**Hide Body in First Person** (Gameplay card, `GameSettings.HideBodyInFirstPerson`, off by default): the player's own
first-person view draws only the arms and their armor (`PlayerModel.FirstPersonPartsShown`, read by
`PlayerPasses.DrawPlayer`). The shadow, the water's reflection, the F5 view and other players keep the whole body.

**The look follows the player's age** (`LookDirector`). A player's `Inventory.Age` (`MaterialAge`: Oak, Bronze, Steel, Magmasteel) is that
of the best metal they have ever made: an item's `age` flag names it, and `Inventory.NoteMade` raises it, on the authoritative side only,
from every craft and forge (`QuestLog.OnCrafted`) and from taking a finished cast or bloom out of its station (`BlockInteractions.GiveAll`).
What is found, given or granted does not count, nor does a group member's craft. It never goes back; it is saved in the player's
inventory (`InventoryData.Age`), and a save from before it takes the best metal among the known ids. When it rises, a toast greets the age
("The Bronze Age") and the look changes with it, held back while a field has the keyboard or something is dragged
(`GameplayInput.MidGesture`). **UI Look** (Display card, `GameSettings.UiLook`) picks Newest reached (the default) or a look some player of this
machine has reached (`GameSettings.ReachedAge`; the others are not offered, `OptionsRow.Offered`); a player who has not come that far gets
their newest. The main menu shows the pick, else the last player's look (`GameSettings.LastAge`, oak on the very first start). A scripted
run saves neither. `InventoryAgeTests`.

**Far Distance** (Graphics tab, `GameSettings.FarDistance`, `FarDistances`): how far the terrain past the real chunks draws, 2048 to 8192 blocks.
It applies at once; a longer one fills in over the next minutes (see "The outermost ring" in `architecture-and-worldgen.md`).

**Graphics presets.** The Graphics tab's Quality card holds the preset selector (Low, Medium, High, Ultra: the
`GraphicsPresets` table in `Settings/`, one full `GraphicsOptions` per preset, High being the factory look) and Reset to
Recommended. Picking a preset sets every Graphics-tab option; the selector shows the preset picked last
(`GameSettings.PickedPreset`, saved as `GraphicsPreset`) only while every option still equals it, so any edit turns it
to Custom (`GraphicsPresets.Shown`). The recommended preset is `PresetRecommender.Recommend` of the `HardwareInfo`
(GL renderer and vendor, dedicated VRAM, logical cores, RAM) that `HardwareProbe` reads once when the `RenderManager`
is built: the lowest of a GPU tier (software rasterizer lowest, an integrated GPU capped at `GraphicsConfig.IntegratedMaxTier`
and only on a big machine, a dedicated card by its VRAM, unknown GPU or VRAM the middle), a core cap and a RAM cap
(thresholds in `GraphicsConfig`). `RecommendedGraphics.Startup` logs the hardware and its preset; on a first start
(`GameSettings.Load` returned false: no settings file, or one without any graphics option) it applies the recommendation
and saves it, while a file that has graphics options keeps them. A file from before the selector shows whichever preset
its options match exactly, else Custom. **Shadow Quality** (`ShadowQualities`, below the Shadows toggle) only changes
the far shadow cascade, the 352-block map that shades past the near box: High re-renders it on the factory
`FarShadowReuse` limits, Medium (the Medium preset) lets it lag the sun's turn, its age and far caster edits longer
(`LightingConfig.FarShadowReuse*Medium`, about a fifth of the renders), and Low draws no far cascade, so shadows end
at the near box (the Low preset turns shadows off altogether, with the quality at Low) (`FrameLighting.FarCascadeOn`; the far view-proj becomes `ShadowCascade.NeverSampled`).
Ultra (the Ultra preset) is High with anisotropic filtering in the chunk casters' leaf alpha test; every level below it
samples the atlas through `ShadowPass`'s sampler without anisotropy (`ShadowQualities.AnisotropicCasters`): seen from the sun most faces are grazing, and the anisotropic fetch cost about a
third of the near cascade; a grazing leaf face then reads a coarser mip of its holes, which moves the speckle inside a
canopy's shadow but not its outline.
**Render Scale** (`RenderScales`, under the preset's Recommended row; 100% in every preset) renders the world at a share of
the window (50% to 100%) and stretches it back over the window before the HUD, which always draws at the window's own
size (see "Render scale" in `rendering.md`); Auto picks the share from the GPU's frame time (`AutoRenderScale`).
**Leaf Fringe Distance** (`FringeDistance`, below Leaves: 32, 64, 128 blocks or All; High 64, Ultra All, Medium
and Low have no fins) is how far from the eye a chunk still draws the fancy and balanced leaves' fringe fins and the
grass skirts (see "Shadow caster range" in `meshing-and-chunks.md`), and caps the grass spread, which ends at 96 blocks anyway; a settings file from before it takes its picked preset's level.
**Plants Move Away** (`FloraPush`, a level of `FloraPushLevels`, below Leaf Sway: Disabled, Player Only, All Players, All
Mobs; Low Disabled, Medium Player Only, High and Ultra All Mobs) is whose bodies push the plants they walk through aside,
each level adding to the one before (see "Plants move away" in `rendering.md`). It needs no remesh and no Leaf Sway.
**Leaves** (`LeafStyle`: Fast, Balanced or Fancy, saved as its index) replaced the on/off Fancy Leaves: a file that still
holds the old `FancyLeaves` switch loads as Fancy or Fast, and the next save writes only `Leaves`.
A settings file that names a preset takes that preset's **current** options on load, whatever values it holds: the name is
only saved while every option matches, so retuning a preset reaches everyone who picked it (hand edits need `"Custom"`).

PLAY / CREATE never block inside the click: the click records the
pending work, `OnRender` presents one loading-screen frame, and the next update runs
`WorldSeed.Apply(seed, saved terrain profile)` -> `new ChunkSaveStore(dir)` -> `new World(..., store)`. The World owns
the supplied store from the start of construction. If construction fails, it stops any started
workers first; only after successful joins does it shut down the writer and release `session.lock`.
A timed-out worker leaves the store and seed locked. A timed-out writer keeps the folder locked
until it exits. The original exception propagates, and no fallback player snapshot is queued. The world then
streams in `WorldPhase.Loading` behind an animated loading screen (`LoadingScreenView` /
`LoadingScreenRenderer.DrawLoadingScreen`: a progress bar eased monotonically toward `World.Streaming.LoadProgress`, a
wall-clock spinner, the world name and `Generating terrain...` for a new world vs `Loading
world...` for a saved one) and is **never rendered** until `IsLoaded`; after that the picture
still covers the first `HudConfig.LoadingCoveredFrames` world frames (each pass pays its first use there) and then
is **revealed as a mosaic** over `LoadingMosaicConfig.RevealSeconds` (0.9 s, never over a second; `App/LoadingCover`
advances and draws it through `UiPasses.RenderLoadingOverlay`): the picture is a grid of small even square tiles
(`TileSize`, 32x18 at 16:9) with no line between them, so it looks whole; the card fades within the first `CardShare`,
then the tiles vanish where they are, each shrinking to its center in `TileShare` with a short flash, the game
showing through every hole at once. The tiles go in batches (`BatchShares`: few first, most in the middle, a few
last), every batch scattered over the whole screen, the batches starting one after another and overlapping, and each
tile a small offset of its own after its batch (`TileOffsetShare`), so it reads as waves of tiles blinking out
everywhere and never as a front or a uniform dissolve. The timing is GL-free: `LoadingMosaic` (the grid for a canvas,
the card's fade, when a batch starts) and `MosaicPattern` (which tile is in which batch: the batches take tiles side
by side, each time the candidate farthest from the taking batch's own tiles; when a tile starts; its `MosaicPiece` at
a progress), a pure function of the grid and of `LoadingScreenView.RevealProgress`, which advances by at most
`MaxStepSeconds` a frame so a slow frame never skips it. `LoadingMosaicRenderer` draws it: on a covered frame it
copies the loading picture off the frame (`TakePicture`, before the card is drawn) and builds the pattern, its
program and instance buffer, then draws every remaining tile in one instanced strip draw
(`mosaic-vertex.glsl`/`mosaic-fragment.glsl`); the picture is stretched if the window is resized meanwhile, and
every GL object is released once the screen is finished (`ReleaseReveal`; the small pattern of the last grid is kept). A new world and a server reveal the game
through the plain ground the same way; the saving screen has no reveal (`Finish`). It is silent, and the game has no
reduced-motion setting to honor. Nothing about input or the simulation changes for it: the world plays from the flip
and the look is free from the same moment. A joined client loads the same way: its world plays at
once by itself, so `ClientJoinGate` (the `WorldLoadGate` rule on the client's own chunks) keeps the screen on
Loading, the look held and the keys away until its terrain has streamed in and meshed (see "The client" in
`multiplayer.md`).
While `!World.IsPlaying` Program runs no gameplay input, no pause menu and no inventory, and the
cursor stays captured from the World constructor on, so the Loading -> Playing flip never jumps
the look. A menu-launched world's lighting clock is rebased at construction, so a new world
starts a bit past dawn (`DayCycle.NewWorldTime`, `SkyConfig.NewWorldSecondsAfterSunrise`; `VOXEL_TIME` names
another lighting time) however long the menu stayed open; a new hosted or dedicated server world starts there too
(`ServerLaunch`). A saved clock overrides that; storeless dev-override worlds start at lighting time 0. The pause menu's third button is SAVE & QUIT: it presents a `Saving...`
frame, calls `World.SaveAndDispose(renderManager)` on the next update and returns to the worlds
page, and a second PLAY with another seed works in the same process; closing the window while in
a store-backed world saves it the same way (`OnClosing`). While this game hosts the world (see "Hosting from the
game") the button reads CLOSE SERVER: it stops the server, which saves the world, and returns to the host page; the
window closing stops it the same way. The dev overrides `VOXEL_SCRIPT`,
`VOXEL_SPAWN` and `VOXEL_LOOK` (`LaunchMode.BypassesMenu`) skip the menu entirely and build a
**storeless** Dynamic-profile World with the default seed — no persistence or loading phase — which
is why a dev override can never reach a saved world; `VOXEL_TIME` alone does not bypass.

Saves live in `%APPDATA%/CSVoxelEngine/saves/<slug>/` (`WorldStore.DefaultRoot`; the slug is
fixed at creation and never follows a rename): `world.json` (name, seed, created and last-played
timestamps, format version, optional `terrain` profile, and an optional `source` only the dedicated server reads — see "World
sources"), `backdrop.png` (the menu backdrop, see "Launch flow"), `chunks/<cx>_<cy>_<cz>.bin` (one Deflate-compressed,
block-name-paletted snapshot per **modified** chunk, `ChunkSaveCodec`; an untouched chunk is
never written and simply regenerates), `lod/` (`LodCellStore`: the far LOD's recorded cells, one file per group of
`LodConfig.GroupColumns`^2 chunk columns, block names behind a palette; `lod/far/` holds the outermost ring's tiles, `DistantTileStore`), `wood-damage.bin` (`WoodDamageCodec`: permanent natural-trunk chop damage, singleplayer and a multiplayer server; rejected contents remain ignored and are archived by the save store before a later changed-state replacement when its archive move succeeds; unchanged damage does not trigger a write), `map.bin` (`MapSaveCodec`: the explored map's surface and sky tiles, singleplayer only), `player.json` (`PlayerSaveCodec`: position and look,
creative/flight, health, mana, respawn eye, lighting clock, the full inventory and hotbar (a staff's bound spells by part key, its arcana circles by canonical key and a partly filled orb's gas), the known spell parts by key, the arcana study (`Arcana`: scanned things, learned aspects, discovered spells and their names; see `arcana.md`), the discovered waystones and the quest progress by quest id with the quest book's pan and zoom; no position
while the spawn has not settled) and `entities.json` (`EntitySaveCodec`: the live mobs
with health, facing, velocity, ammo, a slime's size and a skeleton's tower floor plus still-pending entries, up to
`MaxSavedDrops` item drops, nearest first, and what is in flight, `Saves/InFlightSaves`: primed blocks with the fuse they had
left and what they go off with, and falling blocks with their velocity, each resumed once its chunk loads, plus a player's throw in flight, a lit stick and a
falling tree's loot saved as loose drops where they are; also the dire boar's counter, `BoarKills`), `dens.json` (the extra spider
dens a Dynamic world goes without for its saved chunks, see "Spider dens" in `layers-and-structures.md`) and `stations.json` (`StationSaveCodec`:
the campfires, querns, kilns and cast molds with their fuel, fire, crucible, cooking and cast progress, the used chests,
the waystone registry, the battle towers' floor locks the growing saplings' clocks, `SaplingManager.Capture`, and the wasps each paper nest has lost, `WaspNests.Capture`). See "Saves" below for the rules.

## Saves

A world opened from the main menu owns a `ChunkSaveStore` over its save folder (layout under
"Launch flow" above); a World built without one (the tests, and every `VOXEL_SCRIPT` /
`VOXEL_SPAWN` / `VOXEL_LOOK` run) regenerates and forgets exactly as before. Worldgen stays a
pure function of the seed and selected terrain profile: only **deltas**, seed and profile are written.
Newly created worlds save `terrain: 2` (Dynamic); older files without `terrain` select Legacy,
the exact pre-profile generator. Dynamic is the evolving recipe and carries no version of its
own: a Dynamic terrain change (the coast warp, for one, see "Biomes") regenerates the unmodified
chunks of existing Dynamic saves, so seams can show at the edge of their edited chunks. Rename, last-played and source metadata rewrites retain
the profile. An unknown or malformed saved profile remains listed but cannot be opened, hosted
or rewritten; its original `world.json` is left untouched. EDIT confirmation shows the menu's
store-failure notice without escaping the input handler, while DELETE remains available.
`WorldStore.CurrentVersion` stays 2.

- **Chunk persistence ordering** (`ChunkSaveStore`'s class doc is the reference). Writes are
  asynchronous: the main thread only clones the chunk's palette storage and state
  (`Chunk.TakeSnapshot`, `ChunkBlocks.Clone`: a pending snapshot holds one id for a Uniform chunk and
  about 4.5 KB for an Indexed one, rather than a dense 8 KB array) and one background
  thread (`ChunkSaveWriter`) builds the name palette, deflates and writes. `Enqueue` publishes the
  snapshot in the pending map **before** the job is queued, and `ChunkManager` enqueues
  **before** it forgets the unloading chunk, so a chunk that streams straight back in is
  restored from memory. The writer writes `.bin.tmp`, moves it over the final file (up to
  `SaveMoveRetries` additional move attempts), adds the key to the on-disk index and only **then** removes the
  pending entry — and only if it is still the snapshot it wrote, so a newer enqueue survives. A
  lookup therefore always finds the chunk in one of the two, and a move that finally fails keeps
  its pending entry and is remembered as failed, so the chunk stays readable for the session.
  A later enqueue, explicit `RetryFailed`, or `Shutdown` retries it. Shutdown drains accepted jobs,
  then its writer makes one final bounded write cycle for each failed artifact, including failures
  first reported while closing; its Boolean result says whether the writer joined, not whether
  every write landed. A chunk a read could not decode, or a whole file a read gave up on (an
  `IOException` after a few retries, or corrupt data), is moved to `.bad` before replacement. If
  archival fails, the original stays at its final path and the exact accepted replacement remains
  pending and failed for retry. The temp file is flushed to disk before the rename. The store holds
  `session.lock` (`FileShare.None`) from construction until its writer thread exits, so a second
  store over the same folder — this process after a writer overran its shutdown timeout, or the
  dedicated server beside the game — throws `IOException` from the constructor: `Program` shows
  the could-not-open notice and the server prints a line and exits.
  The index is built once at open; leftover temp files from a crash are deleted then.
- **What marks a chunk dirty.** `Chunk.ModifiedSinceSave` is set by the three raw writers every
  edit goes through (`SetBlockRaw` — which placement, state writes and the fluid tick use —
  `RemoveBlockAt` and `ClearBlockAt`) and never by generation, so a fluid settling after an edit
  is saved too, while an untouched chunk is never written.
- **Restored chunks** (`Chunk.RestoreFrom`, on the generation worker) skip worldgen: blocks,
  state bytes and the player-placed cells come from the snapshot, the solid count and surface
  floor are recomputed, the fluid frontier is always rescanned, and `FluidManager` wakes the
  borders of a restored chunk (and of a generated chunk beside one), since a save can hold
  fluid anywhere. A chunk an imported map supplies goes through the same restore
  (`Chunk.RestoreFrom(snapshot, column)`, with the source's column) and is `IsRestored` too;
  like any restore it is not `ModifiedSinceSave` until edited, so the save only ever holds the
  edited imported chunks, and a saved chunk wins over the map (see "World sources").
- **Chunk file format (`ChunkSaveCodec`, v3).** A header with a ushort palette count and the
  palette's block names, then a Deflate body with one palette index per cell: a byte when the
  palette holds at most 255 names, else a little-endian ushort, then the state bytes and the
  player-placed cells. The file does not follow the in-memory `ChunkBlocks` palette: `Write` decodes
  the snapshot's storage into a dense array and re-derives the name palette in first-seen cell
  order, so stale in-memory entries never reach the file and the bytes depend only on the cells;
  `ReadCore` decodes into `ChunkBlocks.DenseScratch` and compacts it with `FromDense`, so a loaded
  chunk holds the smallest storage for its ids. Palette names must be well-formed UTF-8; malformed
  name bytes refuse the file and use the normal regenerate-and-archive path, while valid names the
  current content registry does not know still load as air. A file of any other version (a v2 file
  from a build whose ids were bytes) is refused as `InvalidDataException`, never misread:
  `ChunkSaveStore` warns once, regenerates
  the chunk and sets the old file aside as `.bad` before the first write over it. An imported
  map's chunk files share the format, so a map written by an older build loads as air
  (`ImportedMapSource` warns per chunk) and must be re-imported. A flag bit says that a `fresh_cheese`'s state byte counts its cuts;
  a file without it is older, when the stages said how salted a whole one was, and its cheeses load whole (state 0).
- **`world.json`'s `source` and the `import/` folder.** `source` (`WorldInfo.SourceName`, kept
  raw) names the world source a dedicated server builds the world from; `WorldStore` writes it
  back on every rewrite (rename, touch) only when it is set, so a world the game creates never
  gains the field, and `CurrentVersion` did not move (an older file reads as `generated`). The
  map an `imported` world reads lives in the world folder's `import/` (`ImportedMapSource`);
  `ChunkSaveStore` never reads or writes it (it indexes `chunks/*.bin` and clears leftover temp
  files in the world folder, `chunks/` and `players/` only), but deleting the world from the menu
  deletes it with the folder.
- **The far LOD always reflects the current terrain.** It is built from the world's real blocks, which the
  far-LOD scanner records (`LodFarScanner`, plans/LOD.md): every chunk write marks its chunk stale through
  `Chunk.MarkModified` and the scanner re-reads it, so no edit path keeps LOD state of its own. The records
  persist under `lod/`, written every `LodConfig.ScannerSaveIntervalSeconds` and when the scanner stops, so a
  reopened world's far LOD is there before the scanner has walked out again; a group file of another version or a
  bad magic is skipped and rescanned. The outermost ring's tiles (`lod/far/`) are written as they are made or refreshed, under the same rule.
- **`WorldSeed.Apply(seed)`** is how a world gets its seed (`WorldGenerationConfig.Seed` reads
  `WorldSeed.Value`; `WorldSeed.Default` is what tests and scripted runs use). It is legal only
  while no World is live (`WorldSeed.BeginWorld` in the World constructor, `EndWorld` at the very
  end of a clean teardown; `WorldIsLive` reports it), and it rebuilds every worldgen noise, clears
  the `GenerationalCache` sites — always, even for the same seed.
- **The loading phase.** A World built with a store starts in `WorldPhase.Loading`. The saved
  player is applied before the workers start, so they stream around the restored position;
  `WorldLoadGate` flips the world to Playing once every chunk within `LoadReadyRadiusChunks` of
  the camera is generated and meshed (`Chunk.IsMeshed`), or after `LoadTimeoutSeconds` of update
  time (which still reports `IsLoaded`). While loading, the raised `Loading*PerFrame` budgets
  apply (still bounded, so no frame spikes), every input entry point (throw charge and its
  cancel, use/place, mining, ...) is refused through `IsPlaying`, and World holds
  `Camera.SuppressLook` until the flip — which is why Program opens no menu and runs no input
  while `!IsPlaying`. The far LOD never gates loading.
- **`World.SaveAndDispose(renderManager)`** is the teardown, main thread only and blocking: the
  camera detaches, the generation and LOD workers and the LOD scanner (which writes its records) are stopped and joined
  (`WorkerStopJoinTimeoutMs` each; all are told to stop first and get normal priority back, `WorkerPriority.RestoreForJoin`,
  since a lowered worker gets no time on a busy machine) and the mesh runners drained (`MeshDrainTimeoutMs`) first, then
  `WorldPersistence.FlushAll` hands every modified chunk, the player and the entities to the
  store, then the store shuts down (`SaveWriterShutdownTimeoutSeconds`). Only when every join and
  the drain succeeded are the chunk and LOD slices released to the shared pools, the toppling-tree
  meshes disposed and `WorldSeed.EndWorld` run. The final live owner also drops the derivable
  `ColumnCache` values; another live owner retains them, and repeated disposal never clears again.
  Lifecycle transitions and direct worldgen readers must be serialized, as for `WorldSeed.Apply`.
  `RenderManager.ForgetWorld` drops its references
  (and the eased underwater/lava eye state). A timed-out join leaves `WorldSeed.WorldIsLive` true,
  so the seed stays locked and the menu refuses PLAY/CREATE with a notice; the rest of that teardown waits in
  `WorldSeed.FinishLater`, and the next `WorldSeed.Apply` runs it first, so a straggler that has ended by then frees the seed; a false return with the seed free (a writer timeout) is only a warning, but the folder
  stays locked until that writer finishes, so a PLAY on the same world before then is refused
  with the could-not-open notice. The World owns
  the store's `Shutdown`: never shut it down again, and give the next World a **new**
  `ChunkSaveStore` over the same folder.
- **Autosave** (`WorldPersistence.Autosave`) runs every `AutosaveIntervalSeconds` (at most `MaxAutosaveSnapshotsPerCall`
  snapshots a call, the rest on following frames) after the fluid tick, under the one `save`
  profiler row, which is entered nowhere else.
- **Player and entities.** `player.json` never stores a position before the spawn settled, so a
  world closed mid-load searches the surface again next time. Non-finite position, look, respawn
  eye, or lighting-clock values are ignored field by field while other valid player data is kept.
  In `entities.json`, a mob position/velocity or drop position/velocity/stuck vector containing
  any non-finite coordinate is ignored as a whole vector; non-finite mob facing and drop age are
  ignored individually. Other valid fields and records remain. A cleared position follows the
  existing no-position restore handling, and a cleared stuck heading restores as a loose drop.
  Saved mobs and drops are spawned
  once loading finishes, each only when its chunk is loaded; a restore is a forced spawn, so it
  may pass the natural mob cap but a mob waits while the hard cap (`MobHardCap`, which sizes the
  healthbar buffers) is full; an entry that waits stays pending and is saved again, and is
  discarded only after `EntityRestoreTimeoutSeconds` of play. A training dummy (a `fixture`) never
  waits: it is restored at once, over loaded ground or not, with the number on its sign (`Dps`). Each drop saves its elapsed `Age`
  separately from its optional per-drop `PickupDelay`, so a thrown drop keeps its remaining pickup
  grace through reload. Older saves without that delay use the ordinary 0.4-second default; non-finite
  delay values are treated as absent while other entity data remains loadable.
- **Malformed player saves.** A local `player.json` or hosted `players/<slug>.json` rejected by the
  parser is marked for `.bad` preservation before a later replacement; missing files, JSON `null`,
  and valid partial objects retain their ordinary load behavior.
- **Null saved entity records.** Null entries in the top-level mob or drop lists are skipped when
  persistence imports records for pending restore. The JSON remains a successful parse; non-null
  records keep their existing per-entry restore behavior.
- **A connected client's explored map** has no save store to live in, so `ClientMapCache` keeps the same
  `MapSaveCodec` bytes in `%APPDATA%/CSVoxelEngine/server-maps/<hash>.map`, the hash over the server's address (host
  case-folded) and the world's name and seed from the `ServerHello` (`ClientSession` sets
  `WorldPersistence.ClientMapPath` when it builds the client world). `WorldRenderer.EnsureMap` imports it, and
  `WorldPersistence.UpdateClientMapCache` (from `World.UpdateClient`, on the autosave interval) and the closing
  `FlushAll` write it through a temporary file when the explored version moved, so reconnecting to the same world
  brings the map back.
- **Waypoints** (see "Waypoints" in `player-systems.md`) are the player's, never the server's:
  `Saves/Waypoints/WaypointKeeper`, owned by `WorldPersistence`, reads and writes `WaypointSaveCodec`'s JSON (name,
  color, block, whether it is the death one) as `waypoints.json` in a singleplayer world's save folder, and for a connected
  client as `server-maps/<hash>.waypoints.json` beside that server's map cache, under the same hash, so each server address
  and world has its own (`WorldPersistence.OpenClientCache`, `CloseClientCache`). A book whose `Version` moved is written at
  the next autosave check and by the closing `FlushAll`. An unreadable file reads as no waypoints, with a warning; in a save
  folder it is set aside as `.bad` first. A dedicated server writes none. `WaypointKeeperTests`.
- **The explored map** (`map.bin`, `MapSaveCodec`: "CVMP", a version byte, then a Deflate body of the surface and
  sky `MapTile`s, each its layer kind, its layer's top (version 2: which sky tier), chunk column, 256 texels and 256
  heights; a cave slice is never kept). A version 1 file, from before the sky tiers, still reads, its sky tiles as the
  lowest tier. Only a
  world that drew a HUD has a map (`WorldRenderer.EnsureMap`, which imports the file when it builds the tracker).
  `WorldPersistence.SaveMapIfChanged` writes only when a tracker exists and `MapTracker.ExploredVersion` has advanced
  since the prior save: a missing map stays absent until exploration advances the version, while importing valid map
  data itself advances it. The store marks parser-rejected existing bytes for its `.bad` set-aside before replacement;
  the original is retained when that move succeeds. A server never writes one and a world whose HUD never drew keeps
  its file untouched. At autosave it lists
  the tiles on the main thread
  (`ExportExplored`; no copy, the tracker never scans into a tile it handed out) and deflates them on a pool thread, one encode at a time, so an
  autosave never hitches; the closing flush waits for one in flight and encodes inline, so the last write queued is the
  newest map. The first map update after a load rescans every column in range, so tiles saved before a crash catch up
  with the chunks. A damaged or foreign file reads as an unexplored map with one warning. `MapSaveTests`.
- **Stations** (`stations.json`, `StationSaveCodec`/`StationSaveData`): a readable file rejected
  by `StationSaveCodec` as malformed JSON is marked for the store's `.bad` set-aside before an
  autosave or close replacement. When that move succeeds, the original bytes remain available.
  Parsed stations are restored into the empty managers when the world is built, with no wait for
  chunks, because every manager already freezes a
  cell in an unloaded chunk and sweeps an entry whose block is gone (dropping what it held) once the
  chunk loads. Literal null records and null campfire slots are skipped and included with other
  dropped entries in one aggregated warning; a non-null lantern record still uses strict validation.
  An entry whose block, item or molten material name no longer resolves is dropped, and a cast pour is
  restored paused (its crucible binding is transient). A
  corrupt file parses to null and is replaced at the next autosave, like `entities.json`.
- **Malformed entity files.** If the codec rejects a readable `entities.json`, that load starts
  without its saved entries and parser rejection marks the file for the store's existing `.bad`
  set-aside before an autosave or close replacement. When that archive move succeeds, the original
  bytes remain there. Missing files, JSON `null`, valid partial objects and unresolved names retain
  their existing fallback or per-entry handling.
- **Lantern state** is name-based, versioned `LanternData` in `ToolData.Lantern` (player, chest and drop payloads)
  and `StationSaveData.Lanterns` (placed). Old block-pool lantern counts migrate into distinct empty instances;
  their hotbar references follow, and exceeding today's tool cap never deletes an old lantern. Legacy chest stacks
  remain withdrawable counts until taken into the instance inventory. Unknown lantern versions or invalid fuel
  fail explicitly before an existing player inventory is cleared. Instance drops are retained beyond the ordinary
  loose-block save limit and pending-restore timeout so a lantern's contents are never silently discarded.
  Tool and gear instance IDs remain positive and are never reused. `InventoryData.NextToolInstance` stores
  `Int32.MinValue` after the final positive ID is allocated; this exhaustion marker survives removal and reload.
  Instance pickups and transfers then refuse ownership while stackable pickups still work. A legacy block-pool
  lantern migration that needs more IDs than remain fails before replacing the inventory; opening that save
  fails without queuing a replacement `player.json`, so the original file remains available.
- **Saves from before the progression rework** are not migrated, by decision (a dev build). An
  alloy furnace saved with a crucible reloads as a smeltery (`KilnSnapshots`): the crucible is not kept (counted as
  skipped) and the metal it held goes into the furnace up to its `vesselMl`. Hematite now needs a lead pickaxe, so an
  old world's copper pick stops mining it. The new deposits (fireclay, lead, silver, gold) only appear in Dynamic
  chunks generated after the update; already-saved chunks and Legacy worlds have none. Mobs saved before the danger
  ladder load at tier 0 (`MobData.Danger` absent).
- **Not persisted**: a mob's missiles and spell bolts in flight (they carry nothing anyone owns; a player's throw is
  saved as a drop, see `entities.json` above).
