---
name: functional-tests
description: Rules and recipes for writing xUnit tests in CSVoxelEngine (OpenGLTest.Tests) - what is worth asserting, the banned constant-pinning patterns with rewrites, and the headless TestContent fixture. Use before adding or reviewing any test.
---

# Functional tests for CSVoxelEngine

Tests live in `OpenGLTest.Tests/` (headless, no window). Run the classes you need:

```
dotnet test OpenGLTest.Tests/VoxelEngine.Tests.csproj -c Release --filter "FullyQualifiedName~ChunkSaveStoreTests"
```

(The code needs the .NET 10 SDK, the system `dotnet`; the 9.0.100 in `~/.dotnet` cannot compile it. Release only.) There is no CI.

## When to add a test
**The user's rule (2026-12-27): only critical and important things get a test.** Most changes need none. The tests had grown to over a third of all the code and slowed every build. Write one only where a bug it catches would really hurt:

- lost, duplicated or wrongly spent items; a save or an old world that breaks
- client and server disagreeing, a server that trusts a client, a frame that can crash a peer
- worldgen that depends on the order chunks load in, or leaves a seam between them
- a crash, a race, a leak; a player stuck or trapped
- content nobody can reach; the one core rule a feature stands on

Looks, layout, texts, numbers, animation curves, small side details and a second test of a rule another test already holds get none, even when they do state a rule: check those by running the game (`visual-verify`). One test per rule, at the level where the rule lives; do not repeat it in the manager, the world and the loopback. If the only thing you could assert is a number you just typed in a JSON file, write no test. Prefer extending an existing file to adding one: files and lines cost build time too.

## How long a test may take
Well under a second; a class a few seconds at most. A slower one needs a reason in its summary and `[Trait("Category", "Slow")]`. To keep it fast:

- Step simulation by hand (`Update(dt)`, `Tick()`); never sleep or wait on the clock. Wait on a condition with a deadline only for real sockets and threads.
- Scan the few sites that matter, not an area: ask the site query for one real site and check its chunks. One or two seeds, not five.
- Build costly read-only things (a generated site, a compiled blueprint) once per class, in a static `Lazy` or a class fixture.
- Join the `Worldgen seed` collection only when the test calls `WorldSeed.Apply`, builds a `World` or reads worldgen: its classes run one after another. Everything else runs in parallel.

## Ban list - never assert these
Each row is a test that fails on harmless tuning and proves nothing.

| Banned | Why | Write instead |
|---|---|---|
| `Assert.Equal(5, block.Hardness)` / any JSON literal | pins content, not behavior | assert the *relation*: harder block takes more hits, `HardnessOf` is monotone in thickness, a tool tier gate admits/refuses |
| `Assert.Equal(1, inventory holds one converter)` / starting-stock or seed counts | pins a data choice | assert the rule that produces it (e.g. "a new survival world starts with `Inventory.Empty`") only if that IS the rule |
| exact ml / damage / cooldown figures from content | retuning breaks it | conservation: a cast melts back into exactly what it took (`MetalworksRecipeTests`); damage ordering; "result > 0 and <= cap" |
| layout pixel numbers (button x/y, panel widths) | pins layout | assert hit-testing: every button's center `HitAt`s that button, rows do not overlap, scroll clamps |
| a config constant (`StreamingConfig.ChunkRadius == 16`) | tautology | assert the invariant the constant must satisfy (`DesertAndSnowAreNeverNearAndTheDryCorridorIsSteppeOrTundra`) |
| "does not throw" with no assertion on the result | proves nothing | assert the output |

Rewrite rule of thumb: ask "what bug would make this fail?" If the answer is "someone retuned a value", delete it.

## Fixture and idioms
- `Support/TestContent.cs` loads content headlessly (`ContentRegistry.Load` + `TextureAtlas.RegisterTilesWithoutUpload` + `ContentRegistry.BakeModels`). Reuse it; do not hand-build content.
- Worldgen needs no GL: `new Chunk(null!, pos, generateBlockData: true)` then `GetLocalBlock`. Worldgen is seeded through `WorldSeed`; tests use `WorldSeed.Default`. Never call `WorldSeed.Apply` while a World is live.
- Name the test after the rule (`NoRiverChannelCrossesAnElevatedPond`), not the method under test.
- Mesh tests: compare the greedy and non-greedy outputs (`GenerateMeshData(manager, greedy: false)` is the seam; see `GreedyMeshingTests`).
- GL-free twins exist for shader math (`SkyPalette`, `Tonemap`, `LightTint`, `ContactAo`, `SurfaceFresnel`): test the twin, and keep the shader in step (see the `shader-sync` skill).
- Existing area-specific test files (`ContentTests`, `ChunkSaveStoreTests`, `ServerWorldTests`, ...) are the place to extend; add a new file only for a new area.

## Before finishing
Run the test classes you added or touched, once, when the work is done: `dotnet test OpenGLTest.Tests/VoxelEngine.Tests.csproj -c Release --filter "FullyQualifiedName~MyTests|FullyQualifiedName~OtherTests"`. The full suite is for merges and for when the user asks (`python tools/test.py --full` runs it split over processes). Report the real pass/fail counts, and never claim "tests pass" without having run them.
