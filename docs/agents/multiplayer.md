# Multiple players and chat

The dedicated server, world sources, the wire protocol, world intents, streaming, player status, the movement rubberband, the client, chat and the known gaps.

## Multiple players and chat

A dedicated **server** is a fourth project (`OpenGLTest.Server/`, `dotnet run --project
OpenGLTest.Server/VoxelEngine.Server.csproj -c Release`, working directory with `assets/` up the tree — the
program sets its own current directory to the assets parent so `FileUtils`' relative `assets/...`
paths resolve). It is a **CLI**: it loads content headlessly (`ContentRegistry.Load` +
`TextureAtlas.RegisterTilesWithoutUpload` + `ContentRegistry.BakeModels`, the `TestContent`
recipe), lists `WorldStore.List()` and asks for a world number or `N` for a new one (name and
optional seed), asks for a port (default `ServerAddress.DefaultPort`, 25566; every repeatable
`--op <name>` on the command line joins `GameServer.Operators` with the names in the world
folder's `ops.json` — see the creative permission below — and the server prints one line saying
who may be creative), resolves the world source (`--source <name>`, else `world.json`'s
`source`; see "World sources" below), then builds a
**server-mode** `World` (`new World(..., store, serverMode: true, worldSource: source)`) over that world's
`ChunkSaveStore` and runs `World.Update(dt, null)` in a ~1 ms loop with `GameServer.Pump(dt)`.
The world list marks a world whose `WorldInfo.Version` is not `WorldStore.CurrentVersion` as
"(old format, cannot be hosted)" and refuses to select it (the menu's PLAY gate), and a world
folder another session still holds (the store's `session.lock`, an `IOException` from the
`ChunkSaveStore` constructor) is refused with a message before any World is built. A port already
in use (`SocketException` from `GameServer.Start`) prints a line, closes the world and exits.
Unsupported `world.json` terrain metadata is likewise refused before seed selection or store
acquisition. New server worlds persist Dynamic; old worlds with no terrain field use Legacy.
Generated fallback chunks of an imported world use its saved profile, while the source's supplied
chunks are unchanged. Clients stream chunks, columns and LOD without applying the server's
profile locally; the wire protocol is unchanged.
**The terminal takes commands while the server runs** (`ServerConsole`: a background thread reads the lines, the loop
runs them on the main thread through `GameServer.RunConsoleLine` -> `ServerChat.RunConsoleLine`, with or without the
leading `/`). Its source has the `CommandPermission.Console` rights but no `Self` and no `Feet`, so a line that needs a
player's place (`/locate`, a `~` coordinate, `/give` with no target) is refused with `CommandContext.NeedsPlayer`,
printed in yellow in the terminal only (`CommandSource.Warn`).
Ctrl+C, a typed `stop` or `quit`, `AppDomain.ProcessExit` and the `SIGTERM`/`SIGHUP` `PosixSignalRegistration`s
(each in a try/catch for `PlatformNotSupportedException`) all set the stop event; the loop's
`finally` runs `GameServer.Stop`, `SaveAndDispose` and `Log.Shutdown` on a clean stop and on an
unexpected exception alike, and the signal handlers wait for it (bounded by
`ServerShutdownWaitSeconds`) before letting the process end, so a server session persists its
edits however it is stopped. Server mode sets `ChunkManager.Headless` (finished meshes are marked and their light
published by `Chunk.MarkMeshedHeadless`: a headless world has no pools) and `ChunkManager.BuildsLightOnly` (a build stops
after the light flood, which is all the server reads of it),
hovers the camera creative+flying so mobs cannot hurt it (and therefore never saves that camera
as the player: `WorldPersistence.CapturePlayer` writes back the `player.json` the world was opened with, kept as
`_hostedPlayer`, with only the lighting clock refreshed — its inventory too is written back as it
was opened, since every connected player carries their own — or for a world that had none no pose,
no creative or flight, no respawn eye and no inventory, so a survival world opened after hosting is
not in creative flight at the server camera's hover), and skips the LodGen threads; the
global `WorldSeed` still applies, and the thirteen `GenerationalCache` sites behave exactly as in the
game, which is what lets a headless World run `Update` over real terrain (the LOD builder already
drops real builds when its pool is null). `ServerWorldTests` locks this down.

**World sources.** Where a world's terrain comes from is one seam, `IWorldSource`
(`Chunks/Sources/IWorldSource.cs`). It extends `IColumnSource`, so the mesher's column reads and
the server's column answers read the same object, and adds three members: `GetColumn(cx, cz)`, the
complete `ColumnData` of a chunk column (heights, bed, water levels, biomes, dirt depth, corner
climate; never null); `Supplies(cx, cz)`, whether the source supplies that column and its whole
chunk stack itself or defers both to worldgen (cheap: no computation, no allocation); and
`Fill(chunk)`, which fills a chunk built with `generateBlockData: false` and leaves
`IsBlockDataReady`, the surface floor, the non-air count and the fluid frontier set; a fourth,
`DrawsFarLod` (true unless overridden), lets a source with nothing for the far LOD to draw (a void
`TestWorldSource`, dev-tools.md "Test worlds and the perf lab") keep `World` from starting the LodGen
threads. A source is
called on the generation workers, the pool mesh builds, the LodGen threads and the main thread, so
it must be thread-safe and deterministic, never touch GL and **never write into a
`GenerationalCache`**: those hold pure functions of their key, which a custom source's terrain is
not. A source is per world, never a static, so `ColumnCache` and `WorldSeed.Apply` keep their
contract and two in-process worlds (the loopback tests) cannot interfere.
`GeneratedWorldSource.Instance` is the default: `GetColumn` is `ColumnCache.Get` (the cached
instance, no copy), `Supplies` is always false and `Fill` is `Chunk.GenerateBlockData`, so
singleplayer and every World built without a source run exactly the old reads in the old order.
The source sits on `ChunkManager.WorldSource` (and `LodManager.WorldSource`, which `World` copies
before `Start`), set from `World`'s optional `worldSource:` constructor argument before any worker
starts (published by `Thread.Start`), which also installs it as `ChunkManager.ColumnSource`; null
leaves both defaults (`GeneratedWorldSource`, `WorldgenColumnSource`) untouched. The readers that
describe the live world go through it:
- `ChunkManager.CreateChunk`, the single seam for where a chunk's blocks come from: the save
  store still wins (its restore reads the source's column), otherwise `WorldSource.Fill`;
- `FluidWakeScanner`'s wake scans (`WakeLoadedChunks`, `WakeBorders`) and its generated-water test;
- the far-LOD scanner (`LodFarScanner`), which records a column it can read from no live or saved chunk
  through `WorldSource.Fill`, so a supplied map's far LOD is the map's own blocks, and the outermost ring's `DistantScanner`,
  through `WorldSource.FillDistant` (the same fill unless a source has a cheaper one); the region mesher
  (`LodVoxelMesher`, from `LodRegionClaims.TryBuildOneRegion` and the server's `LodRegionRequest`) asks the
  source only for the tint lattice, from a supplied column's stored corner climate;
- `World.TryGroundHeight` and the spawn settle (`PlayerArrival.BeginSurface`, which reads the column's
  heightmap through the world source);
- `MobSpawner.TryFindSurfaceSpawn` (heights and water from the column; a supplied column's
  mob-biome test, `MobSpawner.SpawnsMobs`, reads its own `Biomes`, a generated one keeps the
  undithered `TerrainGenerator.BiomeAt`);
- the server's `ColumnRequest`, answered from `ChunkManager.ColumnSource`, exactly what its own
  mesher reads.

Worldgen's own pure functions deliberately stay static and never see the source:
`ChunkTerrainFill.GenerateBlockData`, the carvers (`NoiseCaves`, `WormCarver`), `TreeGenerator` (placement,
batches), `VirtualTreeSpace` and `SpawnOverrides.SpawnPosition` (a server's camera
starts at the generated origin surface, harmless since it is creative and flying, and the spawn
settle then re-settles it on the source's terrain). A generated chunk beside a supplied column
therefore generates as if the source were not there (see the known gaps).

**`ImportedMapSource`** (`Chunks/Sources/ImportedMapSource.cs`) is the non-generating source: a map
folder (`<world>/import/` on a server, `ImportedMapSource.DirectoryName`) holding
`columns/<cx>_<cz>.col` and `chunks/<cx>_<cy>_<cz>.bin`. A column file is `ColumnFileCodec`
(`Saves/ColumnFileCodec.cs`): the magic `CVXL`, a version byte (2; 1 is still read), then a Deflate body of 256
int32 heights, 256 int32 bed, 256 int32 water levels, 256 biome bytes, 256 dirt-depth bytes and the
corner warmth, wetness and (version 2) sky frost floats, all little-endian, a version 1 file reading sky frost 0; `EntranceWeight` and `CaveIntensity` are
worldgen-only carver inputs, not stored and decoded as zeros. Every climate float must be finite:
NaN or infinity makes the column unreadable and refuses the whole map; finite values are preserved
without clamping. A chunk file is the save store's own
`ChunkSaveCodec` (block-name paletted, so ids never leak into a map; player-placed cells in it are
ignored). A column with a file is **supplied**: its `ColumnData` comes from the file and every chunk
of its stack from its chunk file, or is **all air** when there is none; every other column, and its
chunks, comes from the fallback (worldgen by default). Only canonical file names count. Every
column file is loaded once at construction into a table never modified afterwards (a known limit:
about 3.5 KB of decoded arrays per column, all at once, plus a startup log line with the column and
chunk-file counts) and every chunk read opens its own stream, so the generation workers, the mesh
builds and the LodGen threads read it concurrently and deterministically. A damaged column file
refuses the whole map at construction (`InvalidDataException`/`IOException` naming the file); a
damaged chunk file is retried like a save read and then loads as air with a warning, so a position
is never left stuck in the queued set. Supplied chunks are restored through
`Chunk.RestoreFrom(snapshot, column)`: they are `IsRestored` (so the fluid wake always scans their
borders) and not `ModifiedSinceSave` until edited, so an untouched imported chunk is never saved
and an edited one is saved and wins over the map on reload. `ImportedMapWriter`
(`Saves/ImportedMapWriter.cs`, tool and test use only) writes the format (`WriteColumn`,
`WriteChunk`, each through a temp file) and `ExportGenerated(dir, source, cxMin, cxMax, cyMin,
cyMax, czMin, czMax)` seeds a map from any source (over `GeneratedWorldSource`, worldgen under the
current seed), writing every column in the box and every chunk that is not all air.

**Choosing a source.** The dedicated server reads `world.json`'s `source` (`WorldInfo.Source`:
`generated`, the default when the field is absent, or `imported`; `WorldSources.Names`), and
`--source <name>` on the command line overrides it (case-insensitive, never persisted; a bare
`--source` prints that it needs a name and exits). `WorldSources.Create(name, worldDirectory)`
(`Saves/WorldSources.cs`) builds it after the port prompt and the seed-lock check and **before**
the `ChunkSaveStore` takes `session.lock`, so an unknown name (an `ArgumentException` listing the
names), a missing `import/` or `import/columns/` (`DirectoryNotFoundException`) or a bad column
file prints `Cannot use world source '<name>': ...` and exits without locking the folder. After the
`Serving` line the server prints `World source: generated` or `World source: imported (<map dir>;
generated outside the imported columns)`. `WorldSeed.Apply(world.Seed)` still runs for an imported
world, since its fallback columns depend on it. Clients need nothing new: they never generate, and
the chunks, columns and far LOD they stream are the source's. Tests: `WorldSourceTests` (the
default source fills exactly like worldgen and hands back the cached column; a custom source
supplies its chunks and columns and the fallback the rest; the save store wins over the source; the
LOD edit hooks, the fluid wake and the ground height and spawn read the source; `FlatWorldSource`
is the test double),
`ColumnFileCodecTests`, `ImportedMapSourceTests` (an exported generated region fills exactly like
worldgen, an absent or damaged chunk is air, a corrupt column file or a missing folder is refused),
the `source` rule in `WorldStoreTests`, and `ImportedWorldStreamingTests`
(over a loopback server, an imported world is played and settles its spawn on the map, and a bare
client `ChunkManager` receives its chunk, column and far LOD without generating anything; an
edited imported chunk is saved and wins on reload while unsaved chunks still come from the map).

**The main menu** has a MULTIPLAYER button (the main page no longer shares
`PauseMenuLayout`'s three-button stack; `MainPageLayout` owns the
main page). It opens the multiplayer page, which is shaped exactly like the worlds page
(`MainMenuPage.Multiplayer`): a scrolled list of `ServerStore.List()` (name over address) with
CONNECT / DELETE per row, ADD SERVER / DIRECT CONNECT / BACK across the bottom, and an empty
state. Between its title and the list sits the player's **name** (`MainMenuView.PlayerName`, `MenuListLayout.NameField`)
with a SAVE button (Enter in the field saves too): `PlayerNames.Validate` refuses spaces and anything outside 2..16
printable ASCII characters with a notice, and a legal name is stored as `GameSettings.PlayerName` (a reset keeps it),
which the client connects and hosts under and the chat shows. A fresh install picks a random `PlayerNames.NewDefault`
(`GameSettings.EnsurePlayerName`), so two players who never typed a name still load different save files instead of
whichever the join order handed them. ADD SERVER (`MainMenuPage.AddServer`) takes a NAME and an ADDRESS; DIRECT CONNECT
(`MainMenuPage.DirectConnect`) takes just an ADDRESS. `ServerAddress.TryParse` accepts
`host`, `host:port`, `[ipv6]:port` and a bare IPv6, defaulting the port; a bad address keeps the
page up with `MainMenuController.BadAddressNotice`. Servers live in one JSON file,
`%APPDATA%/CSVoxelEngine/servers.json`, owned by `ServerStore` (unique case-insensitive names via
`WorldNames.Unique`, most-recently-connected first, a temp-file write); a row CONNECT touches it
and returns a `ConnectTarget` through `MainMenuAction.Connect`, which Program turns into a real
session. An unreadable list shows the store-error notice and an unavailable empty state rather than
the normal empty-list prompt. Add, delete and touch refuse to write when the list cannot be read;
the legacy `ServerStore.List()` remains best-effort for callers that only need rows. A malformed
file is treated as empty only after it has been moved aside to `servers.json.bak`; if that recovery
move fails, the list is unavailable and mutations are refused. Missing files and invalid individual
entries remain tolerated, and a failed last-played touch does not prevent a row connection attempt.

The multiplayer page's bottom row is four slots spanning the panel (`MenuListLayout.Slot`): ADD SERVER /
DIRECT CONNECT / **HOST** / BACK. HOST opens `MainMenuPage.Host`, the saved worlds again (re-read like the worlds
page, sharing its scroll) with one HOST button per row, and across the bottom a digits-only PORT field
(`TextFieldState(digitsOnly: true)`; blank is `ServerAddress.DefaultPort`), a UPNP: ON/OFF toggle, NEW WORLD and BACK.
HOST on a row is refused for an old save format (the PLAY gate, `RefusesOldFormat`) and while the worlds are locked,
and an out-of-range port (`MainMenuController.TryParsePort`) keeps the page up with `BadPortNotice`; otherwise it
returns `MainMenuAction.Host` with a `HostTarget(world, port, upnp)` (`TakeHostRequest`). NEW WORLD opens the create
page with `View.CreateThenHost`: its CREATE checks the port first (so a bad port never leaves a stray world), creates
the world and hosts it, and its BACK/ESC return to the host page. The port and the toggle start from the last host
that started (`GameSettings.HostPort`/`HostUpnp`, restored by `HostSession.RestoreChoices`).

**An empty server stands still.** Both servers run their world through `GameServer.UpdateWorld`: with nobody online the
world is not updated at all (no clock, mobs, crops, furnaces or fluids), only the network is pumped, until somebody
joins. It is saved once as it stops, since its autosave stops with it. A world still loading, or whose spawn has not
settled, runs on (`SharedBreakServerTests`).

**Hosting from the game.** The game hosts in process, the way both reference Godot projects run a listen server: the
same `GameServer` over the same headless server-mode `World` the dedicated server runs, opened by the one shared
launch (`Networking/Hosting/ServerLaunch.Start`: the save-format gate, the world source, the save store's lock, the
operators, `WorldSeed.Apply`, the World and the listening server, each expected failure typed as a
`ServerLaunchFailure`; `ServerProgram` uses it too). A parsed player save that cannot restore its
legacy lanterns returns `InvalidSave` before listening, with the original file unchanged. Failed
World construction closes its store after stopping workers; a timed-out worker or writer can still
keep the seed or folder locked. Program defers the HOST click like a world open
(`PendingWork.Host`, a "Starting the server..." frame), then `HostSession.TryStart` builds the `HostedServer` and the
host's own client connects to it over loopback (`HostedServer.LoopbackAddress`) through the normal connect path, so
the host plays by the server's rules like everyone else. A refused start (`Port N is unavailable`, the world open
elsewhere, ...) returns to the host page with the reason (`Program.AbortConnect`, which lands on the host page
whenever a hosting session ends). The hosting player (`GameServer.HostPlayer`, the chat's local name) is always an
operator and never written to `ops.json`. The server ticks on the **main thread**, before the frame's client
world (`HostSession.Tick` at the top of `Program.OnUpdate`), exactly as the loopback tests run a server and a client
world side by side, so no world state is shared across threads; its chunk workers run on their own threads as on a
dedicated server. The network pump runs every frame, but the hosted world updates at most about 60 times a second
(`HostTickPacer`, `NetworkConfig.HostTickSeconds`), each time with all the time since its last update; at or below
60 fps every frame updates it. So nothing the pump reads may be a list `World.Update` rebuilds per call: it must be
queued until the pump clears it. The dedicated server's own loop is not paced.
A failing tick stops the server (saving the world) instead of the game, and the client then returns to the menu. Two worlds in one process share only what is safe to share: the content registries, the seed's
pure worldgen caches (each world's far-LOD cells are its own `LodManager.Cells`); the one process-wide hook that was not safe, the raw cell-write journal,
is per world (`ChunkManager.CellWrites`). The join address is the LAN IPv4 of the gateway adapter
(`LanAddress.Find`/`Pick`: up, not loopback, never link-local, private ranges preferred), shown once in the chat when
the host is in (`HostSession.AnnounceOnce`) and under the pause menu's buttons (`PauseMenuView.HostLines`), whose
third button reads CLOSE SERVER while hosting. CLOSE SERVER, a lost connection and the window closing all stop the
server (`HostedServer.Stop`: kick everyone, save the players and the world, release the folder) after the client
world is dropped, so the other players return to their server list. With UPNP: ON, `UpnpMapping` (Mono.Nat, UPnP or
NAT-PMP) forwards the TCP port in the background: discovery gives up after 5 s, a mapping another device already
holds on the port is left alone and reported, the lease (2 h) is renewed at half-time, and `Dispose` deletes the
mapping only when a readback still shows this session's per-session description; its state is the pause menu's
second line (asking / open at the external address / failed with the reason). A router that is itself behind a
carrier NAT reports a private external address: the mapping succeeds but the internet still cannot reach it.

**The wire protocol** is in `OpenGLTest/src/Networking/NetProtocol.cs`: `NetFraming` writes a
4-byte little-endian length then the payload whose first byte is a `NetMessage`, and
`PacketWriter`/`PacketReader` carry the fields (`BinaryWriter`/`BinaryReader`, strings 7-bit
length prefixed, `Vector3` as three floats). Every block or item id field is two bytes (a ushort) and goes
through `PacketWriter.WriteId`/`PacketReader.ReadId`, the one place that fixes an id's wire width; a chunk payload
is the palette form (`ChunkNetCodec`, inside Deflate): a mode byte (0 Uniform, 1 Indexed, 2 Direct), then one
little-endian id, or a byte holding the palette count minus one, that many little-endian ids and 4096 index bytes, or
4096 little-endian ids, then the state flag (0 none, 1 followed by 4096 state bytes), then the site-locked blocks players
placed in it (a ushort count and cell indices, version 202). The palette goes out as the chunk
holds it (stale entries cost a few bytes); the decoder refuses every malformed payload (an unknown mode, an index at or
past the palette count, a state flag other than 0 or 1, a placed cell past the chunk, truncation anywhere) as `InvalidDataException` and compacts the
cells with `ChunkBlocks.FromDense`, so a decoded snapshot never carries a duplicate or unused id.

**Character looks (version 220).** `ClientHello` ends with the player's `PlayerLook` (`GameSettings.Look`,
`PlayerLookCodec`: a style id of at most `PlayerLook.MaxStyleLength` bytes per slot, a byte per color and three more for a picked one, a count of at most `PlayerLook.MaxScars` scars and their ids, then the body, the bust, the eyewear's side and the closed eye). The server
keeps it on `ServerPlayer.Look` for the whole session, since only the main menu edits a look, and tells it once:
`PlayerSessions.ShareLooks` sends `PlayerLooks` (122, server to clients: a count, then a player id and look each) with
everyone present to the joiner and with the joiner to everyone else, before the first `PlayerList` that names them, so
nobody is ever drawn in the default look first. The client keeps them by id in `PlayerLookMirror` (`ClientMirror.Looks`),
from which `SyncRemotePlayers` dresses each `RemotePlayer` it makes, and forgets whoever a player list no longer names
(the list names everybody online, near or far). A style id the reader lacks is kept and shown as its slot's default; text
that is no id (`PlayerLook.IsStyleId`), a length or a count of scars out of bounds or a truncated look is a malformed frame, read before the
player exists, so its sender is dropped without having joined. Of scars that
exclude each other the look itself takes only the first. A client's own `PlayerLooks` or second hello is ignored.
Tests: `PlayerLookCodecTests`, `PlayerLookServerTests`, `NetworkEntitySyncTests`.

**Lanterns (protocol 46).** `LanternOpen` names a positive selected instance in the acting player's own inventory
or a placed cell (instance 0); `LanternMove` carries only a `ChestMove` intent. `LanternSessions` applies the same
`LanternAccess` click precedence as gameplay, validates owned selection or loaded/reachable placement on every move,
and returns `LanternContents` to viewers. `ChestClose` closes either panel. Fuel ticks only on the server;
clients replace snapshots. Whether a placed lantern burns is its cell's block (`litBlock`), told like any block change; its
fuel reaches only who opens it (protocol 204 dropped the lanterns from `StationState`). Each drop entry carries an optional
name-based instance payload, and `PlayerList` ends each entry with authoritative held id and whether it emits.
Protocol 46 combines the lantern layout (messages 72/73/74), upstream protocol 42's hotbar `MoveSlot`/`ClearSlot`
actions, upstream 43's skeleton role/outfit representation and upstream 44's world sounds (`SoundEvents`, message 90).
Upstream 42 and the earlier, incompatible lantern-branch 42 are historical published layouts; upstream skeleton 43
and the historical bridge 43 also differ. Upstream audio 44 and the historical lantern/hotbar 44 are incompatible
published layouts too. Historical bridge 45 and the planned bridge integration 47 are distinct from this layout.
Both hellos require an exact version match; none of those versions is admitted. No client-authored inventory/fuel
is accepted. `ChestServerTests` exercises rejection before join, current-version loopback sessions and hotbar
move/clear preservation of per-instance fuel alongside positional sound delivery. A remote player snapshot applies
held id/light and observes its action counter once, so updating its lantern pose never consumes a swing's sound. The
real dropped-lantern loopback case follows the thrown instance within pickup reach during its grace period; its
random pop and natural terrain cannot determine whether the fixture has a collector in range. It still uses the
real throw, authoritative pickup/credit and inventory delivery, with the full fuel and equipment assertions.

**Ids cross the wire by name** (`Networking/WireIds.cs`). Every numbered space is handed out in file-name order at
startup (blocks and items, molten materials, status effects, atlas tiles), so a client whose content differs from the
server's by one file would number everything after it differently. The server's numbers are the wire's: its
`ServerHello` ends with its name for every id of each space (`WireIds.WriteTables`: `SaveNames` names for blocks and
items, material names, effect names by bit, tile names by layer), and the client resolves each to its own id
(`WireIds.Read`, kept on `NetworkClient.Wire`). Every `PacketReader`/`PacketWriter` a client builds carries that table,
so `ReadId`/`WriteId`, `ReadMaterial`/`WriteMaterial` and `ReadEffectMask` translate in both directions, the chunk
payload's palette is translated on decode (`ChunkNetCodec.Decode(payload, wire)`) and a far-LOD mesh's vertex atlas
layers too (`LodNetCodec.Decode`); the server builds its readers and writers with no table. Only a drop, a primed block,
a lit stick and a falling block carry an id in an `EntityList` entry's item field (`NetEntityCodec.CarriesContentId`); a mob's
look, tier or phase there is plain data. Server content or a material the client lacks refuses the connection, naming
what is missing; an effect or texture it lacks is only dropped (no bit, layer 0) with a warning. A local id the server
lacks goes out as `WireIds.NotOnServer` (`ushort.MaxValue`, which the registry never assigns), and the server's
`BlockTables.IsAssignedId` guards refuse the intent. The client still checks every translated id that indexes a block
table (`BlockTables.RequireAssigned`, `AllInRange` over a decoded chunk's `Storage.IdSpan`), and an id outside its
content throws `InvalidDataException`, which disconnects with "The server sent bad data" instead of crashing.
`NetFraming.ProtocolVersion` must match in both hellos. Messages: `ClientHello` (version, name, the player's look), `ServerHello`
(version, player id, world name, seed, day clock, spawn, the id name tables), `KeepAlive`, `ChatSend`/`ChatMessage` (kind, sender, text, optional link, optional waypoint; `ChatMessageCodec`), `WaypointShare` (below),
`PlayerState` (eye, yaw, pitch, flags, the newest correction it acks, the ledge byte), `PlayerStatus` (the
player's server-owned status, `PlayerStatusCodec`: the creative/flight flags the server actually
granted, health, a dead flag, the knockback impulse and lift of the mob hits since the last
one, the air, the mana, the effect mask and the cave biome at the eye; sent at join, whenever it changed,
and once when a mode request was refused),
`PlayerCorrection` (a numbered eye the client must snap to, and a yaw to turn to or NaN: an illegal move undone, a
respawn, or a fight gathering its players), `PlayerList` (id, name, eye, yaw, pitch, flags, the last swing, the worn armor and, since protocol 249, the accessory worn on the eyes (`ArmorLook`), ...; each entry ends with the ledge byte and then, since protocol 151, what its staff shows, a `StaffLook`: the ready spell's color, the held channel and, since protocol 164, the charge it holds (`ChargeLook`), `StaffLookCodec`, see "A held channel and its beam" in `spells-and-effects.md`) and, since protocol 170, the tap hole the player drains (a flag, then the cell and the side, from `TapManager.FlowingHoleOf`, which `RemotePlayer.SetTap` turns into the reaching arm and `TapDrips` into the drops; `StationState` ends with the drained holes' latex, `TapManager.WriteNet`; see "Rubber trees and tapping" in `trees.md`) and, since protocol 225, the entity id of the animal the player milks (0 for none, from `MilkingManager.FlowingAnimalOf`; `RemotePlayer.SetMilking` turns it into the reaching arm and `MilkStream` into the spurts), `WorldIntent` (a client's world action, `WorldIntentCodec`), `IntentResult` (sequence id,
accepted), `BlockCorrection` (sequence id, then the authoritative cells around the intent's target),
`ChunkRequest`/`ChunkData` and `ColumnRequest`/`ColumnTerrain` (the streamed world,
`ChunkNetCodec`; a column answer is the whole `ColumnTerrain`, `EncodeColumn`), `LodRegionRequest`/`LodRegionBegin`/`LodRegionPage`/`LodRegionComplete`/`LodRegionAck` (one bounded streamed far region, `LodNetCodec` and `LodTransfer`),
`EntityList` (the live mobs, drops, primed blocks, lit sticks, falling blocks and, since version 74, every airborne projectile, `NetEntity`), `StationState` (the campfires, querns, kilns and
cast molds, `StationNetCodec`, then the smithing stations, the towers and, since version 38, the cells of the chests at
least one player has open, `ChestLids.WriteNet`, which is what swings a chest's lid for everyone, and since version 152 the arcana works: every alembic's input, smelt, how near steam it is (`SteamReach`) and full flag, stir count and gas layers, every orb table's aspect, orbs and whether it is infusing, and the gas pipes' side roles, `ArcanaWorks.WriteNet`), `ArcanaStudy` (message 99, protocol 153: a player's own study, `ArcanaStudyCodec`, sent to its owner at join, after every scan completion and whenever it changed) and `ArcanaRename` (100, client to server: a discovered spell's new name; see "Multiplayer" in `arcana.md` for the scan intents `ScanStart`/`ScanComplete`/`ScanCancel` and the `BookScan`, `BookLower`, `BookPage`, `BookLearned` player actions), `BlockChanges` (a batch of server cell changes, `NetCellChange`)
and `SoundEvents` (the world sounds made near a player, `SoundEventCodec`; see "World sounds" below), `SpellFx` (message 91, protocol 86: what the spells cast near a player showed, `SpellFxCodec`; see "Spell visuals in multiplayer" in `spells-and-effects.md`), `PickupFx` (message 97, protocol 143: the drops collected near a player, by anyone, each an item, its rarity and position, `PickupFxCodec`, played as the pickup sparkle and sound; see "Pickup sparkle" in `animation.md`), `OwnPickups` (message 107, protocol 175: what the player itself collected or was `/give`n since the last pump, `ServerPlayer.NotePickup`, `PickupNoteCodec`; after the inventory snapshot, it feeds the HUD's bottom-right pickup rows, flying icons and "New:" toast through `DropPickup.ShowOwn`, as in singleplayer)
and `InventoryState`/`InventoryRequest` (a player's server-owned inventory, `InventoryNetCodec`,
and its intents, `InventoryIntentCodec`), `QuestState` (a player's quest progress, `QuestStateCodec`, sent on join and after
every change; version 51, see "Quests (U-15)"; version 52 ends the station snapshot with the crucibles standing on the ground; version 85 adds the old codex's `StudyItem` inventory action and studied items (both gone since version 178), and stage separators and reagent keys in a staff slot's key list; version 53 with the ingot piles), and the waystone messages `WaystoneRename` (a client's rename request),
`WaystoneRows` (a player's registry rows) and `WaystoneOpened` (what a waystone activation came to; `WaystoneNetCodec`,
see "Waystones on a server"), and the sign messages `SignWrite` (a client's writing) and `SignTexts` (every written sign;
`SignNetCodec`, version 180, the alignment 181, see "Signs" in `player-systems.md`), and `ChestStackNearby` (version 182, a
client's STACK TO NEARBY CHESTS, no payload), and the magnifying glass's `ChestFilterTerm` and `ChestFilterMatches` (version
183, see "Magnifying glass" in `player-systems.md`), and `GardenPuzzles` (version 195: every Lost Garden puzzle somebody
touched, as garden, room, kind and a few bytes, `GardenPuzzleNetCodec`; sent whole at join and whenever
`GardenPuzzles.Version` moved, `GardenPuzzleSessions`. The clicks are ordinary `Use` intents, a step on a tile is judged from
the reported body, and all looks are ordinary cell changes; `GardenPuzzleServerTests`. Version 196 adds the waterfall rooms and
no frame: the petrified key is an ordinary drop thrown by an ordinary intent, and a client shows a thing soaking off its
mirrored drops; `GardenWaterfallServerTests`. Version 197 adds five kinds, which changes the layout every client builds for
itself, as does version 205, the planter and basin of the root channels, whose water runs on each side from the turns alone,
`GardenPuzzles.UpdateMirror`), and version 208, the deal of keys and gates and the
nooks that all solve the hidden wall), and `DungeonReadout` (version 213: what the HUD's dungeon strip tells one player of
the dungeon they are in, or that they are in none, `DungeonReadoutCodec`; `DungeonSessions` works it out per player a few times
a second, since a client has no seed to find dungeons by, and sends it when it changed). Version 206 adds no frame either: it changes how much each inventory tab holds, by which both
sides judge a pickup and a craft (see "Pools, tabs and room" in `player-systems.md`). The intent protocol came with version 3: a client
never writes a cell (the old raw `BlockEdit` is retired and refused), every intent carries a
per-player sequence id, and `InventoryState` carries the id of the newest intent it reflects.
Version 4 added the status payload of `PlayerStatus`, the
`PlayerCorrection` message (id 25), the correction ack in `PlayerState` and the `Respawn` intent.
Version 5 made a column answer the whole `ColumnTerrain` (heights, water levels and the corner
climate) instead of the heights alone, so a client derives nothing from worldgen.
`ProtocolVersion` 6: `EntityList` also carries `NetEntityKind.PrimedBlock` (4;
`ItemId` the block that primed, `Health` the fuse remaining and `Ammo` the whole fuse, both in
milliseconds) and `NetEntityKind.FallingBlock` (5; `ItemId` the block), and an older client is
refused at hello. A slime entry's `Ammo` (a goblin's flint) carries the slime's size; the layout
did not change, so no version bump: an older server's 0 reads as the smallest size, and a mirror
whose reported size differs is replaced (`ClientMirror.KindMatches`). A hell, sky or tower mob's `Ammo` carries its
attack count the same way (`RealmMob.AttackCount`, see "A mirror's attack clip"), with no bump either. Every
entry is written and read by one codec, `NetEntityCodec`. Version 9 ends `PlayerStatus` with the player's air byte. Version 10 lets an `Attack` intent carry the sword's swings (`NetAttackKind.SwordCut`/`SwordBackCut`/`SwordChop`, mapped by `NetAttacks`) and the player list their `NetPlayerAction`s; an older peer would refuse the intent as malformed and drop the connection. Version 11 ends `PlayerStatus` with the player's mana and its max (two ints, clamped on read). Version 12 adds the `Cast` world intent (its slot byte) and the `SelectStaffSlot` inventory action; an older peer would refuse either as malformed. Version 14 adds the `BindStaffSlot` and `ClearStaffSlot` inventory actions (the spell table); an older peer would refuse either as malformed. Version 15 adds the known spell parts (`KnownParts`, by key) to the `InventoryState` snapshot. Versions 19, 20 and 21 add the gear equip actions, the per-player chest messages and the worn armor pieces at the end of each player list entry (see "Gear and equipment" and "Chests" above). Version 48 (47 stays reserved for the bridge integration) changes what a crawler's attack count names: a spider's bite and web shot by its remainder of 2, a scorpion's pinch, sting and spit by its remainder of 3 (see "Spiders", "Scorpion"); an older peer would replay the wrong clip. Upstream version 44 adds the `SoundEvents` message (see "World sounds"); an older client would not know it and an older server would leave its clients deaf to every mob. Version 43 packs a skeleton's `EntityList` `ItemId` as its role and outfit only (`Skeleton.PackLook`/`UnpackLook`: the role in the low bit, the outfit code above it), since a skeleton no longer has a floor tier; an older client would read a warrior or an armored skeleton as another look. Version 40 lets `EntityList` carry the scorpion (`NetEntityKind.Scorpion` 66), a crawler on the wire like the spiders, its attack count naming pinch (even) and sting (odd); an older client would not draw it. Version 39 lets `EntityList` carry the spiders (`NetEntityKind.Spider` 64 and `SpiderBroodmother` 65): cave mobs whose `ItemId` also packs the face they cling to above the tier byte (`CrawlerMob.PackStance`, 0 = airborne) and whose yaw is the heading's angle on that face (`CrawlFrame`; see "Spiders"); an older client would not draw them. Version 35 ends `ServerHello` with the server's id name tables and translates every id a client reads or sends through them (see "Ids cross the wire by name" above); an equip of a stackable and a chest stack deposit carry their id at id width instead of an int. An older peer would misread the hello. Version 34 sends the chunk payload in the palette form (a mode byte, then one id, or a palette of up to 256 ids with one index byte per cell, or one id per cell past 256 distinct ids, then the state as before; see "The wire protocol" above); an older peer would misread every `ChunkData` frame. Version 33 makes block and item ids two bytes (`PacketWriter.WriteId`) everywhere an id travels: the chunk payload (then a dense ushort per cell), cell changes and corrections, entity item ids, worn armor, inventory and world intents and the station frames; an older peer would misread every frame carrying an id. Version 32 ends each anvil of the `StationState` frame with its stacked metal's id and count and adds the `Forge(cell, recipe)` world intent (see "The bloomery and the anvil"); an older peer would misread the station frames and refuse the intent as malformed. Version 31 packs a skeleton's role and outfit above its tier in its `EntityList` `ItemId`
(`Skeleton.PackLook`/`UnpackLook`: tier in the low 3 bits, the role bit, the outfit code on top; a mirror whose look
differs is replaced, `ClientMirror.KindMatches`); an older client would read a warrior or an armored skeleton as another
tier. Version 30 ends every `ChatMessage` with an optional link (its suggested command, empty for none, then its start and length in the text; `ChatMessageCodec`, the frame's one writer and reader, which refuses a command the input could not hold or a span outside the text); an older peer would misread the frame. Version 29 lets `EntityList` carry the cave mobs (`NetEntityKind.Shardling` 15, `Sporeling` 16 and `Magmaborn` 17): the depth tier rides `ItemId` (clamped to 0..`MobConfig.CaveMaxTier` on read; a mirror whose tier differs is replaced, `ClientMirror.KindMatches`) and the attack count rides `Ammo` (see "Cave mobs"); an older client would not draw them. Version 28 appends the eye's cave biome byte to `PlayerStatus` (`PlayerStatusData.CaveBiome`, an undefined value reads as Plain); an older peer would misread the status. Version 27 appends each battle tower's altar state byte to its `StationState` record and lets `EntityList` carry the Skeleton King (`NetEntityKind.SkeletonKing` 14: its fight phase rides `ItemId`, clamped to 1..3 on read, and its attack count rides `Ammo`, slam, volley and summon by remainder; see "Battle tower"); an older peer would misread the station frames and an older client would not draw the king. Version 26 appends the battle tower locks at the end of `StationState` (`TowerManager.WriteNet`/`ReadNet`: each tower's cell, center and radius, and per floor its band, piles left, skeletons left and door bit, bounds-checked; see "Battle tower"); an older peer would misread the station frames. Version 25 lets `EntityList` carry the battle tower's skeleton (`NetEntityKind.Skeleton` 13): its tower tier rides `ItemId` (a goblin's torch byte, 0 for other mobs; clamped to 0..`MobConfig.TowerMaxTier` on read, since a mirror cannot derive it from where it stands, and a mirror whose tier differs is replaced, `ClientMirror.KindMatches`) and its attack count rides `Ammo` (melee even, shot odd, see "A mirror's attack clip"); an older client would not draw it. Version 24 adds waystones: the `Waystone(cell)` world intent and the `WaystoneRename`, `WaystoneRows` and `WaystoneOpened` messages (see "Waystones on a server"); an older peer would refuse the intent as malformed and never open a waystone. Version 23 adds the sandworm boss (`NetEntityKind.Sandworm` for its head, its phase in the ammo field, and `SandwormTarget` for the point it will surface at; see "Sandworm"); an older client would not draw it. Version 22 appends the bloomeries and anvils to the `StationState` frame and adds the `Hammer` world intent (see "The bloomery and the anvil"); an older peer would misread the station frames and refuse the intent as malformed. Version 18 lets `EntityList` carry the sky mobs (`NetEntityKind.Galeraptor` 9 and `Cloudgolem` 10, the
mob fields only: a flyer's whole position and velocity ride the entry and its flight follows from its kind, and a
mirror's zone tier, and so its pool, follows from the column it is first seen over; from version 159 a galeraptor's
`ItemId` is its `RaptorPhase` (up to version 200 its live ground mark followed it as an entry of kind 83, which nothing
uses since), see "Sky mobs"; versions 140-158 carried the id of a player it lifted there, which it no longer does); an older client would not draw
them. Version 158 adds the vulture and the giant scarab
(`NetEntityKind.Vulture` 193, `GiantScarab` 194; the animal fields only: the vulture's perch, circle and dive ride the
posture byte, the scarab's tell, charge and burrow its counted actions). Version 224 adds the sky islands' animals
(`NetEntityKind.SkyManta` 195, `CloudSheep` 196, `ShrineFox` 197; the animal fields only: the glide, the float with the
missing wool, and the sit ride the posture byte, the rest are counted actions). Version 225 adds the livestock
(`NetEntityKind.Buffalo` 198, `Cow` 199; the animal fields only), ends a tamed animal's bond with the share of its milk it has
left (`NetBond.Milk`) and lists whom each player milks. Version 273 adds the moose (`NetEntityKind.Moose` 207, the animal fields only), 275 the ostrich (`NetEntityKind.Ostrich` 209, the same). Version 262 adds the dinosaurs (`NetEntityKind.Raptor` 201, `Pterodactyl`
202, `Triceratops` 203; the animal fields only: the stalk, the dive, the circle and the worn-out daze ride the posture byte, the
rest are counted actions), ends a bond with the number of the chests the animal carries (`NetBond.ChestId`, 0 for none; the bond's
`LoadedBit` says whether anything is in them), lets a `ChestTarget` name them, and adds the intent `MountRam` (44, no fields: the
server checks the front seat and its own clock, `Rides.RamAsked`). On master they came in as version 267, after 266. Version 268 adds the T-rex
(`NetEntityKind.TRex` 204; the animal fields only: up, charging and raging ride the posture byte, its stones are projectiles). What a pet carries needs no field of its own: the drop goes out as a
loose one moving with the pet, and a client tells an unkillable companion from the bond and the entity file. Version 17 lets `EntityList` carry the hell mobs (`NetEntityKind.Hellbrute` 7 and `Cinderwitch` 8, the
mob fields only: a mirror's layer, and so its pool, follows from where it is first seen); an older client would not
draw them. Version 82 ends every `EntityList` entry with a mob's regional danger byte (`NetEntity.Danger`, `RegionDanger.Pack`: the tier, the champion flag and its trait, 0 for the rest), which the client applies through `ClientMirror.MirrorDanger` before the health so the mirrored pool is the mob's own. Version 89 ends every entry with the mob's guard byte as well (`NetEntity.Guard`, `MobGuard.NetFlags`: bit 0 up, bit 1 staggered), which a guarding mirror shows through `Mob.MirrorGuard`. Version 147 ends every wild animal entry with its tame bond (`NetEntity.Bond`, a `NetBond`): the `TameBond.NetFlags` byte (0 wild; bits tamed, saddled, staying, ridden) and, when tamed, its owner's player id (`TameBond.SharedOwnerId` for a pet tamed in singleplayer, anybody's; 0 when the owner is offline) and its rider's; the client mirrors it through `Animal.MirrorBond`, which keys the owner as `TameBond.MirrorKey(id)` so the client's own clicks are judged as the server will judge them (see "Taming and mounts" in entities.md). It also adds the `Dismount` intent (`NetIntentKind.Dismount`). The server seats a rider on the replay of its `Use` intent (`Rides.TryMount`: the owner only, within `TamingConfig.MountReachBlocks`) and from then on judges that player's `PlayerState` by the mount's rules instead of `MovementRules` (`Rides.JudgeState` -> `MountMoveRules.Judge`: the mount's pace with `SpeedSlack*` and a `SpeedBurstBlocks` allowance, a body that must not overlap a solid, a ground mount's rise bounded by its jump and its hover by `HoverGraceSeconds`, a flyer's by its climb rate and ceiling), carries the mount to the accepted seat and corrects a refused state back onto it (`PlayerCorrection`, which a riding client applies through `Rides.ApplyCorrection`); states from before the client took its seat are ignored for `SeatSyncSeconds`. The client starts and ends its own ride from the mirrored bond (`Rides.FollowServer`: its id as the rider), predicts the mount and leaves the mirrored entry's position alone while it carries it (`Animal.IsCarriedHere`); every other client pins a riding remote player to its mount's seat (`Rides.PinRemoteRiders`) and poses it from the bond, so rider and mount move as one. `MountServerTests` and `MountMirrorTests` cover it. Version 16 makes a crucible carry one entry per metal (the alloy kiln): a `StationState` kiln entry writes a metal count (at most `CrucibleComponent.MaxMetals`; `StationNetCodec.ReadCrucible` refuses more, a material 0, a repeat or a negative amount) and each metal's id, molten and pending ml, and the `InventoryState` crucible a `Metals` list; an older peer would misread the station frames. Version 13 ends every `EntityList` entry, of every kind, with a status-effect byte mask (`NetEntity.Effects`: a mob's `StatusEffect.Bit`s, 0 for a drop, explosive, or falling block) and ends `PlayerStatus` with the player's own effect mask (`PlayerStatusData.EffectMask`); both codecs carry the mask raw and the client drops unknown bits when it mirrors them, and an older peer would misread every frame after the first entry. Version 8 is reserved (an entity kind since removed). Version 64 ends `StationState` with the tanning vats (cell, block id, water, bark, hides, progress, leather; see "Leatherworking"). Version 63 turns the anvil into the work station (anvils, fleshing beams, leather tables): each entry also carries the finished result waiting on it for its collect item (id and count; see "Work stations"). Version 60 adds the `CreativeQuest` inventory intent (the quest id, then an earn byte): the server applies it to a creative player's own quest log (`InventoryIntentRules.ApplyQuest`, `QuestLog.ForceEarn`/`ForceUnearn`) and the changed log goes back as its `QuestState`; an older peer would refuse it as malformed. Version 58 adds the offhand slot: the inventory snapshot carries `InventoryData.Offhand`, `NetInventoryAction.SwapHands` is new, the equip, move and clear intents name the offhand by slot index `Inventory.OffhandIndex`, and each `PlayerList` entry ends with the offhand's held item id and lit flag. Version 57 retires `NetEntityKind` 6. A
`WorldIntent` is the sequence id, a `NetIntentKind` byte, the eye and the unit aim the action was
made from, then that kind's fields (`WorldIntent`): `BreakStart`/`BreakComplete(cell)`,
`Place(hit cell, face normal)`, `Use(cell under the crosshair, optional)`, `Throw(charge 0..1)`,
`Attack(punch | slice | slice return)`, `Respawn` (nothing more; never rate-limited, edits no
cell), `Cast(slot)` (a held staff's spell slot as one byte; never edits a cell, rate-limited) , `Hammer(cell)` (one tool hit on a work station: a hammer on an anvil, a knife on a fleshing beam or leather table; never edits a cell, rate-limited), `Waystone(cell)` (a trip to the
discovered waystone at that cell from the one the player last activated; never edits a cell, rate-limited) and
`Forge(cell, recipe)` (a pick from a work station's recipe list, the recipe named by its result id; never edits a cell,
rate-limited, answered with the inventory). `StumpHit(cell)` (a left-click blow on a tree stump holding a log: the server judges its own ray and wobbles the log; never edits a cell, rate-limited; the stump logs ride the station snapshot, after the lanterns). `SelectMetal(cell, material)` (a pick from a smeltery's
metal list, protocol 77: the metal its faucets pour, 0 to clear; never edits a cell, rate-limited). `SideConfig(cell, side,
role, connected)` (a change on a pipe's side configuration or a machine's screen, protocol 115: the side in `Slot`, the
role and an off bit in `Material`; a pipe's cut side is a cell edit, answered with the cells; the machines', item pipes'
and (protocol 116) fluid pipes' roles ride the end of the station snapshot, the machines' roles after what each machine
holds and its progress (protocol 117); rate-limited). Its
reader refuses an unknown kind or attack, a cast slot at or past `SpellConfig.StaffMaxSlots`, a
non-finite or far-out eye, an aim that is not close to a unit vector and a normal component
outside -1..1 as an `InvalidDataException`, renormalizes the aim and clamps the charge. An
`InventoryRequest` is the sequence id, then a `NetInventoryAction` byte and only that action's fields
(`InventoryIntent`): `SelectSlot(slot)`, `DropSelected`/`DropAllSelected`, `DropItem(isInstance, id, whole)` (Q over the open
panel, protocol 177: any item the player holds, through `ThrowAction.ThrowItem`), `Equip(slot, isTool,
id)` (a stackable's id or a tool's instance id), `Craft(recipe file name, batch, fed member per
ingredient)`, `CreativeGrant(id, count)`, `CreativeClear(id)`, `PickBlock(id)`, `SelectStaffSlot(slot)` (the held staff's selected spell
slot, refused without a staff or for a slot it lacks), `BindStaffSlot(slot, part keys)` (binds a
recipe to the held staff's slot through `HeldStaff.TryBind`: refused without a staff, for keys that do
not resolve, for a part the player does not know (`KnownSpellParts`; creative knows all) or for a
recipe `StaffBinding.TryBind` refuses against the staff's tags), `BindCircle(slot, circle text)` (binds
a spell circle through `HeldCircles.TryBind`, which spends the orbs and returns the empty ones: refused
for a text that is no circle and for whatever `CircleBinding.TryBind` refuses; an accepted one counts
toward the player's `bind` quest requirement) and `ClearStaffSlot(slot)` (refused
without a staff or for a slot holding neither a spell nor a circle). The reader is
bounds-checked: an unknown action, an overlong recipe name, more than
`InventoryIntentCodec.MaxCraftMembers` members, more than `MaxSpellParts` part keys or a key
longer than `MaxPartKeyLength` is an `InvalidDataException` (the sender is
dropped like any malformed frame), while merely out-of-range values parse and are refused. Version 153 ends `PlayerStatus` with the climate (`PlayerStatusData.Heat`, `Cold`, `ColdHits`): each gauge in
`ClimateConfig.NetSteps` steps and a wrapping count of the cold's hits, which the client mirrors
(`ClientMirror.ApplyNetworkClimate`, before the health, so a moved count bills that status's health drop as the cold's
and flashes the frost crystals instead of the screen); its slowdown, haze, crystals and warning line are derived from
them (see "Climate: heat and cold" in player-systems.md), and the server judges moves with the same slowdown.

**The server** (`OpenGLTest/src/Networking/ServerSide/GameServer.cs`, the composition root over `ServerTransport`, `PlayerSessions`, `IntentReplay`, `StreamRequests`, `ServerBroadcasts` and `ServerChat`, which share a `ServerState`) is a dual-mode `TcpListener.Create(port)`
(IPv6 any with IPv4 mapped, so `[::1]:port` works like `127.0.0.1:port`) with one reader thread per
connection that only frames inbound bytes onto a `ConcurrentQueue`; `Pump` (main thread) drains it
and owns every piece of `World` state, so the simulation stays single-threaded exactly like the
client. A transient `SocketException` from the accept is logged and retried rather than ending the
accept thread. Each `Handle` call in `Pump` runs inside a try/catch: a short or malformed frame
(`EndOfStreamException`, `IOException`, `InvalidDataException`, `FormatException`,
`ArgumentException`, `ObjectDisposedException`) logs, closes and removes only that client. A send only
queues the frame: each connection's `OutboundQueue` writes its frames in order on a thread of its own, with a
`NetSendTimeoutMs` write timeout, and a failed or timed-out write ends the queue and queues the connection's
removal. A chunk or column is captured on the main thread and packed (`ChunkNetCodec`, a Deflate) on that writer
thread, which may read only what it was handed, never the live world. A frame goes out in slices with the timeout each
(`NetFraming.WriteFrame`), so a slow link that still moves is never taken for a dead one, and a failed send is logged
with its reason. **The streamed world is paced:** since the queue is in order, a chat line waits behind everything
queued before it, so chunks, columns and far-region pages are only added while fewer than `NetBulkQueueBytes` wait
(`StreamRequests.HasRoom`, `ClientConnection.WaitingBytes`), over a socket send buffer held to `NetSendBufferBytes`.
Until then a chunk or column request waits in the client's `TerrainRequests` (`StreamRequests.ServeTerrain`), where one
asked again is not queued twice (nor sent twice while the first answer is still in the line, `IsOnItsWay`), and the chunk is captured only as it is queued, so later cell changes follow it. A
column nobody has generated yet stays waiting while a pool thread generates it, a batch at a time
(`StreamRequests.BuildMissingColumns`): the tick only peeks (`IColumnSource.TryPeek`), so a player who teleports far
never holds up the server for everyone. A client's far regions are not built while its chunks wait, and it keeps at most `NetChunkRequestsInFlight` chunks asked for.
`Close` lets what is queued go out first, so a kick's message arrives; `Stop` waits `NetLastFramesMs` for it. The accept thread queues each new connection on `ServerTransport.Accepted` before its reader starts; `Pump`
moves the ones that have not said hello into `ServerState.Pending`, and once a second sweeps (`PlayerSessions.SweepIdleConnections`) every
connection, hello'd or pending, whose reader saw no frame for `NetIdleTimeoutSeconds`
(`ClientConnection.LastInboundAt`, `Volatile` ticks; clients send `KeepAlive` every
`NetKeepAliveSeconds` and their state at 20 Hz). `Stop` closes the pending ones too. Every
connected player is a **`ServerPlayer`** (`OpenGLTest/src/Networking/ServerSide/ServerPlayer.cs`): id, a name
unique among the players online by its save slug (the client's name made legal by `PlayerNames.Sanitize`; a clash
gets the smallest free number appended within `PlayerNames.MaxLength`, "Bob" then "Bob2"), its
**own** `Inventory` (`Inventory.Empty()` for a newcomer), server-owned `Creative`/`Flying` flags
(survival by default), its own health and respawn eye (see "Player status" below), the accepted
pose and `LastStateAt`. On `ClientHello` (`PlayerSessions.Join`) it assigns an
id, loads the player's file (`ServerPlayerSaves`: `players/<slug of the name>.json` in the world
folder, the `PlayerSaveCodec` shape — health and respawn eye included — written through the
world's `ChunkSaveStore` — `World.SaveStore` — which accepts that one subfolder), replies
`ServerHello` with the saved position or else the **join spawn** (the server camera's position
captured at the first hello; the camera never follows the players, so a later joiner never spawns
wherever the players online have wandered, possibly inside rock), teleports the player there
(`ServerPlayer.Teleport`, which starts its fall tracking; a player with no saved respawn eye gets
that spot as one), sends that player's inventory and status, and broadcasts a system chat and the
player list; players are saved again on leaving, in `Stop` (before the world's `SaveAndDispose`
shuts the store) and every `AutosaveIntervalSeconds`. Thereafter it relays chat, records
`PlayerState` into the player list (sent every `NetPlayerListSeconds`, 10 Hz) — its flags
(`NetPlayerFlags`, the client's `C` toggle) are only a request: `ServerPlayer.Creative` is set
only while `GameServer.MayBeCreative` holds for that player, and flight only with it, and its
position goes through the movement rubberband (both below) — syncs the day clock
(`NetTimeSyncSeconds`), serves `ChunkRequest`/`ColumnRequest` from the loaded world
(`ChunkManager.TryCaptureChunk`; a column through `ChunkManager.ColumnSource`, exactly what its own
mesher reads, encoded by `ChunkNetCodec.EncodeColumn`), queues `LodRegionRequest`s (`StreamRequests`, deduped
per connection, `ClientConnection.LodLedger`) and holds only one serialized far region
server-wide, emitting at most eight pages per `Pump`, fewer on a connection that does not keep up. The region is built, encoded and hashed on a pool thread, one at a
time (`StreamRequests.Build`, `LodRegion.BuildMeshData`), skipping any whose client has gone; a column changed
meanwhile has it built again. `LodTransferCredit` keeps a peer's one logical-region credit blocked
until its matching ACK, cancellation or disconnect; a stalled send can release the raw server
serialization slot after its progress timeout without granting that peer another region. Successful
Begin/page sends refresh that timeout, while stale nonces cannot release credit.
The component's internal mesh-producer seam defaults to the same source-backed
`LodRegion.BuildMeshData` call; headless loopback tests supply a bounded mesh without
constructing a server `World` or starting its generation worker. The server replays each
`InventoryRequest` intent (`IntentReplay.OnInventoryRequest`) against **the sender's** inventory only — `InventoryIntentRules.Apply`
(a slot must be on the hotbar; equip only what the player owns, or toggle off what the slot
already shows; craft through `Inventory.TryCraft` with exactly the fed members, so a refused craft
spends nothing; creative grants and clears only while `ServerPlayer.Creative`; pick-block through
`Inventory.PickBlock`, which grants only to a creative player; a staff bind only with a staff in hand, keys that resolve,
parts the player knows and a recipe valid against the staff's tags, and a clear only on a bound slot,
both through `HeldStaff`) and a Q-drop through
`World.ThrowSelected(wholeStack, eye, forward, inventory)` from that player's eye and look and out
of that player's inventory, never the server camera — and **always** answers with a full
`InventoryState` snapshot to that player alone, accepted or not, so a refused intent rubberbands
the client's optimistic copy. Drops are picked up per player: a server-mode world's `DropPickup.Update` reads the
connected players from `World.ServerPlayers` (the server's list) and `DropManager.Update`'s
multi-collector overload (`DropCollector`) flies each drop in a loaded chunk to the nearest player
whose inventory has room (a drop in an unloaded chunk is neither collected nor simulated; one
nobody can take lets go and falls), crediting that player's inventory and flagging
`ServerPlayer.InventoryChanged`, which the next `Pump` answers with that player's snapshot. The authoritative
side also runs `DropManager.MergeAndExpire` (`DropPickup.Update`, never on a client): every
`SimulationConfig.DropMergeIntervalSeconds` it removes loose drops older than `DropDespawnSeconds` (a drop with its
own instance data or stuck in something never expires) and bunches loose drops of one id within `DropMergeRadius` into
one **pile**.

**Item piles.** One `ItemDrop` is a pile of `Count` items of one id, of any size: there is no cap. A drop with its own
instance data (a tool, gear, a bound staff) is always a pile of one and never merges. `ItemDrop.MergesWith` merges two
resting piles or two airborne ones, never one of each (a throw passing over a pile flies on and joins it on landing);
the bigger pile keeps its place, and `Absorb` keeps the youngest age and the longer remaining pickup wait. Whatever
puts several of one item into the world makes one pile per item kind, never one drop per item: `DropManager.Spawn`/
`SpawnAt` take a count, `SpawnAll`/`SpawnAllAt` group a list (`Piles`), a felled tree's cells are grouped per kind within
`FellPileReachBlocks` (`PilesWithin`), and a whole-stack throw (`ThrowAction`) is one pile on one arc. Something that
takes a single item from the ground (a crow, the volcano altar) uses `TakeOne`, so the rest of the pile stays. A
collected pile is one `Collected` entry with its count beside it (`CollectedCounts`); `DropPickup.CreditPile` gives the
player what fits (`Inventory.AddUpTo`) and `ReturnUntaken` leaves the rest lying as one pile, so the pickup note names
what was taken. `ObjectPasses.DrawItemDrops` draws `ItemDrop.PileCopies(count)` copies, one to five, at fixed offsets, so a
pile grows with what it holds and never jitters. The count rides the drop entry's `Health` field (protocol 133), so a
client shows the server's piles, and the save's `DropData.Count` (`DropMergeTests`,
`GameServerTests.AThrownStackReachesClientsAsOnePileAndAPickerWithLittleRoomLeavesTheRestAsAPile`;
`visual-examples/drop-piles.json`). The
server camera and `World.Inventory` never collect.

**World sounds.** Every sound a `World` component makes goes through `World.Sounds` (`Audio/WorldSounds.cs`):
`PlayAt(group, position, exceptPlayerId, volume)` for a sound in the world and `Play(group, volume)` for the local
player's own (a swing's swoosh, a pickup, the cast burst, equip clicks, the floor-clear jingle, its own landing), which
plays centered. The volume, 0..1 of the clip's own level (default 1), travels as one byte per sound (protocol 141). Singleplayer and a
client play a positional sound through `SfxManager.PlayAt` in true 3D: the clip's mono downmix goes to one of
`AudioConfig.SfxVoices` OpenAL sources (`SpatialVoices`, the oldest taken over when all play) at the sound's position,
and OpenAL Soft places it against the listener, the local eye with its full look direction and up vector (pitch
included), which `Program.OnRender` hands `SfxManager.SetListener` each frame. With HRTF on (`AudioDevice.SetHrtf`, the
Audio tab's "3D Audio (Headphones)" toggle, `GameSettings.Hrtf`, applied live) a sound is heard in front, behind, above
or below over headphones; off, OpenAL only pans it between the speakers. The loudness is the game's own
(`SoundFalloff.Gain`: full inside `AudioConfig.SfxFullVolumeBlocks`, falling off quadratically to silence at
`SfxRangeBlocks`, times the SFX volume), so the context has no distance model; there is no occlusion or doppler. The
ambience and the centered sfx mix stream through head-locked sources (`AudioOutput`), which never move with the
listener; one thread (`AudioPump`) refills every such source each `AudioConfig.OutputPollMilliseconds`, and an
output's `Dispose` takes it off that thread before freeing its source (and, for the last one, the device). The same
thread asks every `AudioConfig.DefaultOutputPollMilliseconds` whether the system's default output changed or the open
one is gone, and moves the device there with everything playing on (`AudioDevice.FollowDefaultOutput`,
`alcReopenDeviceSOFT`; not on Linux, where the sound server moves the stream itself). The
ambience's .mp3 pool is decoded on the thread pool only once the first world shown has its `WorldLoadGate` sphere
meshed (`WorldAmbience`, or the gate's timeout), so the decode stays off the mesh pool's first seconds; each clip
joins its pool as it is decoded (day and night in turn), so the first is playable about half a second after the start. The dedicated server builds none of this. **Under water** every world sound is muffled, per listener and so on each client by itself: `Program.OnUpdate`
hands `SfxManager.SetUnderwater` the camera's `IsEyeInWater`, which eases one amount (`UnderwaterMuffle.Step`,
`AudioConfig.UnderwaterEaseRate`) and gives it to both paths: the centered mix crossfades its world bus to a two-pole
low-pass at `UnderwaterCutoffHz` and `UnderwaterGain` (`SfxMixer.Muffle`, eased per sample over
`UnderwaterSmoothingSeconds` so a change never clicks), and the 3D voices get OpenAL's EFX low-pass as their direct
filter (`SpatialVoices.SetMuffle`: `UnderwaterMuffle.Gain`/`GainHf`; a device without EFX logs once and stays dry).
The interface's sounds play on the mixer's own dry bus (`SfxManager.PlayUi`) and are never muffled; a menu clears the
muffle (`ClearUnderwater`). A server-mode `World` plays nothing and
queues each `PlayAt` as a `SoundEvent` (at most `NetworkConfig.NetSoundEventsPerBroadcast` between broadcasts);
`ServerBroadcasts.BroadcastSounds`, every `Pump`, sends each player the queued sounds within `SfxRangeBlocks` of it that
were not made for it (`SoundEventCodec.SelectFor`) as one `SoundEvents` frame, and the client plays them where they
happened. What the server sends: a slime's hop and landing (`SlimeManager.PlaySound`, set only where the slimes are
simulated, so a client's mirrors never sound twice), a mob's hit and death (`MobStrikes.ShowLandedHit`; a client never
strikes a mirror, so it hears only these), a spell bolt's impact (excepting the caster via `PlayerContext.PlayerId`,
whose client heard its own preview bolt land), a block set down or broken (`BlockPlacer.PlaceAgainstFace` and
`BlockEditor.RemoveBlock`, the block's `placeSfx`/`breakSfx`, excepting the player whose client predicted the edit; a
break nobody predicted, a den dug out, a trampled egg sac or what a blade's swing or a scythe cut, excepts no one), an item use that sounds (`WorldItemUse.DispatchUse`,
the item's `use.sfx`, excepting the user: an applied use, or a fire starter's strike that did not catch,
`ItemUseResult.Sounds`), what that strike left at its target (a lit fire's `ignite`, or `ignite_fail` from
`IItemUseWorld.StrikeFizzled`, excepting no one: only the server's roll knows which), a falling block's landing (its place group), a primed block's
fuse, a thrown item or arrow striking a block (that block's hit group), a work station's finishing blow
(its `workstation.doneSfx`), a multiblock formed by hand (`multiblock_form`, excepting the builder), an item or fuel put
into a station (`BlockInteractions.SoundInsert`, the item's `insertSfx`, excepting the player whose client predicted it:
a campfire, a quern, a kiln, a bloomery, a machine, a work station's stack, a spinning wheel, a loom, a salted hide, a barrel, a drying rack), a quern's
turn and its product (`QuernManager.PlaySound`, `quern_grind` per turn and `quern_done`, set only where the querns are
simulated, excepting no one), a landing from a height (`LandingSfx.Sound`: a mob's in `World.Update`, excepting no one,
and a player's in `PlayerSessions.PressOnLanding`, excepting that player, whose `LocalPlayer` plays its own centered;
its volume is the fall's), hot metal cooling in water, a crucible's pour (excepting the pourer), a pressed bellows, a harvested crop (excepting a
right-clicking harvester), a first-time waystone activation, a waystone trip's departure (excepting the traveler,
whose client plays its own on landing), another player's hurt and death (`PlayerSessions.TickPlayers` compares each
player's health with `ServerPlayer.SoundedHealth` and plays `SfxLibrary.PlayerDamageGroup`, excepting that player,
whose `LocalPlayer.NotifyPlayerHurt` plays its own) and another player's mining and hammer blows (`IntentReplay.SoundHit`:
the first hit of a break, the break itself and each accepted hammer hit, excepting the miner, whose client plays every
hit itself; the hits between the first and the last are not heard by others). What each side derives itself instead:
the chest lids (`ChestLids.LidStarted`, which follows the viewers the station broadcast carries, so a server never
queues them) and the rattle of a chest refused to this player (`ChestLids.Rattled`), the door swings and a crate's lid (`DoorSwings.SwingStarted` and `Flipped`, which follow the cell's state on every side),
the water splashes (`BodySplashes`, called by `AmbientEffects.UpdateSplashes`: every body a side sees crossing a water surface hard enough to throw
droplets splashes there, or plops below `AudioConfig.SplashMinScale`; a body coming up out of the water plays the
lighter `splash_exit` run-off instead, `SfxLibrary.SplashGroupFor`), a bellows swelling back once the last body is off
it (`BellowsSquash.Released`, `bellows_return`, raised on every side that sees the feet and only for a bag pressed at
least `AudioConfig.BellowsReturnMinPress` down), the interface's button press and release
(`ButtonClickSounds`, see "Interface sounds" in `player-systems.md`), the panel's open and
close, a craft, a dropped item and a broken tool (`Program.PlayUi`, `ClientSession.PlayInventorySound`, heard by
nobody else), the ambient skeleton rattle, crow caw, duck quack and boar grunt (from the nearest mob in earshot, mirrors included), the mobs' voices ("Mob voices" in
`entities.md`), the grappling hooks (`GrappleSounds`: the bite, the reel's loop while a rope shortens and its creaks under a
hanging body, from the hook each `PlayerList` entry shows), the loops below, and another
player's blade swoosh, throw, bow shot and cast sound (`RemotePlayer.SoundOf` the swing a `PlayerList` entry just started, played at their
eye by `ClientMirror.SyncRemotePlayers`). Another player's cloud boots air jump (protocol 118): a client sends a cosmetic
`AirJump` intent whenever its body's `AirJumpCount` moves, the server notes `NetPlayerAction.AirJump` only for a player whose
worn gear grants one (`ServerPlayer.AirJumps`) and not flying, and `ClientMirror.SyncRemotePlayers` hands the started action to
`AmbientEffects.AirJumpPoof` at their feet (the poof sound and cloud ring); `RemotePlayer.PlayAction` ignores it, so the pose
the jumper holds goes on. Groups travel by name (`SoundEventCodec`), so a new group needs no protocol bump. The hooks that only
subscribe an event to a sound (chest lids, door swings, the bell's strokes, a fuse being lit and put out, the slime hops, a tumbleweed breaking on what it rams, the quern, the bellows' return) are wired in one place,
`Audio/WorldSoundHooks.Wire`.

**Loops** (`WorldSounds.Hold`, `Audio/HeldLoops`): whatever goes on sounding says so again every tick. The loop eases in,
follows its source and eases out `AudioConfig.LoopHoldSeconds` after the last hold, so a pause, a broken machine or a closed
world needs no stop call. All sources of a group share one voice, as loud as the loudest and placed between them by loudness,
taken from the `SfxVoices` pool, and at a pitch between theirs (`Hold`'s `pitch`); a one-shot never takes a looping voice over. They are never sent, each side holds what it
sees: fires (`BlockFireEffects`, `fire_crackle`), the electric machines (`MachineHums`), a hook's reel, a humming mob, the giant wasps' wings (`WaspBuzz`),
lit campfires and working alembics (`Audio/Ambient/StationLoops`), open lava (`LavaBubbleSystem`, `lava_simmer` at the nearest vent), a rolling scorchback (`FireMobSounds`), a wound
fishing reel (`FishingSounds`) and a codex's quill.

**Sounds read off the state** (`Audio/Ambient/`, ticked by `WorldVoices`, never on a server and never sent): fishing's cast, bite and
reel from the lines every side shows, a status effect gained, ticking and gone from each body's effects and the respawn cue from a dead
player standing up again (`BodyStateSounds`), a scorchback's crash and a firebolt's burst (`FireMobSounds`), a felled tree's fall and breaks (`FellSounds`, "Felling" in
`trees.md`) and the thunder ("Weather" in `rendering.md`).

**World intents.** A client never writes a cell: every world action is a `WorldIntent` the server
replays for the sending player through the singleplayer rules. Each `ServerPlayer` owns a
`PlayerContext` (`OpenGLTest/src/Player/PlayerContext.cs`: eye, aim, view direction, its inventory, its
server creative flag) that every interaction path (`BlockEditor`, `BlockPlacer`, `LeftClickAction`,
`RightClickAction`, `ThrowAction`, `WorldItemUse`) runs through instead of the camera
(singleplayer builds one from its camera, whose raycasts keep the third-person rules). An intent
is refused (and nothing applied) when its sequence id is not above the player's last
(`ServerPlayer.AcceptSeq`); a **dead** player's intent is judged right after that, before every
rule below — only a `Respawn` is accepted, however far its eye drifted, and anything else is
refused (see "Player status"), while a living player's `Respawn` is refused. Otherwise an intent
is refused when the world is not playing, its eye is more than
`NetMaxIntentEyeDriftBlocks` from the player's accepted position (`NetValidation.EyeWithin`: one
state interval of movement plus slack), or, for an edit (break completion, place, use, throw),
the player's `EditLimiter` (`RateLimiter`, `NetEditIntentsPerSecond`/`NetEditIntentBurst`) is
empty. Then, by kind:
- **Break** — `BreakStart` and `BreakComplete` both require the player's own first-person ray from
  the intent's eye along its aim (`World.RaycastFor`, `InteractionReach`, fluids excluded) to hit
  exactly the named cell, loaded and neither air nor fluid. The start records the target, the held
  item (id and tool instance) and the server time in `ServerPlayer.Breaking` (`BreakProgress`); the
  completion breaks only when the held item's hits since then reach the block's hardness the way
  the client counts them (first hit at the start, then one per `Mining.BlockHitGapSeconds`, each dealing
  `Mining.BlockDamage`, summed in float — `BreakProgress.RequiredSeconds`), less
  `NetBreakSlackSeconds` of jitter, never with a tool `Mining.CanMine` refuses, and never after the
  target or the held item changed; a server-creative player breaks at once. Every break counts on from the damage the
  block already took (`priorDamage`, `MinedDamage.Of`): a natural trunk's for good (`ChunkManager.ChopDamage`, saved),
  any other block's for `PlayerConfig.BlockWearSeconds` after the last hit (`ChunkManager.Wear`, `BlockWear`; never
  saved; the server keeps it `NetBlockWearGraceSeconds` longer, so a client never counts on damage the server forgot).
  **Shared breaks** (protocol 174, `ServerSide/SharedBreaks`): each hit the server's clock lands (the start's, then
  `BreakProgress.TakeSwing`'s) is kept on the block, counts toward every other player's break of it
  (`BreakProgress.AddPrior`) and goes to every client but the hitter's as a `BlockDamage` frame (`BlockDamageCodec`: the
  total, what the hit dealt, whether the cell is natural wood; every damaged cell is sent on join too). A client mining
  that very block adds the hit to its own count (`LeftClickAction.TryAddSharedHit`), any other takes the total, and
  `WorldRenderer.RenderWornBlocks` draws the cracks. A break that ends short (released, retargeted, held item
  changed) sends `BreakAbort` (protocol 96) with the damage the client dealt: `BreakProgress.Abort` ends it and
  keeps the claim clamped between the damage it started with and what the hits that fit the server's clock could
  deal (always short of the hardness), which the block keeps and everyone is sent. A wide trunk's row (`ChopRow`, protocol 185) shares every hit: the server
  finds the row at the start, deals each block what the mined one gained, tells of the whole row in one frame, counts it
  toward anyone else mining one of its blocks, and takes the row down on completion (`SharedBreaks.TakeRowDown`).
  `SharedBreakServerTests`. **Block fires on the wire** (protocol 168): the burning cells are no block ids, so they travel as
  their own `BlockFire` frames (`BlockFireCodec`: per change the cell and either a set, with the elapsed and total
  burn seconds and a spark's face, or the reason it ended, `FireEnd` burnt, doused or gone; at most
  `BlockFireCodec.MaxChanges` a frame, a longer list is split). `ServerBroadcasts.BroadcastFires` drains
  `BlockFireManager`'s journal to everyone each tick, `PlayerSessions` sends a joiner the whole set
  (`BlockFireManager.Snapshot`), and `ClientSession` applies both to the client world's own `Fires`
  (`ApplyNet`), which is what its renderer, embers, lights and ash puffs read. The set is global, not per streamed
  chunk: it is capped at `FireConfig.MaxCells`, and a fire in a chunk the client has not loaded simply draws nothing.
  A strike is the existing item-use intent, decided on the server. The client stores the damage for the bite or the cracks and its own count (`ClientMirror.ApplyBlockDamage`;
  a changed block clears its cell). While a break is in progress the server shows the others one
  `Punch` per hit at the held item's pace (`BreakProgress.TakeSwing` in `PlayerSessions.TickPlayers`), capped by
  `NetBreakSwingCapSeconds` and `NetBreakSwingGraceSeconds` so a lost abort cannot swing forever. The break itself is
  `World.BreakBlockFor` (forwarding to `BlockEditor.BreakBlockFor`), i.e. the full
  `BlockEditor.RemoveBlock`: felling (`FellWood`, which now runs on the
  server), multiblock revert, loot through `DropManager.SpawnLoot` (picked up by the nearest player
  with room), a station's hand-back, needs-support pops, toppling and the fluid and leaf-decay
  hooks (the far LOD hears of the change through the raw write's `Chunk.MarkModified`).
- **Place** — the ray must hit the named cell, and the named face must be the ray's own or another
  face of that cell turned toward the eye (`NetValidation.FaceFacesEye`: a third-person aim reports
  the camera ray's face; the far side of a wall never qualifies), unless it is the crouch bridge the
  player's own ray finds (`CrouchBridge.TryTarget` from the intent's eye with the reported sneaking flag:
  exactly the named cell and face, though that ray may look past the cell). `World.TryPlaceSelectedBlockAt`
  then places the player's **selected** block (owned, placeable, one spent unless creative) under
  the placement rules (`Placement`, no live falling cube, fragile blocks on solid ground, and no
  connected player's body in the cell — `BlockPlacer.BodyBlocksPlacement` checks every `ServerPlayer`, the
  server camera is nobody), with the world's own state byte (a placed log `WoodState.Detached`, a
  placed leaf persistent).
- **Use** — `World.TryUseSelected(InteractionReach, context, out outcome, allowPlace: false)`: the
  right-click chain (campfire, quern, kiln, cast mold, then the held item's `OnUse` — bucket, pile,
  firestarter on an explosive block or a kiln; a bare hand presses a multiblock) aimed by the player's ray and spending from its
  inventory, short of the placement fallback. The item-use tail reads the dispatching player
  (`WorldItemUse._activeContext`), and a chance roll goes through `IItemUseWorld.NextUseRoll`
  (`World.UseRoll`, a test seam). A connected client never rolls: `IItemUseWorld.DefersChance` makes its
  firestarter strike claim the attempt (delay, wear or the ember shard spent, the Use intent) and light or prime nothing itself, so a fire or
  primed block appears only when the server's roll lands, through its station snapshot or entity list. The station
  snapshot (`ServerBroadcasts.BroadcastStations`) goes out every entity tick even when the server runs no station,
  so a refused station prediction never lingers on a client. A Use also marks the player's right-click held
  (`PlayerContext.UseHeld`), which a crucible's pour into a mold needs every frame it runs.
- **UseRelease** (protocol 138) — the client's right-click came up after a press that raised a Use
  (`RightClickAction.SetUseHeld`) or held a channel: clears `UseHeld`, so a held pour stops on the server (see "Casting" in
  `recipes-and-metalworks.md`), and stops the player's held channel (`PlayerContext.Channel`), so the others' beam ends at once. Cosmetic otherwise, never rate limited, no answer awaited.
- **Throw** — `World.ThrowFor` launches the selected throwable at the intent's charge from the eye.
- **Attack** — a swing needs the weapon that makes it in hand (`NetAttacks.PatternOf`: a slice a
  slicing blade, a sword swing a sword, a punch anything else), each at most once per its pace
  (`ServerPlayer.TryAttack`, `AttackPacing`: the held item's hit gap, its slice length (`Combat.SliceSeconds`),
  for a heavy blow (`NetAttackKind.SwordHeavy`, refused from a blade without one, protocol 88) the time its blade takes
  to rise and fall, however little it was charged,
  or for a sword swing the length of the swing before it, `PlayerModel.SwordDuration` of the
  player's last attack, less `NetAttackSlackSeconds`); `World.PunchFor`/`SliceFor`/`SwordFor` find
  the targets among the server's mobs from the intent's eye and aim with the `Combat` rules.
  A heavy blow carries the share of a full charge it was let go with (protocol 222), and strikes for the smaller of that
  and what the server's own clock allows (`BladeCharge.ShareAt`: the time since the HeavyCharge that raised this blade,
  less the strike's own, plus `NetAttackSlackSeconds`). A blow whose blade was never seen going up counts as uncharged.
  A whip's lash (`NetAttackKind.WhipLash`, protocol 253) carries its charge the same way, capped by the server's own clock
  (`WhipClock`), and is refused unless that clock saw the whip raised and let go after its wind-up; a hold is good for one.
- **HeavyCharge** (protocol 104) — starts (slot 0) or ends (slot 1) the server's clock of the charge
  (`ServerPlayer.BladeCharge`; any attack that lands ends it too), and is what the others see: a client raising a blade for a heavy blow (`BladeAttack.RaiseHeavyCharge`,
  slot 0) is shown to the others as `NetPlayerAction.HeavyCharge` (refused unless the held item has a heavy blow), and
  one lowering it unstruck (slot 1) as `HeavyChargeLowered`; `RemotePlayer` holds the blade overhead
  (`PlayerModel.StartSwordCharge`) until the `SwordHeavy` action brings it down or any other action lowers it.
  A whip uses the same three slots: 0 raises it (`NetPlayerAction.WhipRaise`), 1 lowers it, and 2 (whips only, protocol 252)
  lets its lash go, which stops the server's clock and shows as `WhipLash`; one let go too early is refused and shown lowered.
  Where a lash ends, how it moves and what it sounds like is worked out by every client from the player's aim (`WhipLashes`).
- **Cast** — `World.CastFor` (the `Magic/SpellCaster` seam, rules in `CastRules`) with the player's
  own `ServerPlayer.Casting` pacing: a spell staff in hand (`HeldStaff`), the intent's slot equal to
  the staff's selected one and bound, its parts resolving to a valid recipe with a finite cost, the
  cooldown (`SpellConfig.CastCooldownSeconds` less `NetCastSlackSeconds`) run out, and the mana billed
  last (`PlayerContext.Health.Mana.TrySpend`, free in creative), so every refusal spends nothing. A
  spend or a refusal for mana sets `StatusDirty`, so the pool reaches the client in the same `Pump`.
  An accepted cast fires `World.SpellEffect`, by default `SpellEffects.Cast`, which launches the bolt
  or applies the self cast on the server (bolts are not in `EntityList`, so other clients see only their
  consequences, while the caster's own client flies a cosmetic preview) and is rebroadcast as
  `NetPlayerAction.Cast` (8, no protocol bump: the player-list action byte is read unchecked, so an older
  client just shows no gesture). A client runs the same seam to predict only: it
  checks and paces, never spends and never fires the effect, then raises the intent.
- **Hammer** — `IntentReplay.HammerFor` -> `World.WorkStationHitFor`: the work station's tool (its `workstation.tool`
  tag: a hammer on an anvil, a knife on a fleshing beam or leather table) in hand, the player's own ray landing on the
  station's cell, and the station's own hit gap run down (the tool's pace less `BloomeryConfig.HammerSlackSeconds`); the
  station manager counts the hit and, on the last, drops the result and byproduct (or keeps a result that waits for its
  collect item).
- **SideConfig** — `IntentReplay.SideConfigFor` -> `SideConfigInteraction.Apply`: what opens the screen in hand (`MayConfigure`: a wrench, or nothing at an assembler) and the cell within
  reach of the intent's eye (the panel freezes the look, so the aim is not judged); the role goes into the pipe's or
  machine's `SideRoles` (on the station snapshot), a pipe's connection is a state write through the edit hooks.
- **The machine screen's watch** (protocol 280) — a client that opens a machine's screen sends `MachineWatch` with the cell,
  and without one when it closes; `MachineSessions` looks at each watched machine every `MachineConfig.ReportSeconds` and
  sends its `MachineReport` (`MachineReportCodec`: why it waits, what the chests at its sides hold) when that changed, as long
  as the player is in reach with what opens the screen in hand. Roles, picks, held stacks, progress and speeds are on the
  station snapshot already.
- **SelectMetal** — `IntentReplay` -> `SmelteryInteractions.Select` -> `KilnManager.Select`: an empty hand, the
  player's own ray landing on the smeltery cell, and a metal molten in it; the pick rides the station broadcast. A
  faucet's pour on and off rides `Use` (`SmelteryInteractions.TryFaucet` in the right-click chain).
- **Forge** — `IntentReplay.ForgeFor` -> `SmithingStations.Select`: the station's tool in hand, the player's own ray
  landing on the station's cell, and the recipe offered for the input stacked there (`WorkStationManager.Offered`: that
  input, no more than the stack holds); the pick rides the station broadcast. The client predicted the same call on its
  mirror. Stacking on a work station, taking back, collecting a waiting result with its item and every barrel
  and drying rack click are plain `Use` intents (the right-click chain);
  `ServerPlayer.Aim` copies the player's reported sneaking flag into `PlayerContext.RemoteSneaking`, so a crouched
  right-click takes a station's inputs back out on the server too (`StationTakeOut`).
- **Waystone** — `WaystoneSessions.TripFor`: standing at the waystone the player last activated, no trip already waiting,
  then `WaystoneTeleport.TryPay` (discovered, not lost, mana over half unless creative or flying, drained); the player is
  held over the destination until it loads and then landed with a `PlayerCorrection` (see "Waystones on a server").
- **MapTeleport** (protocol 201) — `IntentReplay.MapTeleportFor`: a creative player's right-click on its [M] map, the column
  as a cell. Refused out of creative (an operator's too, who has `/tp`); otherwise the command's own teleport
  (`ServerCommandPlayer.TryTeleport`, a `PlayerCorrection`) at the height the server has the player at
  (`MapTeleport.FeetOver`), a sealed burial chamber's refusal told as a toast. Rate-limited, edits no cell.
- **OrbTable** (protocol 207) — `OrbTableInteraction.Apply`: one press on an orb table's screen (`OrbTableMove`: pick a gas,
  infuse or stop, put or take orbs) at the named cell, refused when that is no orb table or out of the player's reach. Orbs
  come from and go to the player's own server inventory (answered with its snapshot; what does not fit drops), the table
  reaches every client on the station snapshot. Rate-limited, edits no cell.
- **TakeStationTool** (protocol 238) — `StationUpgradeInteraction.TryTake`: a click on a tool in a crafting station's window,
  by the cell of either half and the upgrade's row. Refused out of reach, with no room for it in the player's server
  inventory, or once the tool is gone, so of two players clicking it one gets it. Not predicted; the cells go out as any
  edit and the tool comes with the inventory snapshot. Rate-limited.

Every intent is answered, in order: an intent that can edit cells gets a `BlockCorrection` with
the authoritative state of the 3x3x3 cells around its named cell (within edit reach), so whatever
the client predicted there snaps to the server's truth whether it was accepted or not; an intent
whose prediction can change the inventory (place, use, throw), and any refused one, gets that
player's `InventoryState`; then its `IntentResult`. Consequences beyond the corrected cells (a
felled crown, a blast, a flow) reach everyone through the journal. A raw `BlockEdit` from an old
client is read, logged and refused, answered with the named cell's state when it is in reach. A
`PlayerState` whose creative or flight request the server does not grant is answered once per
request with a `PlayerStatus` (`ServerPlayer.ShouldReportModes`), and the client takes those modes
(`Camera.SetModes`). The server also broadcasts every station block entity it runs as a
`StationState` on the entity cadence, to each client only when it is due one (`ServerSide/StationFeed`: the snapshot
changed, at most `NetStationBytesPerSecond` of them; an intent of its own was answered; or `NetStationRefreshSeconds`
passed) and only while its connection keeps up, since the snapshot holds every station of the world. It **journals every raw cell
write** (the server world's own `ChunkManager.CellWrites` hook, shared by every chunk it makes as `Chunk.WriteHook`, -> `ServerBroadcasts.OnCellWritten`, set in `Start`, cleared in `Stop`; per world, so a client world in the same process is never journaled) and broadcasts the coalesced
batch as `BlockChanges` each `Pump`, to each client only for the chunks it was sent (`ServerSide/HeldChunks`; a chunk it
still waits for arrives with them, and a world just loading settles tens of thousands of cells), so its own simulation — explosions, fluid flow, leaf decay,
felling, tree growth — reaches clients too. It broadcasts the live mobs, drops, primed blocks, lit sticks and
falling blocks every `NetEntitySyncSeconds` (`EntityList`, with stable ids by object identity). Client input is
validated by `NetValidation`: a `PlayerState` farther than `NetMaxMoveBlocksPerSecond` allows is
clamped, the authoritative position moving toward it by exactly the allowed distance (so a burst
of fast states converges at the cap instead of freezing at a stale point that would get every later
state rejected too); the cap is 130 b/s, the sprint-flight diagonal (`BaseSpeed *
FlyBoostMultiplier` = 80 b/s on each of the horizontal and vertical axes, ~113 b/s together) plus
slack. On top of that clamp the movement rubberband rejects an illegal move (below). The severed
player is removed on disconnect (its context marked absent, so a pour bound to it pauses).

**Streaming around every player.** Chunks load around **every** connected player, not around the
server camera: `World.Focus` (`Chunks/Streaming/StreamingFocus.cs`) publishes an immutable array of focus
chunks — every `ServerPlayer`'s chunk on a server with players online (players sharing a chunk
count once), the camera otherwise (singleplayer, a client, and a server while nobody is online) —
swapped with `Volatile.Write` only when a focus changes chunk or the set changes, so a still frame
allocates nothing. `World.UpdateFocus` refreshes it right before each `ChunkManager.Update(foci)`
(and once in the World constructor, before the generation workers start). `ChunkManager` unloads a
chunk only outside **all** foci's radii (`StreamingFocus.WithinRadius`), orders and drops mesh
uploads and dirty rebuilds by the distance to the nearest focus (`MinDistanceSquared`), and keys
its unload gate on the focus array's reference (plus the 120-frame fallback); an empty focus list
unloads, applies and builds nothing. `ChunkManager.Update(Camera)` stays as a thin overload over
its own single-focus `StreamingFocus` for the tests. `ChunkGenerationWorker` keeps one
`ChunkScanFrontier` per focus index (an array grown by compare-and-swap, since every worker
thread calls it) and round-robins the scans over the foci. `GameServer` no longer moves the
camera (`World.SetServerFocus` remains, for tests): the camera stays at the world spawn, is the
focus only while nobody is online and remains the join spawn. Two far-apart players therefore
cost roughly two load spheres of generation, meshing and memory, sharing the same per-frame
budgets (`MaxDirtyScanPerFrame`, `MaxMeshUploadsPerFrame`), which are not retuned for it. The far LOD stays
camera-bound: the server builds far regions per client request.

**Player status** is server-owned. Each `ServerPlayer` owns a `PlayerHealth` (`Status`, with
`Health`/`IsDead`), a `FallTracker` (`FallTracker.cs`, the GL-free peak/grounded chain lifted out
of singleplayer's `LocalPlayer.UpdateHealth`, which still uses it with `DefaultMaxStepBlocks`), a
`RespawnEye` and a mob-hit sink. The server never simulates a player's body; it probes its own
loaded chunks around the reported position (`Player/PlayerBodyProbe.cs`: `IsKnown` — the feet
cell's chunk and the one `NetGroundProbeBlocks` below are loaded —, `Grounded` — the body lowered
by `NetGroundProbeBlocks` collides, through the static `BodyCollision.BodyCollides` the client's
own collision now delegates to —, `InWater`, mirroring `UpdateWaterState`'s swim test, and
`InLava`, the one lava rule `UpdateWaterState` also calls; its cell test, `BurningFluid.AnyInBox`, is the mobs' too). The fall tracker is fed once per
**accepted** `PlayerState` (`ServerPlayer.ObserveAcceptedState`), with the state gap's allowed
distance (`NetValidation.AllowedDistance(gap, NetMaxMoveBlocksPerSecond)`) as its teleport bound —
exactly what the accepted position already obeys, so only the server's own teleports (join,
respawn, a correction: `Teleport`/`ResetFall`) reset it and lag errs toward no damage, never extra
damage; a body over unloaded chunks is not judged. Lava and the damage flash tick once per `Pump`
(`ServerPlayer.TickStatus` from `PlayerSessions.TickPlayers`), creative or flying being immune as in
singleplayer. Mob hits land through `IMobTarget.TakeHit` (below), which bills the player's own
pool and queues the knockback. Whatever changed the status marks `StatusDirty`, and `TickPlayers`
then sends that player a `PlayerStatus` (modes, health, dead, the queued knockback, handed
over and cleared by `TakePendingKnockback`, the air, the mana, the effect mask and the cave biome at the eye,
`ServerPlayer.EyeCaveBiome`, which marks the status dirty only when it changes; see "Cave biome atmosphere"; a dead
player's status ends with its death line, `ClientSession.DeathLine`, which its death screen shows);
one more goes out at join, so a returning player's
health (or death) is mirrored at once. The status is saved with the player (health and respawn
eye in `players/<slug>.json`). A **dead** player stays where it died: its states still record
look, flags and modes but never move it, and every intent but `Respawn` is refused. The client
mirrors all of it: `ClientMirror.ApplyNetworkHealth` (client mode only; lower health is taken as damage
with the flash and a singleplayer-sized shake, higher is restored outright), `UpdateClient`
fading the flash, `Camera.AddKnockback` for the shove (the client's own physics applies it) and
`SetModes`; a client never bills itself damage. Once the status has read dead for
`RespawnPrompt.DelaySeconds` the client's **death screen** comes up (`ClientSession`'s
`RespawnPrompt`, the GL-free rule behind the screen: YOU DIED and a RESPAWN button, Enter works
too), and only when the player chooses RESPAWN does the client send a `Respawn` intent
(`ClientSession.RequestRespawn` -> `SendRespawn`, from its eye and aim), re-sent every
`NetRespawnRetrySeconds` while the status still reads dead; the server judges it before the
eye-drift and rate rules, so a corpse that kept falling on the client can always come back, brings
the player back at full health at its `RespawnEye` (else the join spawn, `ServerPlayer.Respawn`),
snaps the client there with a `PlayerCorrection` and sends the fresh status. Nothing server-side
changed: a dead player simply waits for the intent. Singleplayer works the same way
(`LocalPlayer.RespawnPrompt`: the death plays, then the player stays down until they respawn).

**The movement rubberband.** Every accepted-for-position `PlayerState` goes through
`MovementRules.Judge` (`Networking/ServerSide/MovementRules.cs`, GL-free, verdict `MoveVerdict` Accepted /
Clamped / Rejected, per-player memory in `ServerPlayer.Movement`, a `MovementState`): first the
converging speed clamp above (`Clamped`, never a correction), then, on the bounded point and only
without the flight flag and over loaded chunks (`PlayerBodyProbe.IsKnown`; unknown means accept):
a body its status effects slow (`StatusEffectSet.MoveFactor` below 1) is held to its slowed pace
(`MovementRules.SlowedWithinBudget`: a leaky bucket in `MovementState.SlowedBudgetBlocks`, refilled at
`SlowedPace`, a sprint times the gear's, the effect's and, in quicksand or deep mud, the mire's factors plus `NetSlowedSlackBlocksPerSecond` and, in water, a
current's push, and saving up to `NetSlowedBurstBlocks` for a dodge, widened by `NetKnockbackBurstSeconds` of every
queued knockback, `MovementState.GrantShove`), a move past it `Clamped` horizontally to what is left;
a body that would collide with a solid cell while the previous position did not is rejected (a
player already inside a solid may move, so it can leave), and, when the state gap is at most
`NetMaxJudgedStateGapSeconds`, a climb faster than `NetMaxRiseBlocksPerSecond * gap +
NetRiseSlackBlocks` is rejected, and so is a hover: airborne, not in water and not sinking for
longer than `NetHoverGraceSeconds` in total, and so is a climb past one airtime's rise budget
(`MovementRules.AirRiseBudget`: one jump's apex per jump the player has, the ground jump plus `ServerPlayer.AirJumps` from the
cloud boots, scaled by `MovementState.JumpApexScale` for a light step or spring boots, plus `NetAirRiseSlackBlocks`), summed in `MovementState` over the upward steps since the body was last grounded,
in water or on something it climbs (`PlayerBodyProbe.OnClimbable`, the client's own rule: a vine, a rope, a chain; hanging
still there is no hover either); the sum is kept on a rejection, so every further rise of that airtime is refused until a landing. Three exemptions:
a descent turning into a rise with ground within reach below the low state (`PlayerBodyProbe.GroundedWithin`, a bunny hop
whose landing fell between two states) starts a fresh airtime; an airtime begun off a bounce block
(`PlayerBodyProbe.BounceWithin`) may climb a bounce's apex more; and a mob hit or blast lift (`ServerPlayer.TakeHit` ->
`MovementState.GrantLift`) widens the budget by its own climb for `NetLiftCreditSeconds`. A correction keeps the sum (being
corrected never refills it), a teleport resets it (`MovementState.Reset`). The rules only judge states a client sends, so a client
that stops reporting (it froze or stalled) no longer holds its body up: once no state has come for `NetStaleStateFallSeconds`,
`PlayerSessions.TickPlayers` drops a living, non-flying body that is not grounded, in water, on a vine or on a platform mob under the
client's own gravity (`StaleStateGravity`, through `BodyCollision.MoveOnAxis`, its speed in `ServerPlayer.StaleFallSpeed`),
tracks the fall like a reported one (`ObserveAcceptedState`: the landing hurts) and corrects the client where it lands. The
client itself never pauses while connected: Escape's menu leaves the world running behind it (`GameplayInput.SimulationFrozen`
is singleplayer only) with the keyboard and mouse taken from the body. The numbers are generous on purpose — a jump, a sprint
jump, a sprint auto-step of a whole block inside one state, swimming up and out of water, a mob's
knockback lift, a fall and standing idle never trip them; a body a platform mob may be holding
(`MobPlatforms.Supports`, a sky jellyfish's bell, see "Sky jellyfish" in `entities.md`) counts as standing, so riding
one up is no hover and spends no rise budget, and landing on one is cushioned (`MovementRulesTests` asserts the
relations against `PlayerPhysics`' own constants, and that a wearer's one air hop is taken and a second rejected, a bunny hop,
a queued lift and a slime-block bounce are legal;
`GameServerTests.AWearersDoubleJumpIsNeverCorrectedButASecondAirHopIs` over loopback, with immediate and delayed delivery).
The loopback jump fixture advances the world and server clock once per analytic trajectory sample; extra transport pumps
use zero elapsed time and assert that the processed state gap equals the sample interval. Advancing the clock again while
waiting for a reader thread stretches a legal rising path into a hover and makes the test scheduling-dependent.
Accepted gaps of the air budget: a
non-wearer may hop once after walking off a ledge (the budget is height-based), a hop within one sample step of the ground counts
as a landing, an air jump sent before the server applied the equip intent is corrected once. A rejection keeps the player where it stood,
resets its fall tracking and sends a numbered `PlayerCorrection(seq, eye, yaw)` (yaw NaN: the look stays; protocol 199)
(`ServerPlayer.IssueCorrection`); the client snaps there (`Camera.TestTeleport`, motion reset),
echoes the number in every following `PlayerState`, and the server ignores state positions until
one acks the newest correction (`AcceptsStatePosition`), so the states the client sent before it
snapped can never trip a second correction. A respawn uses the same correction.

**Jungle shrines (version 268).** The station snapshot carries the boxes of the opened jungle shrines after the Lost Gardens'
(`JungleShrineManager.WriteNet`, `OpenedSites`), so a client knows their blocks as mineable; the bowls, the bolt and the doors are ordinary cells.

**Desert pyramids and wider effect masks (version 157).** Every status-effect mask on the wire (`PlayerStatus`, the
`PlayerList` entries, the `EntityList` mob entries; `ReadEffectMask`) is two bytes now, for up to 16 kinds (the
pharaoh's curse is the ninth). `NetEntityKind.Mummy` (81) and `Pharaoh` (82) carry their state in the item field
(`Mummy.PackNet`: its entrance and whether it sinks; `Pharaoh.PackNet`: the players its pool is scaled for and, since protocol 199, whether its eyes are lit), and the attack
count names the pharaoh's clip (`PharaohMove`), so a mirror rises, sinks, stands and cracks its mask with the server.
`NetEntityKind.TrainingDummy` (84, protocol 186) carries the number on its sign, its total damage and its newest push (see
"Training dummy" in `entities.md`); placing and taking one back are ordinary `Use` intents.
The station snapshot ends with the conquered pyramids (`PyramidManager.WriteNet`: a count, then each pyramid's box,
`ConqueredBox`), so a client, which has no seed to find a pyramid, treats every site-locked block outside a mirrored box as
locked and every one inside as mineable, late joiners included (see "Desert pyramids" in `layers-and-structures.md`;
`GameServerTests.AConqueredPyramidOpensForEveryClientIncludingOneThatJoinsLater`, `PyramidManagerTests`,
`NetworkEntitySyncTests`). After them come the Lost Gardens (`GardenManager.WriteNet`, protocol 189): every garden players
came near, as its landmass cell and set, middle, ground row, facing, hash, whether it is conquered and, since protocol 193,
its progress (three 64-bit masks: finished rooms, taken keys, open gates; a bit its layout lacks is refused). A client builds the
same `GardenSite` from those and predicts the lock and the placing rule with it (see "Lost Gardens" in
`layers-and-structures.md`; `GameServerTests.AConqueredGardenOpensForEveryClientIncludingOneThatJoinsLater`). The
server decides either way, so a click before the first snapshot of a garden is refused there.

**The fight for a burial chamber (version 199).** Decided on the server (`PharaohFight`): the shots go to its fighters as any
scene's, those brought in get a `PlayerCorrection` that also turns them, and the slab is ordinary cell changes, from which
each client plays its slide (`ChamberSealEffects`). `PharaohFightServerTests`.

**The pharaoh's fight (version 234).** Run on the server alone (`PharaohCombat`). Each live mark follows its pharaoh as a
`PharaohMark` entry (95) sharing its id (`NetPharaohMark`), `Pharaoh.PackNet` gained the bit of its ward, and the cursed orbs are
missiles like any mob's (item `cursed_orb`). From the marks and the clip the client draws the decals, poses the obelisks,
scarabs, disc, hook and thrown khopesh, and plays the sand, light, shakes and sounds; between snapshots a mark runs on by
itself. The entries of every boss's marks share one layout (`NetBossMark`) and one way into the mirror
(`ClientMirror.ApplyBossMarks`, `MarkLedger.Mirror`): one that leaves the list with its time up was struck, one that leaves
early was called off. `NetPharaohMarkTests`, `PharaohFightServerTests.ItsFightReachesTheClient...`.

**Lost Garden gates (version 193) and scenes (version 198).** `GardenShow` (114, `GardenNetCodec`: the garden's key, a kind, the doorway's or
space's index, the player who took a key) goes at once to every player within `GardenPlayConfig.ShowRadiusBlocks`
(`ServerSide/GardenSessions`), so all see a gate move at the same moment and before its cells go; a player who comes later
sees the open doorway. `Scene` (115, `SceneNetCodec`: the camera's shots, none for the end) goes to the one player who is taken
to a scene, whatever part of the game plays it, or let go (`ServerSide/SceneSessions`). While `ServerPlayer.InScene` the server refuses every intent but a letting go and `SceneSkip` (38), which it refuses from
anybody else. `GardenGateServerTests`, `GardenNetCodecTests`, `SceneNetCodecTests`.

**Blocks players placed in a locked site (version 202).** A site's lock does not hold what a player placed
(`ChunkManager.IsUnbreakableAt`), so a client has to know which site-locked blocks those are: every `NetCellChange` ends
with that (bit 0 of its marks byte, `ChunkManager.IsPlacedSiteLocked`) and a streamed chunk lists them. `ClientMirror.ApplyNetworkBlockChanges`
and `ChunkManager.ApplyStreamedChunk` keep them in the client's own `PlayerPlacedIndex`. Other player-placed cells are not
sent. `PlacedSiteBlockServerTests`, `ChunkNetworkCaptureTests`.

**Blocks that were broken (version 232).** Bit 1 of a `NetCellChange`'s marks (`Broken`) says the block that stood there was
broken, by a player or a blast, rather than eaten by a fire, a fluid or the world. The server's `BlockCrumbles` shows nothing and only notes the
cells; `ServerBroadcasts.DrainCellJournal` takes the notes as it resolves the journal. Before writing a batch, `ClientMirror`
has `BlockCrumbles.ShowBroken` break those blocks from the geometry they still have, away from the nearest player in reach, or as a blast when there
are many. A cell the client broke itself is already clear and shows nothing twice. `NetCellChangeCodecTests`,
`GameServerTests.ABreakReachesEveryClientMarkedAsOneAndAPlainEditDoesNot`.

**Building sites (version 278).** `PlaceSite(eye, dir, cell, normal, builds)` sets a site down: the server takes only a block a site
recipe makes, a face the player sees within reach, and its own placement plan. Filling is a plain `Use`, so two players' clicks are
served one after the other from what each really carries. The sites (recipe, counts, batteries) ride last in the station snapshot
(`BuildingSiteManager.WriteNet`); the ghost is the player's own and never sent. `GameServerTests.TwoPlayersFillOneBuildingSite...`.

**Drying racks (version 253).** Each piece on a rack in the station snapshot carries its item, its seconds and the salt rubbed into it
(`DryingRackManager.WriteNet`), so every client shows the same load, crumbs and readout; the timers of cheeses aging in the world
(version 233) are gone from the works. Since version 277 a work station has no finished result waiting on it. A click on a rack is a plain `Use`. A knife's left-click on a cheese is a `Hammer` intent,
which the server runs as the block's `stageWork`. `DryingRackServerTests`, `CheeseServerTests`.

**Spinning wheels and looms (version 244).** They ride the querns' rows of the station snapshot, which carry the station's kind,
how many of its input it holds and the turns done on them. A client turns them on between snapshots as it does a quern and counts
the turn itself (`QuernManager.Animate`), so the cloth never waits for the server's word (`QuernManager.ReadNet` lines the count
up with the angle it keeps).

**The wire machines (version 235).** A spring coiler and a cutter ride the machines' rows of the station snapshot like a
sawmill (what they hold, progress, pick, side roles), and a pick is an index into the kind's recipe list, which the assembler's
wire recipes lengthened.
`GameServerTests.ARemotePlayerFeedsAWireMachineAndEveryClientSeesItWork`.

**The tools on a workbench (version 238).** The works in the station snapshot end with the tools lying on the crafting stations
(`StationToolManager.WriteNet`), after the tap holes. The server's craft wears the tool and takes a broken one off the bench; the
crafting client wears its mirror the same way and leaves the cell and the sound to the server.
`GameServerTests.AClientsCraftWearsTheBenchsToolAndOnlyOneOfTwoClientsTakesItOff`.

**The coke ovens (version 237).** The works in the station snapshot end with the coke ovens (`CokeOvenSnapshots.Write`: load, fuel,
fire, progress, products and creosote), after the drying racks, and each kiln's record carries the ml in its tank after its fuel
seconds (a boiler's creosote). A client runs no batch; its bars and label read the mirror.
`GameServerTests.ARemotePlayerBuildsLoadsLightsAndEmptiesACokeOvenAndEveryClientSeesIt`.

**The battle tower's last scene (version 200).** Each tower in `StationState` carries the clock of its end (a float in
`TowerSceneConfig.ClockStepSeconds` steps, negative for none), so a client that joins in the middle shows the beam, the dissolving
film and the trembling tower where they are; the dome's cells go through the block journal, the shots through `Scene`. `TowerSceneServerTests`,
`TowerDomeFallTests` (see "The forcefield's end" in `tower-and-bosses.md`).

The traps' darts and the curse bolts reach clients like every projectile.

**Called swarms (version 251).** `NetMessage.Swarms` (124, `SwarmsCodec`) is the whole list of locust and scarab swarms within
`SwarmConfig.NetRangeBlocks` of a player, every `NetGapSeconds` while there are any and once more, empty, when the last is gone:
per swarm its id, kind, phase, insect count, position, velocity and its prey's half sizes. A client runs each on along its
velocity (`SwarmBoard.Mirror`/`Advance`) and makes up the single insects and their buzz itself, so no insect is ever sent.
The server alone hunts and bites (see "Called swarms" in `player-systems.md`).

**The Lost Garden's room mobs (version 190).** `NetEntityKind.WokenStatue` (85), `Thornling` (86), `SpitterBloom` (87),
`MossBoar` (88) and `DriftSpore` (89) are mob entries whose item field is `GardenMob.PackNet`: the top bit says the mob hides
as a statue or a bush, the rest is its kind's pose (a bloom's face, shut petals and head pitch; a boar's stance). A client
places one hidden or on its face from the first entry (`ClientMirror.SpawnGardenMirror`) and rebuilds a bloom whose face
changed. Their seeds and bolts go out like every projectile, and their chips, shakes and sounds are played from the clips
each side runs (`GardenMobServerTests`).

**The Magma Elemental's fight (version 150).** Its `EntityList` entry carries its fight state in the item field
(`MagmaElemental.PackNet`: phase, spent, shielded, dormant) and its attack count names one of seventeen clips; each live
ground mark follows it as a `MagmaMark` entry sharing its id (`NetMagmaMark`: origin, bearing, size, the time left and
the whole run). `ClientMirror.ApplyBossMarks` hands each mirror exactly the marks its snapshot lists, so the telegraphs,
the wake and the bursts a client sees are the server's (see "Volcano dungeon mobs" in `realm-mobs.md`).

**The forest ent (version 208, its fight since 271).** A `ForestEnt` entry is a garden boss's: the same item field (its one stance bit: raging),
attack count and `GardenMark` entries. Asleep it is sent too, as the tree it is; one that leaves the list asleep vanishes at once
on a client instead of dying (set aside), so one slain asleep stays listed, awake, for `SlainAsleepSeconds` before it dies.

**The garden bosses' fights (version 191).** An `OldBloom` or `AntleredOne` entry carries its state in the item field
(`GardenBoss.PackNet`: the players its pool is scaled to, asleep, then its stance: petals open, getting over a dead heart
(version 203), a bit per covering leaf that flips with every blow it shrugs off (version 208); stuck, charging, raging and a
counter of blows on its back) and its attack count names its clip. The Old Bloom never moves, so its velocity field carries
its three hearts' health (`GardenBoss.NetVector`). Each live ground mark follows as a `GardenMark` entry sharing the boss's
id (`NetGardenMark`); `ClientMirror.ApplyBossMarks` hands each mirror exactly the listed ones, from which it draws the
decals, poses the roots, boulders and vines (a mark an arm), flies the Antlered One's leap (version 208: the arc of its
landing's mark and the entry's velocity, not the snapshot glide), raises the floor along a wave (since version 223 over
its mark's sector, from its inner radius on: the kick's) and plays the bursts
(`GameServerTests.AGardenBosssFightReachesTheClientWhoseMirrorShowsTheSameStateClipAndMarks`). Its death needs nothing: the
entry leaves the list at the killing blow, and the mirror plays the clip and the whole scene after it ("Their ends" in
`realm-mobs.md`); who joins later never hears of the body.

**Machine strokes (version 148).** The station snapshot's machine block (`MachineManager.WriteNet`/`ReadNet`) carries,
after the picked recipes, the stroke clock of every bellows, trip hammer and assembler (a count, then a cell and a
float each), so a client's `MachineMotion` shows the same stroke as the server and the hammer's head lands with the
hit; between snapshots `MachineManager.UpdateMirror` runs the clocks on at the mirrored cell speed
(`World.UpdateClient`). Everything else a moving part needs is already mirrored: the network angles and speeds, the
cells' states, what each machine holds and its progress
(`GameServerTests.ATurningBellowsStrokeReachesEveryClientSoItsBagMovesWithTheServers`).

**Garden statues (version 194).** `NetMessage.GardenStatues` (118, `StatueNetCodec`) holds every Lost Garden statue that differs
from how it was carved: its lower cell, held item, sealed flag, head yaw and pitch, seconds until it breaks. It goes to a
client at join and whenever `GardenStatues.Version` moved (`StatueSessions`, `ServerPlayer.StatuesSent`), whole, since they
are few; the client (`GardenStatues.Replace`) puts every other statue back as carved, turns the heads and trembles along by
itself, and keeps what names a garden it has not heard of until the station snapshot brings it. Where statues stand is never
sent (the site tells). Giving and taking are the `Use` intent, not predicted; a break is an ordinary journaled cell, from which
`ClientMirror` starts the show. Tests: `GardenStatuesTests`.

**Gliding (version 192).** `PlayerState` ends with one byte, whether the client's glider is open, sent at once whenever that changes, so the server knows it before any click made after. `PlayerSessions` judges it once the state's move is (`GlideClaim.Judge`), before the fall is observed: it needs a glider or parachute worn by a living body on foot, not flying (`ServerPlayer.WornGlider`) and out of water, health no lower than at the report before (a blow folds it, whatever the client says), half of `GlideConfig.ReopenSeconds` since the last fold, never over the lowest point of its glide so far (`ServerRiseSlackBlocks` of jitter) and a drop the glider allows: its steepest sink with a little slack plus one catch of a fall (`ServerCatchBlocks`), so a modified client that falls and calls it a glide runs out of its claim and pays for the landing. A refused report is answered with `GlideRefused` (113, no payload). While accepted it holds the fall (`ObserveAcceptedState`), counts as `ServerPlayer.HandsTaken` (which `IntentReplay` refuses the hand intents by, with the ledge) and a client gone silent sinks no faster than its glider (`ApplyStaleGravity`). The move itself passes the ordinary rubberband: it always goes down, so it is no hover. Each `PlayerList` entry carries, right after the hook's look, the item id of the hook thrown and of the glider held open (0 for none), which `RemotePlayer.SetGrapple`/`SetGlider` turn into the models and the pose; the bank and speed, or a parachute's lean, are derived from the mirrored look and motion.

**Ledge holds (version 145).** `PlayerState` ends with the ledge byte (`LedgeClimb.ToWire`: 0 for none, else 1 plus the held wall's axis, a quarter turn each, times 63 plus the climb's progress in 62 steps), sent at once whenever the hold starts or ends (`ClientSession`), so the server knows it before any intent sent after the grab. The server takes the report as a claim only from a glove wearer who is not flying (`ServerPlayer.LedgeReport`, `LedgeClaimed`: the worn gear grants `ledge_climb`). `MovementRules.Judge(..., ledge:)` counts a claimed body as supported where the cells really make a ledge at its eye (`LedgeRules.HoldsBody`: on one of the four sides, a top edge with the hands' room above it lies within `NetContactSlack` of the body face, between the feet and the eye), so an honest hang is no hover and an honest climb spends no rise budget; a hold is no ground to jump from, though: a body supported only by the claim leaves it with a ground jump's apex already spent (`AirRiseBlocks`), so a modified client cannot chain unclimbable ledges up a wall a fresh jump at a time; once the feet are over the top the ordinary ground probe holds the body. A claim without the gloves, in the open, against a wall with no edge near the head, or rising past the top is judged like any other body. `StaleStateGravity` leaves a body that `HoldsLedge` where it is (a frozen client hangs on), and `ObserveAcceptedState` ends the fall only at a hang (`LedgeRules.HangsBody`: the top no further under the eye than a catch puts it), never for a body standing beside a step. While claimed, `IntentReplay` refuses the world intents that need a hand (`NeedsAHand`: break, place, use and its charge, throw, attack, cast, hammer, stump hit, reap, fish cast and reel, a charged shoot, a raised heavy blow), so a click sent before the grab or after the climb, when the byte is 0, is judged normally. `PlayerList` ends every entry with the claimed byte (0 when the claim does not stand); `RemotePlayer` poses the hang and climb from it, facing the wall it names (never guessed from the look) and `ClientMirror` plays the grip sound once when a hold starts in view (`TakeLedgeCatch`). `LedgeMovementRulesTests`, `GameServerTests.AGlovedClimberHangsAndClimbsUncorrectedAndTheWatcherSeesTheClimb`.

**Field Guide (protocol 214).** The inventory snapshot carries the creatures its player hit (`InventoryData.Creatures`, entity
file names) beside the known ids, noted on the server by `PlayerHealth.NoteStruck` and, for a book scan, by `ScanDiscovery`
(which the client predicts; a refused scan sends the inventory back with the study, so the page shuts again); the client's pages and its "New ..." line
read its mirror. The structure a book outlines in the world (`World.Ghost`) is never sent.
**Ages (protocol 281).** The inventory snapshot carries the age its player has reached (`InventoryData.Age`), raised only on the server; a
forge changes nothing else in the inventory, so `Inventory.AgeReached` marks it for sending. The client's look and its line on the screen
follow the mirror.
**Groups (protocol 99).** Players form groups on a server (`ServerSide/PlayerGroups`, saved as the world folder's
`groups.json` by `ServerSide/GroupSessions`): anyone may create one, which gets a 6-character invite code
(`PlayerGroups.CodeAlphabet`, no look-alike characters), and anyone who knows the code joins it; a player is in at most
one group, keyed by the slug of their name like their save file, and a group ends with its last member. The client sends
a `GroupAction` (`GroupNetCodec`: create, join with a code, leave) and the server answers that player with a
`GroupState` (code, members with who is online, a `GroupNotice`), sent too on join and to every member whenever the
members or who of them is online changed. A group shares **quest progress** and **map waypoints** (the marked battle
towers and the discovered dungeons), and its members ride each other's **tamed mounts** (see "Taming and mounts" in
`entities.md`; the bond in the `EntityList` ends with the owner's name since version 184); waystone discoveries and the waystone pins stay each player's own. `GroupSessions.Tick` runs
`PlayerGroups.Sync` before the changed quests and inventories go out: every counted quest event (craft, break, place,
build, kill) of a member also advances the other members online (`QuestLog.SetPartners`), so counts add up; whenever a
member changed or who is online changed, every member's progress merges into the group's share and back
(`QuestLog.MergeFrom`: completions and the higher count, never lowering), which also hands an offline member the
group's progress when they return; and every member's tower, volcano, pyramid and garden marks join the group's, kind by kind, and go
back to each member (`SyncPlaces`; a fallen king's tower leaves the share through `PlaceMarking.ForgetConquered`), and so
do the discovered dungeons
(`SyncDungeons`), so a member's discovery reaches the others and joining merges what each knew. Both shares are saved in
`groups.json` for members offline and reach a client in its inventory snapshot (no frame of their own). On the client one `GroupView` (owned by
`ClientSession.Group`) is the card both the quest book and the map screen open with their GROUP button (the
map's top center, the book's under its page list; `UI/Groups/GroupLayout`, `QuestBookLayout.GroupButton`, drawn by `GroupRenderer`, driven by `App/GroupInput`): CREATE GROUP or an invite-code field with
JOIN, or the code, the members and LEAVE GROUP; singleplayer shows that groups need a server. While its code field types,
the screens' keys and the body's movement rest. `PlayerGroupsTests`, `GameServerTests` (a dungeon one member finds
reaches the other's client); `visual-examples/groups.json` films the button
and the card (the map op's `group` action presses GROUP).

**Creative permission** is per player: a client's creative bit is only a request, granted (with
flight only alongside it, and flight is noclip to the movement rules) only to an operator
(`GameServer.IsOperator(name)`; there is no allow-everyone switch). `OperatorList` (`Networking/ServerSide/OperatorList.cs`, GL-free) holds the
operators by save slug (`WorldNames.Slug`, the same normalization that names a player's file, so
a name matches exactly when it would load the same save file — case and punctuation fold away —
and a duplicate joiner's "Name 2" is not an operator); `ServerProgram` builds it from every repeatable `--op <name>` plus
`ops.json` in the hosted world's folder (a JSON array of names, read once at start through
`ChunkSaveStore.ReadFile`; no file means nobody, a broken one warns and means nobody), and nobody
is an operator by default. Both enforcement points use it — the restored modes at hello and every
`PlayerState` — creative grants and clears and the creative chest deposit (`ChestMoveKind.CreativeDeposit`) follow `ServerPlayer.Creative`, and a refused request
is answered once with a `PlayerStatus` carrying the modes the player really has. `/op <name>` and
`/deop <name>` (operator-only, multiplayer-only) change the list at run time through `ServerOperators`:
the list is saved as `ops.json` (`OperatorList.ToJson`, through `ChunkSaveStore.EnqueueFile`, so it holds
the `--op` names too from then on), and every online player under that name has its `ServerPlayer.IsOperator`
updated and its status resent at once, a deop also ending its creative and flight. A world hosted from the
game has a hosting player (`GameServer.HostPlayer`, matched by slug like the list): always an operator, never
written to `ops.json`, and refused by `/deop`.

**Mobs follow real players.** A mob chases and hurts an `IMobTarget` (`IMobTarget.cs`: `Eye`,
`IsImmune`, `TakeHit(damage, kind, away, speed, lift)`), never the camera directly. The `HitKind` (melee, heavy,
projectile, area) says what a raised guard can turn, and `TakeHit` returns whether the hit landed: a manager bills
`DamageDealtThisFrame` and applies the blow's on-hit effects (venom, burning, a champion's trait) only for a landed one.
The guard is the one hit rule a client reports: it sets `NetPlayerFlags.Guarding` while its guard is raised and its
own stamina could pay a block (`PlayerGuard.RaisedAndAffordable`), `ServerPlayer.UpdateGuard` raises the server's
copy from that flag (after the item's raise time) and lowers it when the flag drops, and `ServerPlayer.TakeHit` blocks
through it, wears the guarding item and counts the block into the next `PlayerStatus` (`GuardBlocks`, protocol 87),
which the client mirrors (`PlayerGuard.MirrorBlock`: its guard spent, its stamina paid, the block played). Remote
players pose the guard from the same flag, and hear its blocks: `TakeHit` marks `ServerPlayer.GuardBlockUnheard`, and
`PlayerSessions.TickPlayers` queues the guarding item's `guard.sound` as a world sound at the player, excepting that
player (`GameServerTests`). `MobDirector.Update`
(World's mob component) rebuilds the target list each frame right before it runs the slime and goblin managers: singleplayer's is the
`Camera` (immune while creative or flying; its `TakeHit` applies only the knockback, since World
still bills the managers' `DamageDealtThisFrame` to its own pool, so singleplayer is unchanged),
and a server's is every `ServerPlayer` (immune while creative, flying or dead; `TakeHit` bills its
own pool and queues the knockback for its status), so a server with nobody online chases, spawns
and despawns nothing. `MobTargets` (GL-free) holds the rules: each mob chases the horizontally
nearest non-immune target (the nearest immune one only when every target is), contact and stones
hit whichever non-immune target they touch (a stone stops at any target) and a goblin's melee
impact every non-immune target still in reach, a mob despawns only when **no** target keeps it in play (`MobTargets.OutOfPlay`: each is past its despawn radius or has run on and left it far behind), and the one shared
spawn timer tries its ring around each target in turn (round-robin, `_spawnCursor`) under the
unchanged global caps. `Goblin.Update` takes the target, and a null one means no chase.

`GameServerTests` (loopback) and `ServerWorldTests` lock the frame, spawn, LOD-queue,
hosted-player, per-player inventory (independent inventories, refused equips corrected, creative
gating and its status report, crafting spends only the crafter's), nearest-player pickup and
intent rules down (a tool-less break refused and corrected, a break faster than its hits refused,
an unowned placement refused, a placement spending exactly one under the placement rules, a
forged overwrite refused, the server-computed state byte, a blast one player primed reaching
another client, its primed cube in the other client's `EntityList` until the blast, mined loot
landing with the breaker only, an intent from a far eye or a replayed
id refused, no placement into another connected player's body), the status rules (a joiner told
its health, death held until a respawn intent from a drifted eye brings the player home), the
rubberband (an illegal move corrected and ignored until acked, a legal walk never corrected), the
operator permission, per-player streaming (a moving player becomes a focus and the camera stays
put; two players 500 blocks apart both stream terrain and edit beside themselves, and a departed
player's chunks unload), with `InventoryIntentTests`,
`ServerPlayerTests`, `DropPickupTests`, `WorldIntentRuleTests` (codec, `BreakProgress`, edit rate,
visible face, the respawn intent), `ClientPredictionTests`, `StationNetCodecTests`,
`NetworkProtocolTests` (the status and correction payloads), `FallTrackerTests`,
`ServerPlayerStatusTests`, `MovementRulesTests`, `OperatorListTests`, `MobTargetTests`,
`ChunkManagerTests.UnloadKeepsAChunkInsideAnyFocusRadius`
for the GL-free rules.

**The client** (`OpenGLTest/src/Networking/Client/NetworkClient.cs`) connects on a background thread from
`ClientSession.BeginConnect` (the CONNECT click records `PendingWork.Connect` and presents the
"Connecting..." loading screen, like PLAY), handshakes, then a reader thread queues frames. The
handshake read is bounded by `NetConnectTimeoutSeconds` (cleared before play), the socket is
disposed on every failure path, the connect timeout included, and `Status`/`Server`/`Error` are
published through volatile fields; `Handshaken` is set before the reader starts and the reader's
final `Disconnected` is unconditional, so a server that closes at once can never leave
`Handshaken` standing. `ClientSession.UpdateConnecting` aborts to the server list on `Failed` **or**
`Disconnected`, waits for `NetworkStatus.Handshaken`, then builds a **client-mode** `World`
(`clientMode: true`, `spawn: server.Spawn`, so the camera starts at the server's spawn — a client
camera never runs `SpawnOverrides.SpawnPosition`'s surface search, and stands at
`Camera.PlaceholderSpawn` when no spawn is given) with the renderer's pools and the window — no
worldgen, no LOD threads and no local simulation — and plays. The loading screen stays up meanwhile:
a `ClientJoinGate` (the singleplayer `WorldLoadGate` rule, sphere and timeout, counted on the client's
own streamed chunks) holds `Program` on `AppScreen.Loading`, where the session's network frame and the
world's update still run but with no keyboard, no gameplay input and the look suppressed; the bar shows
the gate's progress, and once it opens the look is handed back, the screen flips to Playing and the
loading picture's tiles vanish as in singleplayer (see "Launch flow"). The client derives nothing from the
seed: terrain, water levels and the biome tint all stream from the server, so it never calls
`WorldSeed.Apply` and a connect is never refused by the seed lock (the client world still calls
`WorldSeed.BeginWorld`, so a client teardown that times out keeps the lock like a singleplayer
one). A `ClientChunkStreamer` requests the chunks around the camera and, with every chunk it asks
for, the 3x3 chunk columns around it (`ChunkData`/`ColumnTerrain`; a chunk at the load sphere's rim
needs diagonal columns no chunk inside it would ask for). It is the client's `IColumnSource`
(installed as `ChunkManager.ColumnSource`, a `ConcurrentDictionary` because mesh builds on the
thread pool read it): a column already received is never asked again, an unanswered one is re-sent
after `ResendSeconds` like a chunk (a column is a hard dependency), and an arriving column
re-dirties the loaded chunks of the 3x3 chunk columns around it unless it equals the stored one in
heights, water levels and climate (`ColumnTerrain.ContentEquals`). A client chunk never meshes
until its nine columns are in (the dirty gate in the threading rules; all-air chunks exempt), and
the eye's water surface (`ChunkManager.GetFluidColumnTopGlobal`, `Camera.EyeWaterSurfaceY`) reads
the streamed water level too. The far LOD is the server's: a `ClientLodStreamer` requests far
regions (protocol 69 `LodRegionBegin`/`Page`/`Complete`, at most `NetLodInFlightMax` requests
outstanding). The server holds at most one 12 MiB logical region serialization at a time and
sends at most eight 64 KiB pages per Pump. A checked nonce, ordered page count and SHA-256 guard
the client's one active assembly; its ACK or cancellation returns one client credit. The
`LodNetCodec` payload carries the server's region mesh (its opaque and water vertices; the client writes the indices, every quad's being the same) and its chunk-volume group table
(`LodGroup`, refused unless the groups together hold exactly the lists' quads, the opaque ones first, each in a column of the region); the
vertex layers are remapped to the client's atlas before upload, and the client never reads `ColumnCache`
or `TreeGenerator`. A narrowly internal apply callback lets headless component tests inspect
the decoded payload before storing a geometry-free resident region; live
connections still call `LodManager.AddStreamedRegion` and upload the full result, and the client's own
`LodCoverPass` picks which groups draw. The outermost ring is asked for as far as the client's own Far Distance option
says; the server builds its regions from `DistantTile`s, and answers Rejected while it makes a missing one, whose landing raises
`ColumnRecordChanged` for that region like any other change. The server builds a region from its own recorded cells
(`LodRegion.BuildMeshData` over `LodManager.Cells`); a region whose columns are not all recorded yet is answered
`LodTransfer.Rejected`, and the client leaves that key alone until it is invalidated or `NetLodResendSeconds` pass.
A client never marks a change itself, since every cell it shows is the server's: the server's
`LodManager.ColumnRecordChanged` (each column its scanner records, or re-reads after a write) feeds
`StreamRequests.OnColumnRecordChanged`, which coalesces the region holding that column on each level it changed on in a
bounded `LodEditInvalidations` set; overflow sends one global invalidate, which only dirties
resident or pending client keys. The old region remains drawable until the replacement has uploaded, and a reply
whose request predates a change cannot replace it. `LodTransferCredit` owns one client transfer identity and
bounded queued nonces. Begin, each page, Complete and ACK carry the server build generation;
a change before completion rejects that build, while a change after completion dirties the
resident key for replacement. A timeout releases raw bytes; matching ACK/cancel or
disconnect releases peer credit. The
one raw server slot, eight-page Pump and 64-entry queue scan remain separate bounds;
a socket write keeps its finite timeout.
An unanswered request is retried after `NetLodResendSeconds`. `WorldgenReads` (off in production) is the counter
`ClientWorldgenIsolationTests` turns on to prove a client world under a poisoned seed streams and
meshes with no worldgen call and edits without moving the far-LOD tables, and
`StreamedTerrainMeshTests` that a mesh built from streamed columns is byte-identical to the
worldgen one (a tinted surface and a submerged floor).
`ClientMirror.ApplyNetworkEntities`/`ApplyNetworkBlockChanges`/`Inventory.Import` apply the server's
entities, cell changes and inventory mirror. Only the mob kinds (`NetEntity.IsMob`) enter the mob
reconcile. A mob mirror never jumps to a snapshot after its first: `Mob.NetworkSetState` only moves the point
`Mob.SmoothMirror` (run by `AnimateMirror`) glides toward, the server's position carried on along its velocity
(horizontal only for a walker, for at most `NetMirrorExtrapolateSeconds`), eased at `NetMirrorSmoothRate`, with the
facing eased too and a snap past `NetMirrorSnapBlocks`; the sandworm dead-reckons its own head
(`SmoothsMirror => false`) and lays its set pieces out from the point and yaw it is sent (`SandwormMirror`). Drops are reconciled by network id the same way (`ClientMirror.ApplyNetworkDrops`,
`ItemDrop.MirrorSetState`/`AnimateMirror` ticked by `ClientMirror.AnimateMirrors`), so a drop keeps its spin clock
instead of being rebuilt at age 0 every snapshot; primed blocks, lit sticks and falling blocks become **display-only mirrors**, and only in client mode
(`Client/ExplosiveMirrors`, `ClientMirror.ApplyNetworkFalling`, so a singleplayer world can never acquire a cube its `Update` would
tick and set off): a primed block and a lit stick are reconciled by id (`MirrorSetState`, so the
strobe clock survives snapshots, the fuse clamped so a bad pair cannot divide the flash by zero),
falling cubes likewise (`FallingBlock.MirrorSetState`, `FallingBlockManager.ReplaceMirrors`), each taking the
snapshot's velocity too (protocol 105), and `WorldRenderer.Render` draws both through the usual
`_explosions`/`_falling.Drawn` lists. A client never calls `ExplosionManager.Update` or
`FallingBlockManager.Update`, so a mirror never lands or detonates (the cells it leaves arrive as `BlockChanges`, and
`FallingBlockManager.ShowLanded` keeps a cube in a landed one's cell until the client's mesh holds the block);
`UpdateClient` burns the fuses down locally and moves all on by their own physics between snapshots
(`ExplosionManager.AnimateMirrors`, `FallingBlockManager.AnimateMirrors`; over an unloaded chunk a mirror holds still), so
the flash keeps its pace and a cube glides instead of stepping at 10 Hz; a mirrored falling cube shoves the client's
own body aside (`Camera.PushOutOf`, as singleplayer's `Update` does) and still blocks the client's placement
prediction (`OverlapsAny`).
**Explosives (protocol 283).** The server owns the throw, the fuse, the blast and its harm. A stick burning is a `NetEntityKind.LitStick` entry
(`ItemId` the item, `Health` its fuse in milliseconds, `Ammo` the thrower's player id). The thrower's client shows its own the moment it
leaves the hand (`ExplosiveMirrors.Predict`) and takes the server's first entry with its id for that same stick, gliding to where the server has
it; a refused throw is taken back (`ThrowAction.DropRefusedThrow`). Each blast goes to the players near enough to feel it as
`NetMessage.Blasts` (`BlastCodec`: center and radius), from which a client booms, shakes and throws smoke; the hole comes as `BlockChanges`,
the harm as `PlayerStatus` and the mobs' own entries (`GameServerTests.AStickOnePlayerThrowsBlowsForEveryClientAndHurtsWhoeverStandsNear`).
A lit powder barrel is a `NetEntityKind.PrimedBlock` entry whose `Yaw` is the reach of its blast (protocol 284): from that and the fuse the
client draws its powder and what is left of its rope, and sparks, light and hiss are its own (`BarrelServerTests`).
**Projectiles** (`NetEntityKind.Projectile`: every entry of `World.Projectiles`, the server's draw list of mobs' missiles,
players' throws and the Skeleton King's shrapnel, with its item, velocity and thrower's player id, `ThrownProjectile.ThrowerId`,
0 for a mob's) become client mirrors too (`ClientMirror.ApplyNetworkProjectiles`, reconciled by id, `MirrorSetState`; a
client skips its own throws, which it already draws as a cosmetic copy, tagged with its `Throw` intent's sequence id
(`ThrowAction.TagNewestThrow`) so a refusal takes it out of the air, `DropRefusedThrow`), flown on along their velocity between snapshots
(`AdvanceProjectiles`, never hitting anything: the server bills the hits) and drawn with the client's own throws
(`ThrowAction.RefreshProjectiles`); `NetworkEntitySyncTests` and
`GameServerTests.AThrowReachesTheOtherClientsEntityListTaggedWithItsThrower` hold it.

**Fishing** (version 137): the server's `FishingManager` owns every lure, bite, fish and outcome. A client sends
`FishCast` (its charge), `FishReel`, `FishInput` (the minigame's held buttons as `Slot` bits, sent on change) and
`FishBait` (the bait id in `Recipe`, predicted on the client's inventory) world intents. Lures ride `EntityList` as
`NetEntityKind.Lure` (79: the owner in `Ammo`, the bait in `ItemId`, `NetLureFloating`/`NetLureBitten` in `Health`, and the
velocity), mirrored by `LureMirror` (every client draws them, its own included, and flies an airborne one on); each
`PlayerList` entry ends with the bait on the player's held rod, so every client draws it at the hook; the angler alone gets
its minigame bar each pump (`NetMessage.FishingState` 96, `FishingBarState.WriteNet`/`ReadNet`, sent by
`ServerSide/FishingSessions`, one empty frame once it is down). `GameServerTests.ABaitedCastReachesTheOtherClient...`
and `NetworkEntitySyncTests.LuresMirrorFromASnapshot...` hold it (see "Fishing" in `player-systems.md`).

**Crucible pour** (version 138): the pour into a mold is held (the `Use` press, the `UseRelease` intent above), and each
`PlayerList` entry ends, after the bait, with the held crucible's most molten metal and its fill (a byte of
`CrucibleInventory.TryHeld`'s share) and the mold cell the player is pouring into while its metal runs
(`CastingManager.FlowingCellOf`: a bool, then the cell). `RemotePlayer.SetTarget` turns that cell into the pour
animation (`PlayerModel.SetPour`, the stream landing on `PourView.EndOf` of the mirrored cast), so every client sees
the crucible lowered and tipped and the metal running (`GameServerTests.APourRunsOnTheServerWhileThePourersButtonIsHeldAndTheOtherClientSeesIt`).
`NetworkEntitySyncTests.PrimedAndFallingBlocksMirrorFromASnapshot` locks the mirrors down and
`GameServerTests.APrimedBlockReachesTheClientsEntityList` the broadcast. **Felled trees** (protocol 95) are not entities: the server's `BlockEditor.FellWood` queues each fell
(`TreeFell`: the felled blocks, the pivot and the tip direction) on `BlockEditor.PendingFells`, and
`ServerBroadcasts.BroadcastFells` sends it to every client as one `TreeFelled` frame (`TreeFellCodec`) right after
`DrainCellJournal`, so the cells are already gone there. Each client, the feller's included, runs the same fall as a
cosmetic `TopplingTree` (`BlockEditor.MirrorFell`, ticked by `UpdateToppling` in `UpdateClient`): no drops, no
strikes, the thud and leaf burst only, and its chunks stay on the standing tree's mesh until that copy can be drawn,
whether its cells come before or after the fell (see "Trees", `FellRemesh`); the loot arrives as the server's drops
(`GameServerTests.AFelledTreeReachesEveryClientWithItsBlocksPivotAndDirection`). The whole fall runs in fixed ticks that
never drop time (`TopplingTree.Update`), so every client's copy comes to rest where the server's did, whatever its frame
rate.
`ApplyNetworkBlockChanges` writes through its own `ChunkCellCache` (the singleplayer simulation's rule), then rebuilds
each chunk the batch touches once (`AddTouchedChunks`: the cell's chunk and the ones across a border it sits on), plus
the light reach (`MarkLightDirty`, one box per chunk) only of the cells whose swap `ChangesLightOrShadow` flags, so a
remote lamp, roof edit or lava front relights the edge and corner chunks while settling water or a growing crop
rebuilds only the chunks it is in or borders, and registers
an arriving quern
(`QuernManager.Ensure`). `ChunkManager.ApplyStreamedChunk` does not queue streamed chunks on the
worldgen water-wake queue, and a client world disables `FluidManager` and `LeafDecayManager`
scheduling (`Enabled = false`), since it never ticks either. **The client predicts, then the
server answers.** Every action runs locally first as a prediction and raises
`World.IntentRaised` (`ClientSession.SendWorldIntent`): mining raises `BreakStart` when it starts a
target (or the held item changes) and `BreakComplete` when its own hits reach the hardness (a
creative client breaks once per `ClientCreativeBreakSeconds` rather than per frame, to stay
inside the edit rate); a claimed right-click raises `Place` (the hit cell and face its placement
used, `BlockPlacer.LastPlaceHit`) or `Use`; a released throw raises `Throw`; a landed punch or slice
raises `Attack`. Intents carry `Camera.Position` and the head ray the camera aimed along
(`Camera.LastAimDirection`), so the server's first-person ray lands on the same cell. Every cell
the prediction changed is reported first through `World.BlockEdited` — mining (`BlockEditor.RemoveBlock`, plus
the cells a multiblock revert gives back), placement, the `WorldItemUse` bucket wrappers
`ScoopFluidCell`/`PourFluidCell`, the stack writers `SetPileCount`/`SetPileComposition`, every
cell of a `BlockEditor.TryConvertMultiblock` and `RemoveCellForPrime` — and staged in `ClientPrediction`,
which tags them (and, for place/use/throw and every inventory intent, the inventory) with the
intent's sequence id. A server cell value for a predicted cell — a `BlockChanges` broadcast, or a
`BlockCorrection` answering an older intent — is held back until that prediction's
`IntentResult`, then applied (the newest one per cell); a correction answering the newest
prediction applies at once; and an `InventoryState` older than the newest inventory-predicting
intent is dropped, since the answer to that intent follows and includes it. A client fells
nothing, topples nothing, lights no explosive, rolls no loot, lets no station hand anything back and
damages no mob itself (`BlockEditor.RemoveBlock`, `BlockPlacer.PlaceAgainstFace`, `WorldItemUse`'s
`AfterPlaced` and `SpawnPrimed`, `LeftClickAction.UpdatePunch`/`UpdateSlice` and
`ThrowAction.UpdateThrown` are guarded by `_clientMode`):
the server's broadcasts carry every consequence, its mobs' health arrives in `EntityList`, mined
loot arrives as drops it picks up into the player's server inventory, and a throw flies locally
only as a cosmetic copy. The purely cosmetic leaf particles, mining debris and crumbling pieces, the player model,
the station mirrors' quern animation and fire particles, a mirrored pour's fill and cooling (`CastingManager.AnimateMirrors`:
station snapshots come at the entity cadence, 10 Hz, so a pour runs on at `PourMlPerSecond` for at most
`MirrorLeadSeconds` past the last one and rises smoothly; the slow processes, smelting and cooking, move a fraction of
a percent per snapshot and need nothing), the mirrored fuses and the cosmetic throws tick in
`World.UpdateClient` so nothing hangs in mid-air. `UpdateNetwork` sends `PlayerState` every
`NetPlayerStateSeconds`, carrying the newest correction it applied (`netCorrectionAck`); chat
feeds `ChatView`, `TimeSync` calls `World.SetLightingTime` and mirrors the weather that rides after the clock
(protocol 108: cloudiness, precipitation, storm as floats, and since 139 the mist, into `World.Weather.Mirror`; see "Weather" in
`rendering.md`), `PlayerStatus` also carries the surface biome under the eye (`EyeSurfaceBiomeProbe`, mirrored by
`ClientMirror.ApplyNetworkSurfaceBiome`) and, since 274, whether it is a bamboo forest,
`PlayerList` reconciles `ClientMirror.SyncRemotePlayers`, `StationState` replaces the station mirrors
(`ClientMirror.ApplyNetworkStations`), `PlayerStatus` sets the camera's modes and mirrors health, death
and knockback (and starts the death screen's clock, see "Player status"), `PlayerCorrection` snaps
the camera and makes the next state go out at once with its ack, and `InventoryState` is
imported as the truth when it is current.
Inventory edits are predicted then sent (`ClientSession.SendInventoryIntent`): `Q` is an intent only, while the
hotbar keys and the wheel (`GameplayInput.MirrorSelection`, one intent per change: an intent every frame of a held key
kept dropping the snapshots answering the older ones), a middle-click pick
(`BlockPlacer.TryPickTargetedBlock(inventory, out id)` -> `PickBlock`), an [E]-panel hotbar equip, a
craft (`Inventory.Craft`, which both sides run, so both keep the same picked way; the snapshot carries it since version 279) and a creative
catalog grant or clear apply locally at once and send their intent, so the server's answer keeps
them or snaps them back. Each server message is handled inside a
try/catch, and a malformed one (`EndOfStreamException`, `IOException`, `InvalidDataException`,
`FormatException`, `ArgumentException`) leaves the server with "The server sent bad data" instead
of crashing the game. Remote players are `RemotePlayer`s whose
`PlayerModel` walk cycle runs off the distance they moved; `World` updates them each frame and
`PlayerPasses.RenderRemotePlayers` draws each as the player body at its broadcast eye. A lost
connection, or SAVE & QUIT while connected, disposes the client world and returns to the
multiplayer page.

**Chat** is universal: `ChatView`/`ChatLayout` (`OpenGLTest/src/UI/Hud/Chat.cs`, GL-free, tested) hold
a 100-line log, a 200-char input, arrow-key history and the open flag. `Enter` or `/` opens it from a clean
play state or over the map or the quest book (`GameplayInput.ChatMayOpen`; the mouse and `Escape` are then the chat's
until it closes, and the page stays open under it), `Enter` sends, `Escape` closes; while it is open the keyboard is withheld from the
camera exactly like a focused inventory field, and the log sits bottom-left above the hotbar
(`ChatRenderer.DrawChat`, its own `UiPasses.RenderChat` UI pass). In singleplayer `ClientSession.
SendChat` echoes locally; in multiplayer it sends `ChatSend` and the server's broadcast is the
only copy, so a line never appears twice. A line may carry a link (`ChatLink`: a span of its text and a
command, kept only when it fits the text): the GL-free `ChatLogLayout` lays the log out (which lines show, how
each wraps through `TextWrap.WrapRanges`, where a link lies on every line it spans) for both the draw, which
underlines link runs in `UiTheme.LinkBlue`, and the click hit-test (`ChatRenderer.LinkCommandAt`, rebuilt from
the current view), so the two cannot drift. While the chat is open the cursor is free and the look held
(`GameplayInput.SyncChatCursor`, on the open/close edge; a close recaptures only when no death screen, panel or
pause menu owns the cursor), a press in the input places its caret (`FieldPointer`) and a click on a link puts
its command into the input without sending it (`ChatView.Suggest`).

**Sharing a waypoint** (protocol 212). A waypoint is client-only data (see "Waypoints" in `player-systems.md`), so its share
button sends it: `ClientSession.ShareWaypoint` sends `NetMessage.WaypointShare` (name, color index, block;
`WaypointNetCodec`), and in singleplayer echoes the line locally. The server trusts none of it (`ServerChat.OnWaypointShare`):
`WaypointShare.TryClean` cleans the name to printable ASCII and cuts it to length, and one with no name left, a color outside
the palette or a block out of bounds is dropped, as is one from a player who has not joined. What passes is broadcast as the
sender's own chat line, whose text says it all in words ("shared a waypoint: Home (120, 71, -45)", which is what the console
and a log without cards show), and the `ChatMessage` ends with the waypoint itself. A client reading a waypoint that
`TryClean` refuses drops the frame as malformed. `ChatLogLayout` gives such a line a card (`ChatLogCard`) under its heading,
`ChatRenderer.WaypointAt` is the click's hit test, and taking one is the clicking client's own business: nothing goes back.
`ChatMessageCodecTests`, `GameServerTests.ASharedWaypointReachesEveryClientCleanedAndAnImpossibleOneNobody`.

**Commands** are trees declared with a builder (`OpenGLTest/src/Commands/`, GL-free, tested): `Cmd.Literal` starts a
word and `Arg.*` an argument (a word from a list, an int range, a number, `x y z` coordinates with `~` relative to the
source's feet, an online player by exact name or unique prefix, an entity kind, a block or item with the `block/` and
`item/` pinned forms, a command name), and at any point of a chain `.Then(...)` names a step that may come next,
`.Executes(...)` lets a line end there, `.Requires(...)` gates a whole subtree (a child is never looser than its parent)
and `.Alias(...)` gives a root other names. One definition class per command (`Commands/Definitions/`) registers into
the one `CommandDispatcher` `GameCommands.Create` builds; a new command is one class and one line there.
`CommandDispatcher` walks the same trees for everything: `Execute` matches each token against a node's children in
order (the first that parses wins) and answers every failure as a system line (an unknown command, missing rights, the
first bad token, or the generated usage when the line stops short, runs on, or begins an argument it is too short
to finish), and a handler refuses with a `CommandException`; `Suggest` returns the completions for the word at the
caret (command names first, then whatever the steps reached by the earlier words accept, a multi-token argument
continuing into its next token), ranked by `SuggestionRanking` (with something typed only the matches, a prefix
before a match inside, then letter-pair similarity), plus the command's usage; `/help` and every usage line are
generated from the trees, filtered to what the source may run. The commands: `/help [command]`, `/tp <x y z> |
<target> [<x y z> | <destination>]` (alias `/teleport`; coordinates are where the feet land), `/give <item> [count
[target]]` (reports the amount accepted; a partial inventory grant reports that smaller amount, and a full pool
returns a no-room error), `/spawn <entity> [x y z]` (alias `/summon`; without
coordinates the feet land on the face of the block the source looks at, `SpawnCommand.LookSpawnPoint` over
`ICommandHost.RaycastBlock` from `ICommandPlayer.Eye`/`Look`, or `CommandConfig.SpawnMissBlocks` along the look when it
hits nothing within `SpawnReachBlocks`), `/time dawn|sunrise|morning|noon|day|dusk|sunset|night|midnight | set <s> | add <s>` (dawn and dusk name sunrise
and sunset, morning sits halfway between sunrise and noon), `/weather clear|overcast|rain|snow|storm [seconds]` (`snow` is a word for
`rain`, which a cold place sees as snow; holds that weather for everyone, then hands back to the seeded cycle; the server broadcasts the clock at once), `/mist <0..1> |
clear | auto` (holds the mist weather at that strength for everyone until `auto` hands it back to its drift; broadcast
the same way),
`/gamemode survival|creative [target]`, `/fly [on|off [target]]`, `/firespread [on|off]` (whether block fires spread, for the world and saved; without a word it answers which), `/kill [target]`, `/killmobs all | <radius> | <entity> [radius]` (alias `/butcher`; kills the
living mobs `MobSelector` picks, around the source's feet, through `ICommandHost.KillMobs` -> `MobDirector.KillMobs`,
which `Mob.Slay`s each so its manager drops the loot and syncs the death as for any kill), `/tamed summon` (brings the player's tamed animals to it, `TamedSummon`), `/locate tower|volcano|den|igloo|ent|grove|outpost|railway|oil|basalt_ruin|lost_garden|sky_home|sky_hamlet|hollow_island|sky_cave|hanging_grove|hanging_platform|waystone_terrace|sky_waterfall`, `/conquer lost_garden` (conquers the garden
the player stands by, `ICommandHost.ConquerGarden`) and `/op <name>`
/ `/deop <name>` (any name, online or not, `Arg.PlayerName`), `/say <text>` (the rest of the line, `Arg.Text`, to everyone as `ChatKind.Server`: violet
with a `[Server]` prefix; multiplayer only) and `/stop` (alias `/quit`; the dedicated server's terminal only, `CommandPermission.Console`), all but `/help` and `/seed` operator-only. A root marked
`.MultiplayerOnly()` (`/op`, `/deop`) exists only where the host has an operator list (`ICommandHost.Operators`,
null on `LocalCommandHost`): singleplayer answers it with `CommandDispatcher.MultiplayerOnlyReply` and never offers or
helps it (`CommandSource.Has`/`MayRun`), while `ServerCommandHost` runs it on `ServerOperators` and
`ClientCommandHost` completes it. A command acts through its source's `ICommandHost` and `ICommandPlayer`, so a definition
never knows its side: singleplayer runs a line on `LocalCommandHost` and is the operator of its own world (creative
is a keybind there anyway); a server runs a player's line (`ServerChat`) on `ServerCommandHost`, the player an
operator when it is in the operator list (creative or not), a teleport sending its client a correction, a mode change its status (creative
refused to a player who may not be creative there) and a time change the clock to everyone; a connected client sends
every `/` line to the server and completes lines on `ClientCommandHost` (the names online), offering only what the
operator bit in its `PlayerStatus` (`PlayerStatusData.Operator`, protocol 49) allows. `/locate` reads worldgen
(`LocateCommand.Tower` over `StructureLocator`), so singleplayer answers it locally while a connected client's line
runs on the server, from where that player stands, since a client holds no seed; its coordinates link a `/tp`
(`TeleportCommand.LineTo`) onto the tower's landing.

**Autocomplete**: while a command line is typed, `ChatCompletion` (`UI/Hud/ChatCompletion.cs`, GL-free, owned by
`ChatView`) holds `Suggest`'s answer, resynced once a frame when the text or caret moved (`ChatInput.SyncCompletion`
before the chat draws, so typing, pastes, clicks and history recall all refresh it). Tab puts the best completion in
place of the word being completed and each further Tab the next (Shift+Tab back), walking the same list instead of
completing the completion; any other edit starts the list over. `ChatRenderer` draws the popup above the input, left
under that word (`ChatLayout.SuggestionRows` rows, the window following the selection; the Tab-selected row gold, the
best one white before the first Tab), the best completion's untyped rest as dim ghost text after the caret when it
continues the word, and, with nothing to offer, the command's usage line instead.

**Known gaps** (open): the airtime rise budget is height-based, so a player without the cloud boots may hop once after
walking off a ledge, a hop within one state step of the ground counts as a landing, a client that double jumps before the
server applied its equip intent is corrected once; players are
keyed by name with no authentication, so whoever joins first
under a name gets that name's inventory, status and operator rights (the world's `ops.json` is loaded
at startup; operator-only multiplayer `/op` and `/deop` commands update and persist it); a slice's
return-swing flag and a throw's charge are
taken from the client (both are paced, neither verified); a timed use (`use.seconds`) is held
locally and the completed `Use` intent is taken on trust, so a modified client can fire one
instantly (its start sends a cosmetic `UseCharge` intent, protocol 98, which the server rebroadcasts as
`NetPlayerAction.UseCharge`/`UseChargeOffhand` when that hand holds a timed-use item, and
watchers derive food bites, sounds and crumbs from the acting hand's item and charge time without particle packets.
`RemotePlayer` holds the use pose for the item's `use.seconds` or until the next action, a bow at full draw until its
release). **Remote timed uses**: a use let go early is told to the server as the
zero-charge `Shoot` intent a lowered bow sends, whatever the item (`RightClickAction.CancelUseCharge`), so watchers get
`NetPlayerAction.BowLowered` and end the pose there; a hand that no longer holds the item, or death, ends it on the
watcher's side without word. A bandage (`UsePose.Wrap`) wound to its end holds its last pull and is completed only by
the `Punch`/`PunchOffhand` the server notes for the applied use (`IntentReplay`), the heal cue its fade and aura run
from, played with no jab; no word within `NetRemoteUseLandSeconds` means it never landed and the strip comes off
(`ABandageLetGoEarlyEndsForTheWatchersAndOnlyAHealCompletesIt`). No wire change; a break shows the others the whole mining, not just its two ends (protocol 113):
the server notes `BreakStart` as `NetPlayerAction.MineStart` and `BreakComplete`/`BreakAbort` as `MineEnd`, and
`RemotePlayer` swings the held tool again each time its last swing has run (an axe's `StartAxeChop` over
`LocalPlayer.AxeChopSeconds` of its hit gap, a pickaxe's `SwingPickaxe` at the tool's cadence, otherwise a
`Punch` of `LocalPlayer.SwingWeight` every hit gap) until
`MineEnd`, any other action or `NetRemoteMineMaxSeconds`; a bow's release is a `Shoot` intent (protocol 107) with the draw's charge and the hand, which the server replays
through `ThrowAction.ShootFor` (the bow, the ammo and the charge judged there; the charge itself is taken from the client
like a throw's) and shows the others as `NetPlayerAction.BowRelease` (0 charge: `BowLowered`, the draw put down unshot);
the client's own arrow is a cosmetic copy dropped on a refusal like a throw's, and every projectile entry carries its
gravity share in the yaw field and, in the health field, the critical flag with the draw (0..1 as a byte) above it
(`NetEntity.PackShot`/`DrawOf`, protocol 216), so the copies arc alike and trail their bow's look as strongly as the archer sees it
(`ShotLook`, `ShotIntensity`; a throw's or a mob's draw is 0 and leaves none; the bow is not sent: `ClientMirror.BowInHandsOf` reads it off the shooter's hands on the player list as the arrow
first appears, and a shooter this client does not know gets the plain look); a webshot
arrow's temporary webs are server cells like any other (their state byte their life), which each client draws spreading
open as the cell arrives (`TempWebs.NoteCell`); a third-person placement may land on a
face other than the one the client predicted (any face of the hit cell turned toward the eye is
accepted) and is then corrected; a correction covers the 3x3x3 cells around the named cell, so a
prediction outside it waits for the journal; a name is only a claim (whoever connects under a
name online first gets its save file, a later one a numbered copy); and there is no authentication or encryption. The worldgen-free client draws
untouched piles and snow as the server does: a pebble pile's stone count and obsidian (state byte 0, seed-keyed
`PebbleGenerator` hashes) travel as the explicit pile the server counts and an untouched snow cell as its natural depth
(`SnowGenerator.DepthAt`, below the stack's solid count, so its collision stays the bare cell's), both through
`ServerSide/WireCellState`, applied to every chunk, `BlockChanges` and `BlockCorrection` the server sends (the server's
own cell keeps its 0); a pile's layout (`PebbleGenerator.VariantAt`, `SizeAt`, `AngleAt` and every branch-pile hash) is
keyed by position alone, not the seed, so `ClientWorldgenIsolationTests` meshes any chunk, piles and snow included, the
same under a poisoned seed. `ServerHello` carries the seed, which a client uses only to key its map cache
(`ClientMapCache.PathFor`). From the
server-owned status and movement:
a hovering cheater is frozen in place by repeated corrections rather than dropped to the ground;
collision is judged at a state's endpoint only, so one state may pass through a thin wall within
its speed allowance, a body already inside a solid may move anywhere, and a descent slower than
the hover rule's sink tolerance is never caught; knockback is applied by the client's own physics
(the server only queues it in the status), so a modified client can ignore it; a dead player
waits on the death screen, and the others see its body fall over and lie on the death's last frame where it died
until the respawn (the player list's dead flag, protocol 97, drives `RemotePlayer.IsDead` and `PlayerModel.DeathFall`;
each entry then ends with the player's status-effect mask, protocol 103, mirrored onto `RemotePlayer.Effects`, so the
others see the body tinted like an affected mob, `PlayerPasses.RenderRemotePlayers`, and shedding the effects'
particles, `AmbientEffects.UpdateStatusParticles`); a player's lava and fall state is judged from its 20 Hz positions, so a long fall
across a lag gap can go unbilled (lag errs toward no damage, never extra); two far-apart players
cost roughly two load spheres of generation and memory under the one set of per-frame budgets;
and while a store-backed server world is still loading, an early joiner is already the streaming
focus but `WorldLoadGate` still measures around the server camera, so a joiner who walks off
before the spawn settles makes the load fall back to its timeout. From the world sources: the
game's main menu ignores `world.json`'s `source`, so an `imported` world opened in singleplayer
regenerates (its saved chunks are restored into generated terrain); a generated chunk beside a
supplied column is plain worldgen over worldgen's own heights (its caves, pebbles and flowers match its own terrain),
except that a worldgen tree rooted in a supplied column is never drawn into it (`SuppliedColumns`, which
`ImportedMapSource.Fill` holds around its fallback fill and `TreeStamper` reads), so no half tree hangs at the map's edge;
an imported pebble or snow cell whose state byte is 0 takes its count (and a pebble its loot)
from worldgen's per-cell hash and noise like any untouched cell, so a map that means a specific
count should store it in the state byte; the fluid wake treats
every imported chunk as restored (its border faces are always scanned at load), so a map whose
water disagrees with its columns costs wake work, never a crash; `ImportedMapSource` loads every
column file at construction, so a map of hundreds of thousands of columns costs hundreds of MB
and a long synchronous start (a lazy per-column load is the follow-up); and the server camera,
which `SpawnOverrides.SpawnPosition` still places on the generated origin surface, can start inside or
under the map's terrain until the spawn settle lifts it. From the status effects (MG-4b): the server's attack pacing checks a minimum gap only, so a slowed client
stays legal but an unslowed one is not caught. From
`/locate`: it skips a tower, volcano, pyramid or Lost Garden whose footprint an imported map covers (`StructureLocator.Covers` over the host's
`ICommandHost.WorldSource`; a map's read, `PlaceMarking.TryFindNearest`, does the same); its teleport lands on the generated heightmap ground beside the tower,
where a tree, a boulder or a ruin wall may stand; and a cold `/locate tower` builds the site verdicts of the candidates
nearer than the answer synchronously on the server's main thread, which can take a noticeable moment where no tower is
near (`/locate volcano`, `/locate pyramid`, `/locate lost_garden` and the maps' reads search in the background, `ICommandHost.Searches`, `World.Searches`).

**The underground jungle's glow (version 260).** `PlayerStatus` carries `CaveGlow`, how strongly the haze glows at the player's eye, after the
cold hits (`ServerPlayer.EyeCaveGlow`, in steps so a walk sends few statuses): a client has no seed to read it from.
