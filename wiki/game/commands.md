# Commands

Open the chat with `Enter`, or with `/` to start a command. `Tab` completes names. In singleplayer every command is yours; on
a server all but `/help` and `/seed` are for operators.

`<...>` must be given and `[...]` may be left out. In coordinates `~` means where you are, so `~ ~10 ~` is ten blocks up.
A *target* is a player's name.

| Command | What it does |
|---|---|
| `/help [command]` | Lists the commands, or explains one |
| `/seed` | Shows the world's seed |

## Players

| Command | What it does |
|---|---|
| `/tp <x y z>`, `/tp <target>` | Teleports you (also `/teleport`) |
| `/tp <target> <x y z>`, `/tp <target> <destination>` | Teleports another player to a spot or to a player |
| `/give <item> [count] [target]` | Gives an item |
| `/gamemode survival\|creative [target]` | Changes the game mode |
| `/fly [on\|off] [target]` | Turns flight on or off |
| `/kill [target]` | Kills a player |

## The world

| Command | What it does |
|---|---|
| `/time dawn\|sunrise\|morning\|noon\|day\|dusk\|sunset\|night\|midnight` | Jumps to a time of day |
| `/time set <seconds>`, `/time add <seconds>` | Sets the clock, or moves it on |
| `/weather clear\|overcast\|rain\|snow\|storm [seconds]` | Changes the weather |
| `/mist <0..1>\|clear\|auto` | Sets the mist |
| `/firespread [on\|off]` | Whether fire spreads |
| `/locate <place>` | Finds the nearest place of a kind |
| `/conquer lost_garden` | Marks a Lost Garden as beaten |

`/locate` knows `tower`, `volcano`, `pyramid`, `lost_garden`, `den` (or `spider_den`), `igloo`, `ent`, `underground_jungle`, `jungle_shrine`, `outpost`, `railway`, `oil`, `salt_flat`, `quicksand`, `deep_mud`, `beach`,
`shipwreck`, `basalt_ruin`, `sky_home`, `sky_hamlet`, `sky_cave`, `sky_waterfall`, `hollow_island`,
`hanging_grove`, `hanging_platform` and `waystone_terrace`.

## Creatures

| Command | What it does |
|---|---|
| `/spawn <entity> [x y z]` | Spawns a creature (also `/summon`) |
| `/killmobs all\|<radius>\|<entity> [radius]` | Removes creatures (also `/butcher`) |
| `/tamed summon` | Brings all your tame animals to you |

## Servers

| Command | What it does |
|---|---|
| `/op <player>`, `/deop <player>` | Makes a player an operator, or takes it back |
| `/say <message>` | Speaks to everyone as the server |
| `/stop` | Saves and stops the server (its terminal only; also `/quit`) |
