# Testing and visual checks

## xUnit tests

```powershell
dotnet test OpenGLTest.Tests/VoxelEngine.Tests.csproj -c Release
```

The tests are headless (no window). Write few of them, and only for what matters: lost or duplicated items, broken saves, client and server disagreeing, worldgen seams, races, a stuck player, content out of reach, the one core rule of a feature. Most changes need none. A test must never assert a constant, a layout number, a content literal or a starting-stock count.

## Scripted visual scenarios

Set `VOXEL_SCRIPT` to a scenario JSON (see `OpenGLTest/visual-examples/`) to run a scripted visual test. Steps (`teleport`, `look`, `wait`, `walk`, `mine`, `place`, `fly`, `give`, `spawn`, `grow`, `cast`, `screenshot` and more) drive the real update functions and save numbered PNGs to `visual/<name>/`. Many scenarios want `VOXEL_TIME=147` (noon) for stable lighting.

Other developer variables: `VOXEL_SPAWN` (`x,y,z`), `VOXEL_LOOK` (`yaw,pitch`), `VOXEL_TIME` (seconds added to the lighting clock), `VOXEL_SEED`, `VOXEL_RENDERER=vulkan` (check every rendering change with it too) and `VOXEL_DEBUG=1`. The spawn, look and script overrides skip the menu and run a storeless world.

## Debug overlay

`X` toggles the debug line and the frame profiler overlay, which shows each section's average and worst cost over the last second and the CPU against GPU time. Measure only in Release.

## DevStudio

```powershell
dotnet run --project OpenGLTest.DevStudio -c Release
```

Its ITEMS tab previews held items and every player animation on a timeline with scrubbing, its ENTITIES tab previews each mob's clips, its MACHINES tab runs machines, its TREES tab grows any species step by step, and it edits the quest graphs. Use it first for any animation or model change. Scripted captures use `DEV_STUDIO_SELECT`, `DEV_STUDIO_ANIM`, `DEV_STUDIO_SHOT` and related variables.
