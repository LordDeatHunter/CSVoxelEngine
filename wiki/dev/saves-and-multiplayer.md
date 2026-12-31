# Saves and multiplayer

## Saves

A world lives in `%APPDATA%/CSVoxelEngine/saves/<slug>/`:

| File | Contents |
|---|---|
| `world.json` | Name, seed, timestamps, format version, optional `source` |
| `chunks/<cx>_<cy>_<cz>.bin` | One compressed, block-name-paletted snapshot per **modified** chunk |
| `wood-damage.bin` | Permanent chop damage of natural trunk cells |
| `lod/` | The far LOD's recorded cells |
| `backdrop.png` | The main menu's backdrop |
| `waypoints.json` | Map waypoints (singleplayer) |
| `dens.json` | Spider dens a world goes without, for chunks already saved |
| `map.bin` | The explored map (singleplayer) |
| `player.json` | Pose, modes, health, mana, inventory, arcana study, discovered waystones, quest progress |
| `entities.json` | Live mobs, item drops, primed explosives and falling blocks |
| `stations.json` | Campfires, querns, kilns, molds, barrels, drying racks, building sites, machines, used chests, the waystone registry and the battle towers' locks |

An untouched chunk is never written and simply regenerates. Writes are asynchronous: the main thread copies arrays, and one background thread builds the palette, compresses and writes a temp file that is then moved into place. A pending map guarantees a lookup always finds a chunk either in memory or on disk. A file that cannot be read is moved to `.bad` instead of being overwritten. A world folder is held by `session.lock`, so a second session cannot open it.

## Launch flow

The game boots to a main menu (worlds list with PLAY, EDIT, DELETE, CREATE; multiplayer; character; settings). PLAY and CREATE never block in the click: the work is deferred to the next update behind a loading screen, and the world streams in during a loading phase before it is ever rendered. SAVE & QUIT presents a saving frame and tears the world down on the next update.

## Multiplayer

A dedicated server (`OpenGLTest.Server`) loads content headlessly and runs a server-mode `World`. The game can host as well: **HOST** in the multiplayer menu opens a saved or new world on a port, with UPnP if you want it, runs the same server in process, and connects to it as an ordinary client. **CLOSE SERVER** in the pause menu saves the world and stops it. The wire protocol is length-prefixed frames over TCP; a protocol version in both hellos must match.

- **The client predicts, the server answers.** A client never writes a cell: every world action is an intent with a sequence id that the server replays through the singleplayer rules. Predictions are staged and then corrected by the authoritative cells.
- **Server-owned state**: each player's inventory, health, mana and status are owned by the server and mirrored to clients.
- **Validation**: movement is clamped to a speed cap, illegal moves are rubberbanded with numbered corrections, and edit, attack and cast rates are limited.
- **Streaming**: chunks load around every connected player. The far LOD is built by the server per request and streamed as finished vertices.
- **Creative** is a per-player permission, off by default.
- **Groups** of players share quest progress and marked places.
- Every new feature has to work in multiplayer: it runs on the authoritative side and reaches every client.
- Known gaps: there is no authentication or encryption. Players are known by name alone, so whoever joins under a name gets that name's inventory and rights.

## World sources

Where a world's terrain comes from is one seam, `IWorldSource`: the default generates from the seed, and an imported source supplies pre-built columns and chunks from a map folder with worldgen as the fallback outside it.
