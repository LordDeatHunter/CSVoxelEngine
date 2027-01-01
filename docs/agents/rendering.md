# Rendering: water, linear lighting, fog and sky, screen-space and surface effects

Water rendering, linear lighting (SH-10), fog, stars, moon, aurora, godrays, contact AO and every per-tile shader term. Shader twins that must change together: see the `shader-sync` skill.

**The Vulkan renderer.** The Renderer setting (or `VOXEL_RENDERER=vulkan`) runs the same renderers and the same shader files on
Vulkan 1.3. There is no second set of passes: Silk's `GL` object is built over our own function table
(`Graphics/Vulkan/EntryPoints/`, one static function per GL call the game makes, found by its name), and those functions
record Vulkan commands. So a new pass is written once, against `GL`, with these consequences:
- **A GL function, enum or format the game did not use before** needs its entry in the backend too. A missing one throws
  `VulkanException` naming it on first use; `EntryPointTests` finds a missing function without running the game.
- **Shaders stay OpenGL GLSL.** `Shaders/GlslTranslator` rewrites them (plain uniforms into two std140 blocks, values and arrays, bindings and
  locations by name, the clip depth) and shaderc compiles them; `GlslTranslatorTests` compiles every file. It refuses uniform
  blocks and uniform initializers. Storage buffers need an explicit binding under 16. A draw copies its
  program's whole value block (about 1 KB for the world program), so per-draw uniforms should stay plain values and big
  per-frame tables arrays.
- **Buffers filled every frame** (`DynamicDraw`, `StreamDraw`) get fresh memory when the GPU still reads the old, so an update
  must start at offset 0 and hold everything the draws after it read; one that does not throws.
- **Rows keep GL's order**: row 0 of every image is the bottom one, as in GL, and only `WindowTarget`'s final copy flips.
- **Pipelines.** Vulkan compiles a program again per blend mode, color mask, target format and vertex layout, up to about
  0.6 s for the world shaders when the driver has never seen them. `GraphicsPipelines.Warm` therefore builds, on worker
  threads as each program links, what earlier runs drew with (`PipelineArchive`), or two likely setups on a first run. The
  compiled shaders, that list and the driver's pipeline cache sit in `%LOCALAPPDATA%/CSVoxelEngine/vulkan-cache`, which is
  always safe to delete.
- **GPU memory.** An OpenGL driver moves memory out of a full card by itself; here `VulkanMemory` has to. A sparse page comes
  from the card while the budget the system gives us (`VK_EXT_memory_budget`, less than the card's size: other programs share it)
  has room, then from the memory the card shares with the system if the driver allows sparse pages there (NVIDIA's does not), then
  from the card past the budget, until it refuses. Only the near chunks go that far: the far LOD's pool grows while the budget
  has room (`MayGrow`, `HasSpare`). While the card is short (`IsShort`), `RenderManager.RelieveMemory`
  has the geometry pools give back their unused end once a second (`ChunkGeometryPool.Trim`, `SparsePages`). When nothing is
  left, `TryMakeRoom` says no, the chunk or region keeps the mesh it shows and waits, and the far LOD ends nearer
  (`LodManager.ShedFarthest`, `LodReach`) until it fits. When that is not enough either, the nearest chunks show and the farthest go without a mesh
  (`Chunks/Meshing/MeshShortage`). `VOXEL_GPU_MEMORY=<card MB>[,<shared MB>]` pretends there is no more than that, and
  `VOXEL_DEBUG=1` logs a `gpu-memory` line a second.
- Passes begin at their first draw and clears fold into them (`RenderPasses`); a pass that samples the image it renders to
  (the soft water edge) goes through `FeedbackLoops`. DevStudio always runs on OpenGL.

**Water rendering** lives in the shared world shader plus two extra passes, the planar mirror (`ReflectionPass.RenderReflection`) and the scene copy. Just before `TerrainPasses.RenderWorldTranslucent` draws, `RenderTargets.CopyScene` snapshots the HDR scene target's color and depth (see "Linear lighting" below; the color copy is `Rgba16f`, like the reflection mirror) into two textures on units 3 and 4 (`CopyTexSubImage2D` from the bound HDR FBO — the water pass depth-tests while sampling, so it cannot read the target directly), skipped while the last sight query saw no water pixel (`WaterSight`, dry eye only; `uWaterSceneStale` then keeps near water to its far look for the frames its first pixels show); the water fragment then composes its own look out of them: a refracted lookup offset along the analytic wave normal, Beer-Lambert absorption over the water's measured thickness (`WaterAbsorb`) plus in-scattered `WaterScatter`, and a Schlick fresnel mix into the planar reflection. Where that view-ray depth thins below `WaterFoamWidthBlocks` (a wall, a bank, a thin trickle) a pale **shore foam** band is mixed over the composed surface in linear light, lit by the shared opaque `light` term and fogged with it, broken up by a value-noise field the ripple phases jiggle and `FlowFoam` (the same two-phase flow map) carries downstream; top faces only, never from below or with the eye submerged, faded out by 160 blocks. The width must stay under a full cell's surface less the swell, so open water over a block floor never foams; being screen-space, only contacts the depth copy sees foam (the camera-facing side of a block; a wall seen straight down shows none). `visual-examples/water-foam.json` frames liquid shores at `VOXEL_TIME` 360 and 147. Flowing water carries its baked flow into that normal (`FlowWaveNormal`: a bounded two-phase flow map that scrolls the ripples downstream and stretches them along the flow, identical to `WaveNormal` when the flow is zero), and falling side faces add fast vertical streaks; generated rivers and lakes are all source cells, so they bake no flow and stay still until the simulation makes them flow (`visual-examples/flow-water.json`, `VOXEL_TIME=147`, pours some). The mirror plane itself is the single `RenderManager.WaterPlaneY` at sea level, so a lake whose surface stands above it reflects against that plane rather than its own - an accepted approximation, since only one plane can be mirrored per frame. Seen from below — decided per fragment from the face normal (`fromBehind` in `test-fragment.glsl`), never from the sea plane, since a pond stands above it — the surface is a softened Snell window (see "The view from under water" below): the same scene copy shows through it distorted by the wave normal, the inside fresnel is kept only in part past the critical angle and mixes in a screen-space mirror of the water body below, and the planar mirror is never sampled from that side; `ReflectionReuse.MirrorApplies` also skips rendering it whenever `Camera.IsEyeInWater`, and the sky dome (`SkyRenderer`) and the sun disc stay dry in water (lava still fades the dome via `FrameLighting.SkyTintAmount`, eased through its `_lavaT`) so the window shows real sky. World, cloud and sky fog share `SkySample`, duplicated verbatim in `sky-fragment.glsl`, `test-fragment.glsl` and `cloud-fragment.glsl`, with `SkyPalette.Sample` as the tested C# reference, so change all four together. The dome is a vertical gradient: `SkyPalette.Compute` mixes the `SkyConfig` night and day colors by the dayness, separately for the zenith (`DaySkyZenith`, a deep blue) and the horizon (`DaySkyHorizon`, paler), then pulls each toward the dusk orange (`SkyDuskMix` at the horizon, the smaller `SkyDuskZenithMix` overhead, so the sky above stays blue at sunset); `SkySample` blends horizon to zenith over `SkyHorizonBand` of view elevation and is the same at every azimuth apart from the sunset glow. `SkyHazeStrength` is 0, so a fully fogged fragment is exactly the horizon color. The reflection pass now also draws the sun disc and the cloud layer into the mirror, and both it and the scene copies are skipped whenever `TerrainPasses.CullWater` (one frustum pass a frame, feeding the water pass its draw lists) found no water on screen — glass shares the translucent mesh, so `Chunk.HasWaterMesh` is the flag that decides, not `HasTranslucentMesh`. Oil and lava draw their own surfaces and never sample the mirror, so the mirror keys on `Chunk.HasMirrorMesh` (`ChunkMeshData.HasMirror`: a fluid quad of a `BlockType.IsWater` fluid; `TerrainPasses.NearMirrorVisible`) while the scene copies still run for any near fluid (oil's brown edge reads the depth behind it): an oil pool alone in view cost about 0.7 ms a frame before the split, about 0.25 ms after (`MeshingTests`). The frustum only says water *could* show, so the mirror also needs a pixel of it to have survived the depth test lately: `TerrainPasses` brackets the translucent chunk and the nearer LOD water draws (the sheets wholly past `WaterFancyFarBlocks` never sample the mirror, so they draw before it) with an any-samples-passed query (a ring of `ChunkDrawBatch.Slots + 2`, drained oldest first in `CullWater` without ever waiting) and the GL-free `WaterSight` keeps the rules (visible until a query lands, the latest answer of the current epoch wins, a frame without near water or a world teardown starts a new epoch so an older answer cannot hide water). While it says hidden the mirror is skipped with `uWaterSsrMode` 2, so water coming into view during the few frames its answer takes still reflects something; glass shares the query and only keeps the mirror alive. A pond under a jungle canopy otherwise re-rendered the whole world (21-34 ms on a T1000) every frame for zero visible pixels (PERF F26). The scene copy stays on the frustum gate: a stale copy would refract the wrong frame. In the temporal reuse, a rigged mob shorter than `WaterRenderConfig.ReflectionStirMinBodyHeight` (critters, rats, bats) is drawn in the mirror but left out of the entity-motion signal (`ReflectionReuse.StirsMirror`), since a meadow's butterflies otherwise forced a refresh every frame. The mirror's opaque chunk and LOD lists skip anything whose top (`Chunk.WorldMax.Y`, `LodRegion.YMax`) plus `ReflectionCull.TopMarginBlocks` (a multiblock's overhang, two blocks for the 3x3x3 furnace, plus the shader's sway and wave lift) lies below the plane, since its clip would discard every fragment. Opaque faces that look into water are flagged by the mesher in bit 3 of `Vertex.Normal` (bits 0-2 stay the face index, bit 5 is the leaf-sway flag, bits 6-7 the low bits of the block-light tint code) and get the caustic net (see "Caustics" below); bit 4 is the biome-tint flag (see "Biome-tinted grass and leaves" below). The world fragment darkens a submerged face's albedo by `WetDarken` once, before the light multiply, and only at or below that face's own baked surface (`step(fWorldPos.y, fWaterSurfaceY)`; the caustics stop at the same line), so a dry face beside water — a beach top, a bank wall over the waterline — is never darkened or tinted; ore tiles (a non-zero `material.metallic`) are excluded. `SurfaceFresnel` is the GL-free twin (`Schlick`, `WetWeight`). While the eye is submerged, `UnderwaterRaysRenderer` adds one full-screen ray-march for sun shafts, composited in display space (the upsample reads the HDR target it draws into, adds the shafts to the encoded scene with the pre-SH-10 sRGB sun color and strength, clips at 1 and decodes), since the same add in linear light lost the glare toward the sun. Both measure depth from the **local** water surface, never the sea plane: the caustics from the surface baked into each submerged face's vertex (`Vertex.WaterSurface`, read as `fWaterSurfaceY`), the rays from `Camera.EyeWaterSurfaceY` (`ChunkManager.GetFluidColumnTopGlobal` over the eye's column), so a pond above sea level gets both — only the planar mirror still uses the sea plane. The rays are why the shadow map keeps rendering underwater (`FrameLighting.ShadowStrengthDry`, the strength before the underwater fade) even though the world diffuse no longer uses it. **Depth convention**: `Camera.GetProjectionMatrix` comes from `System.Numerics`, which is Direct3D-style (clip depth 0..1), so window depth is *not* the GL -1..1 mapping — never write a near/far linearization. Reconstruct a world position by inverting the very matrix that wrote the depth (`uInvViewProj`), and compare raw depth values directly for "which is nearer". **Splash ripples** are part of that normal, not a draw of their own: on a top face inside the fancy band the fragment adds `RippleGradient(fWorldPos)` to the wave normal's slope before anything reads it, so the mirror lookup, the refraction offset, the fresnel, the sun highlight and the glitter all bend with the rings. `RippleGradient` sums, over `uRippleCount` ripples (`uRippleShape` = center x, surface y, center z, leading edge radius; `uRippleWave` = peak slope, wavelength, seed, phase; `MaxRipples` 16 == `ParticleConfig.RippleShaded`), the radial slope `RippleSlopeAt` of a wave packet trailing the leading edge (`RippleEnvelope`; `uRippleTrain` = train length, lead, rise, chirp from `ParticleConfig`, set once by `RippleUniforms.Init`; GL-free twin `RippleWave`), skipping a ripple whose reach or level (`uRippleLevel`) the fragment is outside of, so a count of 0 costs nothing. `RippleField.Pack` (called from `Program.OnRender` before `BeginFrame`) keeps the ripples nearest the eye and `RippleUniforms.Apply` (from `ApplyFrameUniformsTo`) uploads them to both world programs; the far cheap path and side faces take none. See "Animation" for the ripple rule itself (`WaterRipple`). `visual-examples/water.json` (run it with `VOXEL_TIME=360`) frames the shallows, the grazing surface, deep water from height and the underwater shots, including the surface seen from below in the sea and in a pond above sea level (a liquid one — a frozen pond has an ice lid, not a water top face).

**Caustics.** The net of sunlight the water focuses on what lies below it, never on its surface. `Caustics` in
`test-fragment.glsl` reads it from the alpha of the water tile's own sheet (`uWaterLayer`; `tools/generate-fluid-textures.py`, `NET`:
128 none, 255 a knot): two layers of Worley cells that drift through each other, five tones, 32 frames, plus a slow drift in
whole texels. A submerged face's fragment is snapped to the face's own texels and followed back up along the sun to its
baked water surface, so the net is crisp on floors and walls alike and lines up between them. It needs direct sun (shadow map,
cloud shadow), fades with depth and past 48 blocks, is a little weaker from above than with the eye under water, and is off with
`uWaterCausticStrength` 0 (the Water Caustics setting; the low preset). Its brightness beyond that setting is a factor in the
shader, so a saved setting does not hide a retune. One texel read. `visual-examples/fluid-textures.json` films it (`lake-eye`,
`bed-*`, `deep`).

**The view from under water.** A submerged eye must still read the world above, so the underside of
the surface is not the physical Snell window (a full mirror past ~48.6 degrees, which left a swimmer a
flat sheet of fog). Four parts, all in `test-fragment.glsl` unless noted:
- *Path-aware fog* (`WetShare`, twin `UnderwaterPath.WetShare`): the wet fog is the water between the
  eye and what it sees, so an opaque fragment above the eye's water surface (`uEyeSurfaceY`, from
  `Camera.EyeWaterSurfaceY`) takes none of it: the surface fragment drawn over it charges the wet part
  at its own distance, and the fragment itself fogs only its dry part by the dry range (`uDryFog`,
  `FrameLighting.DryFogNear/Far`) toward `SkySample`. The hand-over rises over the first block above
  the surface, so an ice lid or a bank's lip with no water face over it still fogs. Water fragments
  always take the full distance. Entities, particles and overlays above the surface still fog by the
  plain wet range (their own shaders).
- *Clouds* are drawn **before** the water pass while the eye is in water (`WorldRenderer.RenderClouds`
  twice a frame, `SkyPasses.RenderClouds(camera, beforeWater)` draws on one of them), fogged by the dry
  range, so the scene copy the underside shows holds them; never from inside lava.
- *The underside* (`fromBehind`): the inside fresnel is scaled by `uWaterUnderMirror`
  (`WaterRenderConfig.WaterUnderMirror`), so past the critical angle the surface is the world above
  with `WaterSsr` marching the reflected ray down for the seabed (a miss is `WetFogColor` that way);
  the transmitted scene takes a blue cast and a little haze (`uWaterUnderHaze`), and the refraction
  offset shrinks past the critical angle (`uWaterUnderGrazeRefract`), where the full window offset
  tore the far shore into ribbons.
- *Ocean fog* (`OpenWater`): `Camera.UpdateEyeWaterSurface` probes 8 directions at
  `OpenWaterProbeRadii` for water at the eye's surface level; `OpenWater.Amount` of that share (0 a
  pond, a river, a cave pool; 1 a sea) is eased in `FrameLighting` (snapped on a fresh dive) and
  lengthens the wet fog to `OceanFogFarBlocks`, pulls its color to `OceanFogColor` and, as
  `uOpenWater`, shades it by the view direction in `WetFogColor` (`OpenWater.FogShade`: darker
  looking down, brighter looking up). A small body keeps the close plain fog.
The sky dome stays dry above the horizon, but below it a submerged eye can only be looking at open
water, so `sky-fragment.glsl` fades the dome under the horizon to the level-ray fog color
(`uSkyWaterBelow`, `FrameLighting.SkyWaterBelow`): that is what shows past the edge of the drawn
seabed. `visual-examples/underwater-view.json` (`VOXEL_TIME=147`) frames the sea level in four
directions, up and down, and a pond.

**Underwater ambience.** `Particles/UnderwaterAmbience` (run from `AmbientEffects.UpdateBubbles`, so never on a
server) fills the water around a submerged eye through the bubble billboards (`BubbleProfile`: `Exhale`,
`Vent`, `Mote`): marine snow, faint sinking motes spawned in a box around the eye at a rate scaled by
`Camera.EyeOpenWater` (none in a pond), and vents, one hashed column per `ParticleConfig.VentCellBlocks` cell
at `VentChance` (a pure hash of cell and seed, `TryGetVent`), each in reach letting a stream of faster,
longer-lived bubbles off the first solid cell under the water there. Cosmetic: no block, no wire.

**Deep-water darkness.** The underwater fog darkens and loses red the deeper the eye is below its
own water surface: `RenderManager.BeginFrame` reads the depth as `Camera.EyeWaterSurfaceY` minus the
eye (`RenderEye`) while the eye is in water and not lava, and `ApplyFrameUniformsTo` uploads
`DeepWaterFog.Dim(depth)` (eased in with the underwater tint, zero in lava) as `uDeepWaterDim`. The
world fragment multiplies the wet fog color by `1 - uDeepWaterDim` (`WetFogColor`) in the fog mix, and
the underside mirror's miss color (which stands in for the open water below) the same way.
The curve is `DeepWaterFogMaxDim * (1 - exp(-loss * depth / DeepWaterFogScaleBlocks))` per channel
with `DeepWaterFogLoss` ordered red first, so it is zero at the surface, never decreasing, takes red
first and never goes pitch black. `visual-examples/deep-water.json`
(`VOXEL_TIME=147`) frames the warm sea at 1.5, 5.5 and 9 blocks down and a frozen deep basin at 3 and
26.

**Sun on fluids.** Water and oil mirror the sun as a small disc with a crisp edge (`SunOnFluid`, `uFluidSun`), broken into shards by
fine ripples that only this term sees (`SunRippleSlope`, `uFluidSunRipple`: water, oil; oil's run at half speed). Never a wide
soft lobe: the swells are far longer than a pool, so it smears into one matte patch. Far off, the edge softens with the pixel's
size so the shards melt into a path instead of shimmering. Constants `SurfaceShadingConfig.FluidSun*`, `WaterSunRipple`,
`OilSunRipple`. `visual-examples/fluid-sun.json` (`VOXEL_TIME=147`) looks at the sun's image in small pools and a lake.

**Sun glitter.** On top of the water's mirrored sun (`waterSpec`) the fancy water path adds
hashed sparkles along the sun's reflection path (`WaterGlitterAt`): the water plane is cut into
`WaterGlitterCellsPerBlock` cells per block, a `WaterGlitterDensity` share of which carry a tiny facet
tilted up to `WaterGlitterTiltRadians` off the wave normal (`Pcg3d`, like the snow glint), and a facet
mirrors the sun through a narrow lobe on the eye/sun half vector, so the sparkles gather where the
waves already face it. The light is a small round point at a hashed spot in its cell, each cell
re-rolls its facet `WaterGlitterRate` times a second on its own phase and fades in and out within each
roll, so they dance without popping; added as `WaterGlitterStrength` times the direct sun, gated by
the shadow and skylight, a risen sun and a fade between `WaterGlitterFadeNearBlocks` and
`WaterGlitterFadeFarBlocks`, top faces only, never from below (`fromBehind`) nor with the eye
underwater. `WaterGlitter` is the GL-free twin (`Sparkle`, `Life`, `Spot`, `Gate`); `uWaterGlitter` 0 switches it off. `visual-examples/water-glitter.json`
(`VOXEL_TIME=360`) frames the reflection path over the warm sea twice 0.3 s apart, away from the sun
and from below.

**Linear lighting (SH-10).** The world is lit in linear light and rendered into the HDR scene
target `RenderTargets` owns — an `RGBA16F` color texture plus a sampleable `DepthComponent24`
depth texture (`RenderTargets.CreateHdrTarget`, which also builds `HdrColorOnlyFbo` over the color
alone for the contact-AO pass; recreated with the viewport like the reflection, scene-copy and
rays targets). `RenderManager.BeginFrame` binds and clears it, and **every mid-frame restore goes
back to it, never to framebuffer 0** (`RenderTargets.BindSceneTarget` at the tails of
`ShadowPass.RenderShadows` and `ReflectionPass.RenderReflection`, the `Create*Target` recreate
paths, the `UnderwaterRaysRenderer` composite); only `CreateHdrTarget`/`DeleteHdrTarget`,
`ScreenPasses.RenderPostProcess` and the world-less `UiPasses.RenderMenuFrame` bind 0. Color textures sampled
before the tonemap are uploaded as `SRGB8_ALPHA8` (the `srgb` flag on `TextureLoader` and
`TextureAtlas.Build`: the block atlas, `ItemMeshCache`, skins, sun, break progress, bubbles, the
world healthbar hearts) so the sampler decodes them; the material/normal atlas is data and stays
plain `Rgba`, and so do UI-only textures (font, the crosshair and HUD hearts `HudRenderer` loads, `UIRenderer`'s own item icons).
CPU colors are authored in sRGB and go through `ColorSpace.SrgbToLinear` where they are computed
or uploaded (the sun, ambient and sky palette in `FrameLighting.SetLighting`, torch, point lights,
water scatter, molten tints, selection outline); the selection *face* highlight is the one overlay
mixed in display space instead (`selection-fragment.glsl`'s `uDisplayMix`: it reads the HDR target
it draws into after a `glTextureBarrier`, blend off), since a linear 15% blend turned any dark
targeted face into a flat gray, and the cloud layer does the same (`cloud-fragment.glsl` lights,
fogs and mixes in display space over the target it reads through `RenderManager.SceneReadUnit`,
the HDR target or the mirror; the depth pre-pass lets one surface per pixel through), since a
linear blend left the clouds opaque, cream slabs; the block-light colors are the exception that is
uploaded pre-linearized: `BlockLightPalette.Linear` goes up once per frame as the
`uBlockLightPalette[8]` array, `test-vertex.glsl` decodes each chunk vertex's tint code into the
smooth `fBlockTint` (mirroring `LightTint.Decode`), the plain (entity) path reads
`uBlockLightPalette[uEntityTint]`, and the fragment's torch term is `fBlockTint * pow(...)` in
place of the old single `uTorchColor`; a GLSL constant that stands for one is written as its
decoded value with the sRGB original in a comment. At the end of `WorldRenderer.Render` the `postPass`
section calls `ScreenPasses.RenderPostProcess`, which binds framebuffer 0 and runs
`PostProcessRenderer` (`post-fragment.glsl`): exposure (`LightingConfig.TonemapExposure`),
a per-channel clamp to 0..1 (what the old 8-bit target did, so snow and white sand clip to white
rather than staying cream; `Tonemap.cs` is its tested C# twin), the exact sRGB encode, the display grade (see
"Display grade" below) and the frame's one half-LSB dither. FXAA (SH-9) runs unconditionally inside the same pass, on display-space
(tonemapped, encoded) taps filtered by hand from `texelFetch`, before the dither (knobs
`PostProcessConfig.Fxaa*`; its contrast early-out keeps it near 1 ms at 1080p). The UI draws
after it, straight into the gamma default framebuffer, so text and icons stay crisp and HUD
colors stay display-space; the two textures it shares with the world (the atlas and the item
meshes) are re-encoded in `ui-fragment.glsl` behind `uSrgbTex` (`UIRenderer`'s `atlasIsSrgb`
constructor flag, `ItemMeshCache.IsSrgb`), so icons write the same bytes as before.
`visual-examples/linear-lighting.json` (run at `VOXEL_TIME` 147 day, 1014 sunset and 1494 night) frames the surface,
the Snell window, the lava cave with and without the HUD and a high LOD/fog vista for comparing a
lighting change against earlier shots.

**Render scale.** Every world and screen pass draws at the render size (`RenderTargets.ViewportSize`): the window's
(`RenderTargets.OutputSize`) times the Render Scale option (`GameSettings.RenderScale`, levels in `Settings/RenderScales`),
which `RenderManager.BeginFrame` puts into effect before the frame's first draw (`RenderScaler`; a new size recreates the
HDR, scene-copy, rays and mirror targets, so the mirror shrinks with it). At 100% the post pass writes the window as it
always did. Below it the post pass (tonemap, FXAA, dither) resolves into an `RGBA8` image at the render size
(`RenderTargets.UpscaleFbo`) and `UpscaleRenderer` (`upscale-fragment.glsl`) stretches that over the window with a
hardware bilinear tap plus AMD-style contrast-adaptive sharpening over the four neighbors one source texel away
(`PostProcessConfig.UpscaleSharpness`); the HUD then draws at the window's size, so text and icons stay sharp. Auto
(`AutoRenderScale`, GL-free) is fed each timed frame's GPU time (the sum of `GpuPassTimer`'s pass ranges, one frame in
`GpuTimingIdleInterval` while the overlay is down) against the frame budget (the Max FPS cap, else
`AutoRenderScaleTargetFps`): over budget it steps down at once by what the pixel count says it must, under
`AutoRenderScaleRaiseShare` of it it climbs one step a window, in 0.05 steps from 50% to 100%, and it drops the window
right after a change. It reads GPU time, so a CPU-bound frame (whose passes the GPU rarely waits inside) does not drag it down.

**World fog** is a blend of two squared linear ramps from `FogNear` toward `SkySample` in the view direction
(`FogAmount` in `test-fragment.glsl`, twin `DistanceFog`): `LightingConfig.FogHazeShare` of it ends at `HazeFar`, the range of the
shortest far distance, so what lies between keeps its depth, and the rest at `FogFar`, where it is exactly the sky and the LOD edge stays
seamless. The clouds fog by the haze range alone, since their field ends there. `FogFar` of the clear air, the
overcast and the sky's haze grows with the Far Distance option (`FarDistances.FogScale`, 1 at 2048 blocks); mist, caves, hell and
water keep theirs. In dry air it is
mixed in **display space** (`test-fragment.glsl` encodes the fragment, clamped to 1, and the fog
color, mixes, and decodes), because the same mix in linear light reads visibly hazier than the
pre-SH-10 look; underwater and in lava it stays the linear mix toward `uFogColor`, and the two are
blended by `uFogWet` rather than branched so the transition never pops. Cloud fog is display
space too (see the cloud layer above); particle and healthbar fogs are still linear.

**Stars.** The night dome adds a star field in `sky-fragment.glsl`'s `main` only, after
`SkySample`, so the fog and `SkySample`'s three twins never see it. Stars live on a grid over the
sphere of directions (cube face, equi-angular warp, `StarCellsPerFace`² cells, each cell's chance
scaled by its solid angle), one star per cell kept `StarField.CellMargin` clear of the edges, drawn
as a pixel-sized gaussian (`fwidth` of the view ray), so they never swim as the view turns. They turn with the sky
instead: the grid is read in star space, the world direction turned by -`DayCycle.OrbitAngle` about +Z (`uStarTurn`,
twin `StarField.ToStarSpace`), the sun's own orbit run backward, so the sun and the moon opposite it keep their
place among the stars while the whole field rises and sets once a day. Each
star twinkles smoothly on its own rate and phase hashed from its cell (`StarField.Twinkle`, the
`uStarTime` clock wrapped hourly). Visibility fades over dusk
and dawn by the sun's elevation (`StarField.Visibility`), out into the horizon haze and around the
sun. Clouds hide them: the dome samples the cloud-shadow map (unit 8) cell by cell along each view
ray (`CloudCoverAlongRay`), since the drawn clouds alone cover at their opacity. The mirror pass
redraws the dome, so the stars reflect, and the Snell window shows them. GL-free twins:
`StarField` (cells, hash, star placement) and `CloudCover` (the cover along a ray); keep them in step
with the shader. `visual-examples/night-sky.json` (`VOXEL_TIME`
700, 450, 147, and 350 for the glare) frames them.

**Shooting stars.** A rare streak across the night dome, added in the dome `main` right after the stars
(`ShootingStar` in `sky-fragment.glsl`, so the fog never sees it; the same fade, sun and moon masks and
`CloudCoverAlongRay` as the stars). Time is cut into `ShootingStarSlotSeconds` slots of the star clock (the
slot length divides its hourly wrap); a slot holds a streak with probability `ShootingStarChance`, hashed from
its index, which starts at a hashed moment inside the slot and lives `ShootingStarLifeSeconds`, so a pixel
only ever reads one slot, and the chance and life-window tests come before any trigonometry. The head slides
`ShootingStarArcDegrees` along a great circle through a hashed point of the upper sky (`ShootingStarMin/MaxSinElevation`)
in a hashed heading, a tail of `ShootingStarTrailDegrees` fading quadratically behind it, a pixel-relative
gaussian across, eased in and out over its life. It stays fixed in world directions. GL-free twin
`ShootingStar`; `visual-examples/shooting-stars.json` (`VOXEL_TIME=600`).

**Sun glare.** A wide, faint glow around the sun, added in the same dome `main` (`uGlareColor` times
`cos(angle to the sun)^SunGlareExponent`, `SunGlare.Radial`). Its strength is computed once a frame
on the CPU (`SunGlare.Intensity`, capped at `SunGlareStrength`): how directly the camera faces the
sun, the sun's height (zero at and below the horizon) and the cloud over its disc
(`CloudCover.AcrossDisc` over `CloudShadowTexture.Coverage`, eased). It is a camera effect: zero
underwater and in lava, and the mirror pass draws its dome with `GlareColor` zero, so no reflection
ever carries it.

**Sunset glow.** The one azimuth-dependent part of the dome (this supersedes the
"zero glow" above): `SkyPalette.Compute`'s `glowAmount` scales a warm sRGB band
(`SkyDuskGlowStrength`) that every `SkySample` copy already adds low toward the sun's azimuth
(`Glow * lobe`). `SkyPalette.GlowAmount(sunElevation)` gives it a value only while the sun crosses
the horizon, at sunset and sunrise alike: zero at and above `SkyGlowAboveSunElevation` (the plain day
sky) and at and below `SkyGlowBelowSunElevation` (the afterglow gone), peaking at
`SkyGlowPeakSunElevation`. The world and cloud fog sample the same band, so fogged terrain toward
the sun melts into it. `visual-examples/sunset-glow.json`
(`VOXEL_TIME` 430, 147, 1030) frames it.

**Cloud silver lining.** Thin cloud edges near the sun light up: `cloud-fragment.glsl` adds the
display-space sun term times `uSilverStrength` times the forward lobe `cos(view, sun)^CloudSilverLiningExponent`
times how thin the cloud is behind the lit surface along the view ray (`CloudThinness`: the share of
`CloudSilverLining.Samples` points `CloudSilverLiningStepBlocks` apart that are out of the cloud
volume, read cell by cell from the cloud-shadow coverage map on unit 8 like the stars' cloud cover,
so `CloudRenderer` now takes that unit). The frame's strength is `CloudSilverLining.Strength` of the
sun's elevation (zero at and below the horizon), set on `CloudRenderer.SilverLining` by
`FrameLighting.SetLighting`; the lobe and thinness are computed only where the lobe is non-zero.
GL-free twin `CloudSilverLining`; `visual-examples/cloud-silver-lining.json`
(`VOXEL_TIME` 343, 400, 147) frames it.

**Inside a cloud.** Entering a drawn cloud (the shader layer, never the cloud blocks) hides the layer and veils the
view instead. `CloudInterior.Depth` (GL-free, `Rendering/Atmosphere/`) measures how deep the eye is inside the volume
`CloudRenderer` draws, from the same coverage grid as the cover and the same padded heights as the mesh
(`CloudField.LevelY`): to the floor, its own column's top, or the side of any of the eight neighbor cells that is open at
the eye's height, so a gap at cloud height is never inside (the fillets are ignored: they differ only within a corner
radius of a face, where the amount is near zero). `CloudInterior.Target` ramps it to the in-cloud amount (0 at a face,
1 from `SkyConfig.CloudMistFullDepthBlocks` in, times `CloudCover.Blocking`, so clouds turned off leave nothing to be in,
and zero in water) and `FrameLighting.SetLighting` eases it (`CloudMistEaseRate`, so a teleport fades). The layer's
`CloudRenderer.Fade` is `CloudInterior.LayerVisibility` of it (gone from `CloudLayerHideAmount`, well before the mist is full, so no geometry shows through a half veil; main view and mirror; under `MinDrawnOpacity` nothing is drawn, not even the depth
pre-pass), the sun's and moon's visibility and the sun share (glare, godrays, dazzle, flare, stars, aurora) fade by it,
and `CloudInterior.Veil` turns it into a `MistVeil`: density `CloudMistDensity` and cap `CloudMistMaxAmount` scaled by
the amount, colored by the cloud shader's own display-space light (`CloudSunIntensity`, `CloudAmbientSrgb`, the sun)
lifted by `CloudMistBrightness`, so it follows the day, the dusk, the night, the overcast and a lightning flash like the
clouds do. The veil is the mist pass's second layer (see "Mist" below); any other all-round fog adds its own with
`MistVeil.Plus`. A client computes all of it from its own clock and coverage map, the same as singleplayer. Cloud fragments within `CloudNearFadeBlocks` of the eye fade out in `cloud-fragment.glsl` (`uNearFade`; twin `CloudInterior.NearVisibility`), so a face beside an eye at a cloud's edge never fills the view. **The faces
are padded**: `CloudField.LevelY` puts the drawn floor `CloudFacePadBlocks` below `CloudHeight` and every layer
boundary that much above its whole-block height, so no cloud face shares a plane with a block face (it z-fought with
blocks at 160 and 168); the copy cull boxes use `CloudField.DrawnThickness`. The star cover, the silver lining and the
godrays still read the nominal heights, a fraction of a block off.
`visual-examples/cloud-mist.json` (`VOXEL_TIME=147`) films a cloud from
below, at its edge, inside, inside looking up and from above, and stone rows on the old z-fight planes from below and
above. Through the veil's last few percent the cloud blocks (around y 200) still show faintly; they are blocks, not the
layer.

**Moon (V-6).** `SkyPasses.RenderMoon`, called by `SkyPasses.RenderSky` right after `RenderSun` (so the
mirror draws it too and the Snell window shows it through the scene copy), draws the sun's quad and
`sun-vertex.glsl` again opposite the sun (`-FrameLighting.SkySunDir`), additively and depth-free,
with the full-disc sprite `assets/textures/environment/moon.png` and `moon-fragment.glsl`, which
shades the phase over it: each disc point gets a sphere normal and is lit where it faces
`MoonPhase.LightDirection`, softened over `MoonTerminatorSoftness`, the unlit part keeping
`MoonEarthshine`; a faint halo grows with the lit share. `MoonPhase` (GL-free) picks the phase:
`DayIndex` counts whole days from the first noon (`DayCycle.NoonTime`), so it steps at noon while
the moon is below the horizon, day 0 (a new world's first night) is full and the cycle is
`MoonCycleDays` long. It fades in and out with the stars (`MoonPhase.Visibility` =
`StarField.Visibility`) and out in lava, and the dome hides the stars behind its disc (`uMoonMask`,
`SkyDomeFrame.MoonVisibility`). `visual-examples/moon.json` (`VOXEL_TIME`
700 full, 3100 last quarter, 4300 crescent, 5500 new, 7900 first quarter) frames it.

**Moonlight.** At night the moon is the world's **key light**: `FrameLighting.SunDir` (what
`uSunDir`, the shadow cascades, the clouds, the leaves and the rays read) is `Moonlight.Direction`,
the sun by day and the moon (the sun negated) once the sun is at or below
`MoonlightSwitchSunElevation`, while the sky (the dome, the sun and moon discs, the stars' turn, the
glare) keeps the true sun in `SkySunDir`, and the sun disc its own `SunDiscColor`. So the world
shader's `uSunColor`/`uSunIntensity` are the moonlight's at night: `Moonlight.ColorSrgb` (cool) at
`Moonlight.Intensity` (`MoonlightIntensity`, eased in by `Moonlight.Rise` as the moon climbs and
scaled by the phase, `MoonlightNewMoonShare` at a new moon), and the shadow strength follows the key
light's own elevation, so a night keeps soft shadows (the shadow passes now run at night too). The
handover never pops: the sun's light eases out below the horizon (`Moonlight.SunFade`, which also
removes the old night floor that lit the world from under the ground) and the moon's eases in from
the switch, both zero there. The switch sits at or below `SkyGlowBelowSunElevation`, because the
world and cloud `SkySample` copies read `uSunDir`: with no glow left, the key light's direction
changes nothing in the fog. The night ambient is a touch bluer.
`visual-examples/moonlight.json` (`VOXEL_TIME` 455 the handover, 950 a low moon, 700, 5450 a new moon).

**Aurora.** Slow green and violet curtains in the night dome, seen only from cold lands:
`AuroraCurtains` in `sky-fragment.glsl`'s `main`, after the stars (so the fog and the `SkySample`
twins never see it), hidden behind the clouds by the same `CloudCoverAlongRay`. Broad sectors along
the horizon come from a periodic value noise of the view azimuth, with fine vertical folds, a wavy
bright lower edge and a glow fading up from green to violet; each noise's drift is wrapped into its
period on the CPU (`Aurora.Drift`, `Aurora.Periods`), so it never jumps. The strength
(`SkyDomeFrame.Aurora`, `Aurora.Visibility`) is the eye's coldness, eased (`AuroraColdEaseRate`) and
ramped over `AuroraColdStart..AuroraColdFull`, times `StarField.Visibility`. The coldness comes from
`EyeClimate.TryAt` over `RenderManager.LightSource.ColumnSource` (the stored corner climate of the
eye's column, bilinear like the biome tint, read back through `EyeClimate.Coldness`), never from
worldgen noise, so a client reads its server's climate; an unknown column eases it out. The mirror
redraws the dome, so it reflects, and the Snell window shows it.
`visual-examples/aurora.json` (`VOXEL_TIME` 1494) films it over a frozen plain and back at the
temperate origin, where it has faded out.

**Eye adaptation.** The post pass's exposure (`uExposure`, now set per frame by
`PostProcessRenderer.Render(viewport, exposure)`) is `TonemapExposure` times `FrameLighting.EyeExposure`,
which its `SetLighting` eases each frame (`EyeAdaptation.Step`: `EyeAdaptToDarkRate` while it rises, the
faster `EyeAdaptToLightRate` while it falls) toward `EyeAdaptation.Target` of the voxel light at the
eye's cell (`EntityLight.Sample(LightSource, camera.Position)`, sky and block light, no GPU readback):
exactly 1 once the brighter of the two reaches `EyeAdaptFullLight` (open sky at any hour, a lamp-lit
room), up to `EyeAdaptMaxExposure` in total darkness. An unknown cell reads as open sky.
`visual-examples/eye-adaptation.json` (`VOXEL_TIME` 147) films a dark tunnel on
arrival and adapted, then the over-bright step back outside settling within a couple of seconds.

**Night vision.** With the `night_vision` ability worn (`Camera.GearNightVision`) `FrameLighting` fades `NightVision.Step` in and out over
`NightVisionConfig.FadeSeconds` and uploads `NightVisionLight` as `uNightVision`, the least light anything shows in
(`NightVisionConfig.Light`, a little green; zero without the ability, and then the shader returns the light as it was).
`NightVision` in `test-fragment.glsl` folds it into a fragment's finished light, and into the water's own, by the root of the sum of the
squares: the dark is lifted, a lit place hardly changes and no edge shows between them. Everything the world programs draw takes
it (terrain, far land, water, entities, held items); the sky, the fog and the billboard particles do not. Behind it the eye
adaptation heads for 1, so a cave is not brightened twice.
The same fade (`PostEffects.NightView`, `uNightView`) brings on the visor's look in the post pass: `NightView` in `post-fragment.glsl`,
after the display grade and before the dither, so sky, fog, water, particles and what is held agree and the UI stays out of it. It puts
the brightness on a green ramp, leaves `NightVisionConfig.ColorShare` of the real color, and adds scan lines of whole pixels, a soft slow
grain and darker corners; it comes on from the top down behind a soft bright line and goes the same way back. The bloom is `BloomGain`
stronger behind it. One branch on a uniform without the visor. No C# twin.
`visual-examples/night-vision.json` (cave, surface, sea) and `eyewear.json` (flat world: ores, mobs, F5), `VOXEL_TIME` 147 and 1494.

**Realm layer fog.** The eye's height colors the sky around it: below the barrier
band, in hell, `FrameLighting.SetLighting` eases `_hellT` (`LayerClimate.HellTarget`: exactly 0 at and
above hell's top, ramped to 1 over `SkyConfig.HellFogRampBlocks` below it; `LayerClimate.Ease` at
`LayerFogEaseRate`) and above the solid cloud slab `_altitudeT` (`AltitudeTarget`, full at the sky
islands). `LayerClimate.Apply` shifts the sRGB `SkyPalette` before it is decoded: the altitude multiplies
it by `SkyAltitudeTint` (a turn toward cyan) and then pales each color toward its own
brightest channel (`SkyAltitudeHorizonHaze` at the horizon, less, `SkyAltitudeZenithHaze`, overhead: a haze with no
light of its own, so night stays dark), hell mixes zenith and horizon toward `HellFogColor` and drops the glow. Every `SkySample` copy reads the shifted palette
through its usual uniforms, so the dome, the dry world fog, the cloud fog and the clear color all turn
red with no shader change. Under the horizon the palette carries a color of its own aloft (`SkyPalette.Deep`, the
shaders' `uSkyDeep`: `SkyAltitudeDeepTint` on the horizon, its share the altitude's), so the gaps between the islands deepen
downward instead of washing out; its share is 0 on the surface and in hell. Among the islands the altitude closes the dry fog in toward
`SkyHazeNearBlocks..FarBlocks` (`LayerClimate.HazeFogNear/Far`, never opening a fog already closer), so far islands of
every storey and the far view fade into that pale haze instead of standing crisp to the horizon. Hell also lerps the dry fog toward `HellFogNearBlocks..FarBlocks` and fades
the sun, moon, stars, aurora, glare and godrays out (`1 - _hellT`); water and lava still override it.
`LayerClimate.HellLayerIndex` counts the hell layers down from the barrier. **Hell's glow**: ambient is skylight bounce and
hell has no sky, so `LayerClimate.HellGlow(_hellT)` (`SkyConfig.HellGlowColor`, a dim ember, decoded to linear) is uploaded
as `uRealmGlow` (`FrameLighting.RealmGlow`, `RenderManager`) and added to every world fragment's light in
`test-fragment.glsl` beside the ambient term, zero above hell but for the underground jungle's haze (`CaveClimate.Glow`): the caverns' shapes read without a torch while lava and the
glowing blocks still stand out. It has no GL-free twin beyond that one function. **The sky's floor**: skylight only comes
from above, so an island's underside gets `uSkyFloor` (`LayerClimate.SkyFloor`, `SkyConfig.SkyFloorColor` of the frame's ambient, so
it is dark at night) times `SkyFloorShare` (GLSL and `LayerClimate`): by the lit fragment's own height, 0 at and under the cloud
slab and full from the islands' bottom up, and only where `fSun` fails. Chunks and the far LOD share the shader and so match.
`visual-examples/layers-fog.json`, `hell-glow.json` (`VOXEL_TIME=147`).

**Cave biome atmosphere (CB-3).** The cave biome at the eye (see "Cave biomes") colors the fog around it:
`CaveClimate.Target` maps each `CaveBiome` to a `CaveAtmosphere` (`Effects/Sky/`, GL-free): a strength in
0..1 plus a dim sRGB fog color, fog near/far distances and a per-channel ambient tint, those four stored at
full strength and every effect lerped from neutral by the strength, so plain caves (strength 0) change
nothing. `FrameLighting.SetLighting` (its optional `eyeCaveBiome`, `World.LocalPlayer.EyeCaveBiome` from `Program`) eases
`_cave` toward it beside `_hellT`/`_altitudeT` (`CaveClimate.Ease` at `SkyConfig.CaveFogEaseRate`: a fade-out
keeps the hue, a fade-in from nothing takes the target hue at once) and, gated by `1 - _hellT`, applies it
three ways: `CaveClimate.Apply` shifts the sRGB `SkyPalette` after `LayerClimate.Apply` (zenith and horizon
toward the fog color, the glow out), which is what colors the dry fog, since dry fog reads `SkySample` from
the palette uniforms, not `uFogColor`, so no shader changes; `CaveClimate.FogNear`/`FogFar` pull the dry fog
toward `SkyConfig.CaveFogNearBlocks..FarBlocks` before the hell and water lerps; and `CaveClimate.AmbientFactor`
multiplies `_ambient` before the wet mix, so water and lava still win. `ForgetWorld` resets it. The eye's biome
is computed only where the world is authoritative, because a client has no seed and its `ColumnTerrain` has no
surface biome: `EyeCaveBiomeProbe` (`WorldGen/Caves/`, memoized per cell, plain at or below the barrier
without a read) runs `CaveBiomes.At` over `IWorldSource.GetColumn` in `LocalPlayer.UpdateHealth`
(singleplayer) and `ServerPlayer.TickStatus` (server, `StatusDirty` only when the byte changes). The byte
rides the end of `PlayerStatus` (protocol 28), which a client mirrors (`ClientMirror.ApplyNetworkCaveBiome`
-> `LocalPlayer.MirrorCaveBiome`). `Classify` already gives plain above the surface, inside the echo cover, in
hell and in the sky, so the atmosphere is zero there. Each biome also drifts motes around the eye
(`CaveClimate.Motes`, a `ParticleLook` each, `AmbientEffects.UpdateCaveMotes`: embers in the magma deep, the sprite
particles `crystal_mote` and `fungal_spore` in crystal and fungal caves, steam in a frozen echo, smoke dust in a desert echo; paced by a
debt and capped at `ParticleConfig.CaveMoteMaxPerFrame`, singleplayer and a client, never a server).
Tests: the cave byte in
`NetworkProtocolTests`; `visual-examples/cave-biomes.json` (`VOXEL_TIME=147`, each biome's fog and motes, with its
mob idle in the three sub-biomes).
**The underground jungle's haze glows** (`CaveClimate.Glow`, `SkyConfig.UnderJungleGlowColor`): the same uniform light hell has, added to
`uRealmGlow`, by one byte read at the eye (`EyeCaveBiomeProbe.Glow`, from `UnderJungleLand.EyeGlow`; a client takes it from
`PlayerStatus`, protocol 260) and eased in `FrameLighting`. It is the eye's, not the fragment's: from a dark pocket a hall is seen as
dark shapes against its lit fog, not lit. Its fog has its own reach (`CaveFogUnderJungleFarBlocks`). The night vision visor folds it
in like any light.
**Its water glows and its greens are muted** (`uCaveWaterGlow`, `uCaveFoliage` in `test-fragment.glsl`, from `CaveClimate.WaterGlow` and
`Foliage`, tuned by `SkyConfig.UnderJungleWaterGlowColor` and `UnderJungleFoliage*`): both follow how far the eye is in
`CaveBiome.UnderJungle` (`FrameLighting._underJungle`, eased, dark pockets included), so nothing is on the wire, and both fade where
the sky reaches (`SkyGate`). The water's own light is faint swirls on a pool or river, bright strands down a fall, and strongest in
the shore foam and at a fall's foot, which the mesher marks with the falling bit on the surface's corners (`FluidEmitter.FallsAt`).
Part of it blooms, and the submerged bed takes a share; dry banks get only the bloom. The greens keep a share of their brightness and
lose their hue: every biome-tinted face, and in the chunk programs any texel greener than it is blue (moss, vines).

**Sprite particles.** An effect that is not fire, smoke or dust is drawn from its own animated strip, never as a soft
colored dot. A kind is data: `assets/textures/particles/<name>.png` (square frames of 8, 16, 32 or 64 texels side by side, at
the world's 32 texels a block) and `assets/data/particles/<name>.json` (`SpriteParticleDefinition`: `blend` `solid` or
`additive`, `life` `[least, most]`, `loop` with `secondsPerFrame` or a strip played once over the life, `speed`, `rise`,
`gravity`, `drag`, `sway`, `wind`, `alpha`, `fadeIn`, `fadeOut`, `trail` (the share of a projectile's usual trail it is shed at), `along` for a quad that points where it flies, `lit` for
matter the dark dims, `tints`), read by `SpriteParticleRegistry` before the items and effects, which refuses a bad one by
file. `SpriteParticleSystem` (`Particles/Sprites/`, owned by `AmbientEffects.Sprites`) keeps the live ones (`Puff`, `Throw`,
`Lay` flat in the world, `Draw` in along a `SpiralPath`) and the ones an effect holds up for a single frame (`Show`): at most
`ParticleConfig.SpriteParticleMax` (640) and `SpriteParticleHeldMax` (128). They are drawn by a second `SpellSpriteRenderer`
over their own strips (`ISpriteStrips`: `SpriteParticleStrips` beside the spells' `SpellStripSet`), two draw calls a frame, so
there is no shader or Vulkan entry of their own; all strips are one array of about 210 64x64 layers (3.5 MB). Content names a
fire particle kind or a sprite particle alike (`ParticleLook`, `ParticleEmitter`): a status effect's `particle`, an item's
`flightTrail`, a cave biome's motes. The art is `tools/generate-particle-sprites.py`. Users: a bow's shot
(`ChargedShotTrails`, look per bow in `bow.fullDraw`, about 50 sprites alive a full-draw shot; `ShotIntensity` thins, fades,
shrinks and tightens it by `ThrownProjectile.Draw` along a smooth curve that stops at `ParticleConfig.ShotPartialMost` just
under the full draw, the ring and the chips coming in only over `ShotRingFrom`), the tower altar (`AltarRitualEffects`,
see `tower-and-bosses.md`), cave motes, `iron_skin`, `static_charge` and the drift seed.
`visual-examples/charged-shots.json`.

**Surface biome atmosphere.** Each surface biome has its own air (`SurfaceClimate`, `Effects/Sky/`, GL-free; one
`SurfaceAtmosphere` per biome in `AtmosphereConfig`): a sky hue its zenith and horizon move toward at their own
brightness (`SurfaceAtmosphere.TowardHue`, so night stays dark: the desert's tan horizon, the jungle's green haze, the
Charred province's ashen red-brown smoke, the frozen plain's pale glare), its own dry fog range (the jungle and the
Charred close in, the steppe stays open) and a ground mist (density, height falloff, hue, and a twilight boost that
thickens a forest's or taiga's mist at dawn and dusk). The biome is the one under the eye (`World.LocalPlayer.EyeSurfaceBiome`:
`EyeSurfaceBiomeProbe`, memoized per column, undithered worldgen biome or a supplied column's stored one), computed
only where the world is authoritative and sent to a client in `PlayerStatus` like the cave biome. `EyeAtmosphere`
(owned by `FrameLighting`) eases toward it (`AtmosphereConfig.EaseRate`) faded by how much of the open surface air the
eye is in: the realm layer reach (`LocalWeather.Reach`: none above the cloud slab toward the sky islands, none in
hell) and the eased outdoor share from the voxel sky light at the eye, so a cave or a roofed room keeps the plain air
(and a cave biome's own fog wins underground, the mist gated by `1 - cave.Strength`). The palette shift lands before
`LayerClimate.Apply` and `CaveClimate.Apply`, the fog range through `EyeAtmosphere.FogNear`/`FogFar` before the cave and
hell lerps. Each biome also drifts **motes** about the eye (`SurfaceClimate.Motes`, `AmbientEffects.UpdateSurfaceMotes`
on the cave motes' emitter and the campfire `FireParticleSystem`): pollen over the meadows and woods and dust over the
dry lands by day, ash over the Charred province at any hour (`FireParticleKind.Pollen`/`Dust`/`Ash`, tuning
`ParticleConfig.SurfaceMote*`, `Pollen/Dust/AshPerSecond`), carried on the wind and only in the open air over their
column's terrain, none while the eye is in a cave biome; cosmetic, singleplayer and a client from its mirrored biome.
`visual-examples/biome-atmosphere.json` (`VOXEL_TIME=147`, each biome under a forced clear
sky).

**Mist.** The near-player mist is one full-screen pass (`MistRenderer`, `mist-fragment.glsl`, GL-free twin
`Mist.Amount`; keep them in step) drawn by `ScreenPasses.RenderMist` after the entity pass and the underwater rays and
before the mob markers (healthbars, damage numbers and notice pips: depthless billboards the mist would otherwise veil
by the depth of whatever stands behind them), the precipitation and the godrays (so shafts show through it): it reads the HDR depth through the color-only
FBO, reconstructs each pixel's ray and integrates an exponential height fog along it, `MistParams.Density` per block
at the ground thinning by e every `HeightBlocks`, in two parts. The pooling part (`MistParams.PoolShare`, the
weather's: rain, snow, dust and the mist weather's ground layer) lies on `BaseY` (the terrain under the eye, eased) and
fills the valleys below it, capped (`MistBelowBaseCap`, a valley seen from a peak fills without going solid); the rest
(a biome's own ground mist and the overcast's) lies on the lower of `BaseY` and the ray's end, so from a hill the ray
crosses the clear air over a valley and only its end runs through the mist on the floor, never mistier than level
ground at the same distance. Clear for the first `MistStartBlocks`,
never more than `MistMaxAmount` of a pixel, sky pixels read as `MistSkyDistanceBlocks` away, and glowing toward the
sun (`MistSunScatter`). `EyeAtmosphere.MistFor` sums the biome's ground mist and the weather's (below) into one
`MistParams`, its color the sky's decoded horizon moved toward each source's hue by its share of the density; none
under water, in lava, in hell, indoors or in a cave biome. The same pass lays a uniform **veil** over it
(`FrameLighting.Veil`, a `MistVeil`: constant density from the eye, `Mist.VeilAmount`, capped, one color), composed into
one output by `Mist.Compose` so blending it equals the mist then the veil; the pass runs when either is visible. The inside
of a cloud feeds it (see "Inside a cloud" above); the mist weather adds its own veil with `MistVeil.Plus`
(`EyeAtmosphere.VeilFor`, see "Weather" below), and any further all-round fog source does the same rather than add a
new pass.

**Weather.** The world's weather (`Weather/`, GL-free) is a pure function of the seed and the lighting clock
(`WeatherCycle`): the clock is cut into spells of `WeatherConfig.SpellSeconds` (a quarter day), each drawing clear,
overcast, rain or storm and a strength from a hash of (seed, spell), the first `TransitionSeconds` of a spell blending
from the last, so it needs no saving and never jumps. `WeatherState` is cloudiness, precipitation and storm (0..1).
`WeatherClock` (`World.Weather`; `World.WeatherNow` at the clock) adds the `/weather` hold (`Force`: a quick fade in,
the cycle's transition back out) on an authoritative world, and on a client mirrors what `TimeSync` carries
(`Mirror`, sanitized). The state's fourth part, `Mist` (0..1), is its own drift (`MistCycle`, the same pattern on its
own hash and clock: spells of `MistSpellSeconds`, `MistCalmChance` of them calm, the rest a strength from
`MistMinSpellStrength` to 1 weighted light by `MistStrengthPower`, built up and cleared over `MistTransitionSeconds`,
times `MorningShare`, which peaks `MistPeakAfterSunrise` of a day after sunrise and sinks to `MistAfternoonShare`), unless
`/mist <0..1>|clear|auto` holds a strength (`WeatherClock.ForceMist`, until `auto`; exact at every hour, not saved, like
the `/weather` hold). At the eye (`LocalWeather.Mist`, faded by the reach) it closes the dry fog in toward
`MistFogNear/FarBlocks` by the strength, adds a ground-hugging layer to the height mist (`MistGroundDensity`
over `MistGroundHeightBlocks`) and an all-round veil (`EyeAtmosphere.VeilFor`: `MistVeilDensity` times the strength
squared, capped at `MistVeilMaxAmount` times the strength, so a light mist leaves the sky showing), both hued `MistHue` over the horizon so dawn warms them and night darkens them,
and both faded indoors, under water and in caves like the rest of the mist. What falls is the eye's climate's business (`LocalWeather.Resolve` over `EyeClimate`): snow past
`SnowColdStart..SnowColdFull` of coldness, blown dust instead of rain over the hot dry lands (a storm raises it with
little rain), rain elsewhere; lightning only with rain. Where the world is simulated the same rule decides where snow
settles and builds up on the ground (`Snowfall`, the weather draw beside the random tick, see "Random ticks"). `EyeAtmosphere` eases it (`LocalEaseRate`) and fades it with
the reach (gone toward the sky islands, as asked: the clouds' own color still follows the global sky). It then shapes
the frame: `ApplyPalette` pulls the sky toward a gray of the horizon's own luminance by the cover
(`OvercastSkyMix`/`OvercastSkyBrightness`, darker toward `StormSkyBrightness` in a storm) and dims the glow; the sun,
its discs, the stars, the aurora, the glare and the godrays take `SunShare`, the shadows `ShadowShare`; the cloud layer's
display-space light takes `CloudLight` (white clouds go gray and dark gray with no shader change); heavy rain, snow or
dust close the dry fog in (`Rain/Snow/DustFog*Blocks`, an overcast alone pulls the far end to `OvercastFogFarBlocks`)
and add mist (`*MistDensity`, lifted to `WeatherMistHeightBlocks`, hued gray, white or tan). A storm's lightning
(`Lightning.Flash`, hashed short slots of the clock, so every client of one server flashes together with nothing on the
wire) brightens the sky, the clouds and the ambient for a moment. The falling drops are `PrecipitationRenderer`
(`ScreenPasses.RenderPrecipitation`, after the mist so a near drop is never fogged by the distance behind it): no vertex
buffer, every drop hashed from `gl_VertexID` into a world-anchored box (`PrecipitationRadiusBlocks`,
`PrecipitationHeightBlocks`) around the eye, falling and drifting downwind (`Wind`), rain as velocity-aligned streaks,
snow and dust as soft swaying dots, as many as the form's strength asks of `RainDropsMax`/`SnowFlakesMax`/
`DustMotesMax`; a `RoofMap` (the floor over the first solid, fluid or leaf cell per column, or covered outright where
the column's terrain stands over the box) rebuilt every `OcclusionRefreshSeconds` and uploaded as an R32F texture
keeps them from under roofs, canopies and cave ceilings (the cover rule is `RoofMap.StopsRain`). Rain also dimples open
water: the drops are GPU-generated, so `Weather/RainRipples` samples `RainRipplesPerSecond` landings a second at full
rain over random columns within `RainRippleRadiusBlocks` of the eye, follows each down from the top of the box to the
first cell `StopsRain` holds and, when that is water (not lava), starts a small splash ripple there
(`RippleSystem.Spawn`, `RainRippleStrength`/`RainRippleScale`); `AmbientEffects.UpdateRainRipples`, called from
`Program.OnRender` with the eye's local rain, runs it in singleplayer and on each client from the mirrored weather,
never on a server (`visual-examples/rain-ripples.json` at `VOXEL_TIME=147`). `WeatherTests`, the weather cases in
`GameServerTests` and `NetworkProtocolTests`; `visual-examples/weather.json` (`VOXEL_TIME=147`: clear, overcast, rain,
storm, under a canopy, snow, a dust storm, above the cloud slab and at the sky islands); `visual-examples/mist.json`
(`VOXEL_TIME=147`: `/mist` 0, 0.5 and 1, a full mist from above the trees, 0.7 just after sunrise, then `auto`). The rain is heard too:
`Audio/RainAmbience` loops `assets/sfx/ambience/rain_loop.wav` at `EyeAtmosphere.Weather.Rain` (so not in snow, dust or
hell), fades it out over `RainFadeDepthBlocks` below the top of the eye's column (`FrameLighting.EyeDepthBelowGround`)
and through the cloud slab, and muffles it with a low-pass that follows the sky light at the eye
(`FrameLighting.EyeSkyLight`, faded under water; `RainMuffledCutoffHz..RainOpenCutoffHz`), so a roof or a cave mouth
dulls it before depth silences it. `Audio/GlideWind` is the wind past an
open glider, a loop of its own (`ambience/glide_wind.wav`) that grows louder and brighter with the speed (`AudioConfig.Wind*`). `Audio/Ambient/OpenWind`
is the weather's own wind (`ambience/wind.wav`: a breath in the open, rising with height, storm and dust, gone below ground) and `CaveAmbience` the draft
and the single drips of a cave (`ambience/cave_wind.wav`, `cave_drip`); all three run over an `AmbientLoop`. **Thunder** (`Audio/Ambient/Thunder`) follows the
flashes' slots, not the flicker: `Lightning.DistanceOf` is a pure function of the slot, so every client hears the same stroke, near or
far (`thunder_near`, `thunder_far`), late by its distance.

**Biome color grade.** The post pass multiplies the finished, anti-aliased display image by
`uGrade` (`PostEffects.Grade`, (1, 1, 1) by default): `BiomeGrade.Tint` of the eye's climate (the same
`EyeClimate.TryAt` sample the aurora reads), warm where it is warm and dry (the desert's own
weighting) and cool where it is cold enough for snow (`BiomeGradeColdStart..ColdFull`), each channel
moving at most `BiomeGradeStrength`; exactly neutral across the temperate band. `FrameLighting.Grade`
eases toward it (`BiomeGradeEaseRate`) and back to neutral over an unknown column, so a client
without its column yet never guesses. `visual-examples/biome-grade.json`
(`VOXEL_TIME` 147) compares the daytime sky over the origin, a deep desert and a frozen plain.

**Display grade.** Right after the biome grade the post pass's `Grade` (C# twin `Tonemap.Grade`) lays a fixed look over the finished display image, a handful of ALU ops a pixel: a contrast
S-curve on the luma (`PostProcessConfig.GradeContrast`, a mix toward a smoothstep) added to all three channels alike,
so grays stay gray and black and white stay put; then a vibrance boost that pushes each channel away from the luma by
up to `GradeVibrance`, scaled by one minus the color's chroma (max - min: muted greens and browns gain most, a fully
saturated color nothing) and faded out over lumas from `GradeVibranceWhiteStart` to 1, so snow, white sand and clouds
still clip clean. Each channel stays monotonic in its input and the vibrance never lowers chroma. Both knobs at 0 are
the identity. `visual-examples/vibrant-grade.json` (holds the weather clear; run at `VOXEL_TIME` 147, 1014 and
1494) films the ground, the sky gradient, a vista, the sea from below, a cave, hell and the sky layer for this grade,
the sky palette and the warm/cool light split.

**Damage chromatic fringe.** For a moment after a hit the screen edges split red and blue:
post-fragment.glsl reads red and blue from either side of each pixel along the line from the screen
center (`DisplayBilinear`, after FXAA, before the grade), by `uDamageFringe` times
`DamageFringe.EdgeWeight` (nothing in the middle, full at the corners) times `DamageFringeScreenShare`
of the screen height. The strength is `DamageFringe.Strength` of the vignette's own damage flash
(`PlayerHealth.DamageFlash`, which `WorldRenderer.Render` now hands to `ScreenPasses.RenderPostProcess`), so
it lasts only the first `DamageFringeSeconds` of the flash; a client mirrors the flash with its health.
`visual-examples/damage-fringe.json` (`VOXEL_TIME` 147).

**Underwater wobble.** With the eye under water (`PostEffects.Underwater`, the eased underwater amount
the world shader's `uUnderwater` also carries, 0 in lava) the post pass moves the point each pixel
shows by `UnderwaterWobble.Offset` (two slow waves across the screen, up to
`UnderwaterWobbleScreenShare` of its height) and hands that point to FXAA, so every tap reads around
the swayed coordinate; a no-edge pixel then returns its bilinear color at the point rather than the
nearest texel, so the sway never steps a whole pixel. The clock is wrapped on the CPU at the waves'
common period (`UnderwaterWobble.WrapTime`), so it never jumps.
`visual-examples/underwater-wobble.json` (`VOXEL_TIME` 147).

**Godrays.** Light shafts through trees, clouds and gaps in dry air when the sun is in view:
`ScreenPasses.RenderGodrays` (`GodraysRenderer`), its own `godPass` profiler row right after
`raysPass`, switched off by the Godrays setting (`GameSettings.Godrays`, factory default `PostProcessConfig.GodraysEnabled`). Two draws. The march (`godrays-fragment.glsl`) is the
underwater shafts' march run over air into their half-resolution target (borrowed: the two never
need it at once): each pixel's ray up to `GodraysMaxDistance` (inside the near cascade) in
`GodraysSteps` jittered samples, summing the sunlit blocks that pass the near shadow map and the
cloud shadow up the sun ray (`GodraysCloudShadow`, unit 8), plus `GodraysSkyBlocks` for a ray that
reaches open sky (depth at the far plane: nothing drawn there, no terrain, tree or cloud), turned
into light by the saturating `Godrays.Scatter` and the forward `Godrays.Phase`. It reads the HDR
scene's own depth texture (no scene copy). The composite (`godrays-composite-fragment.glsl`)
averages that along the line from each pixel toward the sun's place on screen (`GodraysBlur*`), so
the contrast between long sunlit rays and short or shadowed ones streaks outward from the sun as
beams, and adds it in display space through the color-only HDR framebuffer like the underwater
shafts. The frame's strength is `Godrays.Intensity` (set by `FrameLighting.SetLighting`): facing the sun
within `GodraysFacingDegrees`, strongest for a sun near `GodraysPeakElevation` and `GodraysNoonShare` of
that overhead, zero at and below the horizon, dimmed by the eased cloud over the sun's disc and
zero under water (where the underwater shafts take over); the pass is also skipped while the
shadow passes do not run. Cost on the dev GPU at 1080p: about 0.35 ms GPU (under 0.8 ms worst)
and 0.02-0.05 ms CPU while active, nothing otherwise.
`visual-examples/godrays.json` (`VOXEL_TIME` 395, 425, 147, with `VOXEL_DEBUG=1` for the cost).

**Sun dazzle.** The blinding bloom of looking straight at the sun. Where the sun glare above is a faint
glow in the dome that the terrain hides, the dazzle is light in the eye, added over the whole frame, the
foreground included: `ScreenPasses.RenderSunDazzle` (`SunDazzleRenderer`), right after the godrays and
inside their `godPass` profiler row; `SunDazzleEnabled` zeroes its strength. Two draws of one triangle. The
first (`dazzle-visibility-fragment.glsl`) is a single fragment into the renderer's own 1x1 `R16F`
target: it taps the HDR scene's own depth at `SunDazzleTaps` points over the sun's disc
(`SunDazzle.DiscRadius` of `GameSettings.SunSize`) and counts the ones at the far plane (no terrain,
tree, cloud, mob or held item; a tap off screen counts as hidden), blended in with
`SunDazzle.EaseShare` of the time since the pass last drew as its alpha, so the target holds the eased
share of the disc in open sky with no readback and takes a stale measurement whole. The second
(`dazzle-fragment.glsl`) adds `SunDazzle.Glow` times that share (and the lens flare below), additively in
linear light through the color-only HDR framebuffer: a Gaussian core (`SunDazzleCoreRadius`), a soft veil
(`SunDazzleVeilShare`, `SunDazzleVeilReach`) and a fan of rays that starts outside the core
(`SunDazzleRayShare`, `SunDazzleRayReach`), all in shares of the screen height round the sun's place on
screen. The frame's strength is `SunDazzle.Intensity` (set by `FrameLighting.SetLighting`) times the
linear sun disc color, so a setting sun dazzles dimmer and redder: full within `SunDazzleFullDegrees`
of the sun, zero `SunDazzleFacingDegrees` from it, scaled by the disc's own visibility (gone below the
horizon, in hell and in lava) and zero under water. Cost on the dev GPU at 1080p: the `godPass` row
read about 0.41 ms GPU and 0.01 ms CPU with the godrays and the dazzle both drawing (the godrays alone
about 0.35), nothing otherwise.
`visual-examples/sun-dazzle.json` (`VOXEL_TIME` 395, 418).

**Lens flare.** The row of tinted circles a lens throws across the picture with the sun in view: warm
gold and orange with a few greenish ones (`PostProcessConfig.LensFlareGhosts`, at most
`LensFlare.MaxGhosts`, each a `LensFlareGhost`: offset, radius, hollow, softness, tint, brightness).
Drawn by the sun dazzle's own second draw (`dazzle-fragment.glsl`, no extra pass), so it is hidden with
the sun's disc by the same eased depth-tap share, and switched off by `LensFlareEnabled`. Each circle
sits at its offset along the line from the screen center to the sun (`LensFlare.Center`: 1 on the sun,
negative across the center from it) and is shaded by `LensFlare.Shape`: nothing at and beyond its edge,
evenly lit for hollow 0 and a ring at 1. A circle is a faint film of its tint rather than pure light:
the draw blends premultiplied (`One, OneMinusSrcAlpha`; the dazzle writes alpha 0, so it still only
adds), each circle adding its tint times `LensFlareLight` times the linear sun color and taking
`LensFlare.Cover` of the picture behind it away (per unit of its brightness, `LensFlareCover`, less
under a dim sun), so its color still reads over a bright sky or a white cloud, where added light alone
washed out to white. The frame's strength is `LensFlare.Intensity` (set by `FrameLighting.SetLighting`):
zero within `LensFlareStartDegrees` of the sun, where the circles would all sit on it and the dazzle
takes over, full from `LensFlareFullDegrees` to `LensFlareFadeDegrees`, zero `LensFlareGoneDegrees` from
it, and like the dazzle gone with the disc and under water.
`visual-examples/sun-dazzle.json` (`off_sun` over the sky, `flare_across` over the forest).

**Bloom and the glow buffer.** Emissive light blooms; nothing else does. The HDR target carries a
second color attachment, the **glow buffer** (`RenderTargets.GlowTex`, `R11F_G11F_B10F`, cleared by
`RenderTargets.ClearGlow` in `BeginFrame`), and only what a shader declares as emitted goes there: a
brightness threshold would bloom sunlit snow and sand, which sit past the tonemap clip most of the day.
It is off the HDR FBO's draw buffers except between `RenderTargets.SetGlowWrites(true)` and `(false)`,
which `WorldRenderer.SetGlow` switches around exactly the passes whose shaders all declare
`layout(location = 1) out vec4 FragGlow`: the LOD, world and entity passes (the world program), the
water pass, the fire particles, the spell sprites and the slice trails; never the selection overlay, the clouds or the
screen-space passes, whose shaders have no glow output (an enabled draw buffer a shader does not write
is undefined). A glow writer outputs `(emitted, the color's alpha)`, so whatever the blend mode the glow
behaves like the color: an opaque fragment replaces the glow behind it, alpha blending fades it and the
additive particles add to it; the world fragment takes the fog's share (`fogged`, its `f * f`) off its
glow. Lava's molten texels write `uLavaBloom` (`PostProcessConfig.LavaBloomShare`) of their glow, the
fire particles their flames and embers (smoke writes black, fading what is behind it), a spell sprite its color
where its strip glows (`SpellStrip.Glows`) and black where not, the slice trail all of itself. The mirror, shadow and DevStudio targets have no attachment 1 and drop the output.
`ScreenPasses.RenderBloom` (`BloomRenderer`, its own `bloomPass` profiler row, just before the post
pass) runs a dual-filter chain over it: a 13-tap downsample (`bloom-down-fragment.glsl`, Karis-weighted
on the first step so a one-pixel flame does not flicker its halo) into mips from half resolution down
(`Bloom.MipCount`: at most `BloomMaxMips`, none under `BloomMinMipPixels`; the first step discards black texels under an
any-samples query, and while last frame's passed none the GPU skips the rest of the chain), then a 9-tap tent
(`bloom-up-fragment.glsl`, `BloomUpsampleRadius`) added (One, One) back up the chain and, last, onto the
HDR color through the color-only FBO at `Bloom.CompositeWeight` (the strength over the mip count, since
mip 0 ends up holding one copy of the glow per level), so the tonemap and eye adaptation see it like any
other light. The strength is the **Bloom** setting (`GameSettings.Bloom`, default
`PostProcessConfig.BloomStrength`, graphics page); at 0 the pass and every glow write are skipped. Twin
`Bloom`. Cost on the dev GPU at 1080p: the `bloomPass` row reads about 0.15 ms GPU.
`visual-examples/bloom.json` (written by `tools/generate-bloom-scenario.py`,
run at `VOXEL_TIME` 1494 and 147) builds an obsidian stage in the sky with `setblock` (plus a lit kiln and bloomery behind it) and films it with
the scenario `bloom` op toggling the setting for before/after pairs.

**Emissive textures.** A glowing texel adds its own linear color times its mask times a strength to the
lit color, whatever light falls on it, and the same amount is its glow (`test-fragment.glsl`, just before
the fog; twin `EmissiveTerm`); never on water or lava, whose own glow is above. The
source is `uEmissiveMode`: **1** the tile table, the chunk program's only mode - the tile's strength is the
fourth float of its `uTileMaterials` entry (`TileMaterial.Emissive`, from the block's `emissive` JSON, see
"The material atlas") and its mask the same slice of `uEmissiveAtlas` (`TextureAtlas.BuildEmissive` over
`assets/textures/blocks_emissive/`, red channel, a tile with no file all white; bound once on unit 12);
**2** a draw's own mask (`uEmissiveMask` on unit 13, layer 0) at `uEmissiveStrength`; **3** hot metal (below); **0** nothing. The
plain program's mode is picked by `RenderManager.SetDrawUniforms` (`SetDrawEmissive`) from what the
texture-unit cache knows is bound on unit 0: the block atlas means 1 (a falling block, a drop, a held
block), a texture registered in `EmissiveTextures` (an item sprite, an entity skin) means 2, anything else
or an unknown binding 0, so no draw site has to say whether what it draws glows. A mode-2 texture is registered
next to its upload: `ItemMeshCache` (the world's sRGB cache only, never the UI's) for an item whose JSON sets
`emissive`, with its `items_emissive/` mask or a white texel, and `RigMeshes.Build` for an entity whose JSON
does, with its `entities_emissive/` mask; both forget it before deleting. Because the pick reads unit 0, a
draw site must bind its texture **before** `SetDrawUniforms`. For looping item sprites, the cache extrudes each frame once so moving edges match the selected texture and its glow mask. The hand, drop and inventory preview draw the current frame. A **self-lit** draw (`EntityLightSample.SelfLit`,
whose `Glows` flag is set: the kiln and casting molten pools, the hearth ember beds)
glows whole instead, through a 1x1 white mask at `PostProcessConfig.SelfLitEmissive`; in the
plain program the glow color is the texel times the vertex color, so a molten pool glows in its metal's tint.

**Hot metal** (`HotMetals`, "Hot metal" in `recipes-and-metalworks.md`) has no sprite of its own: it is the cold item's sprite
under `HeatLook`, which replaces the lit color by a glow picked from the texel's own brightness (dull red, orange, yellow),
with a slow per-texel shimmer and a share of the metal's hue, and blooms at `PostProcessConfig.HotMetalEmissive`. The same
GLSL block stands in `test-fragment.glsl` (mode 3) and `ui-fragment.glsl` (`uHot`, set per icon by `UIRenderer.SetHot`); twin
`Effects/Surfaces/HeatLook`. `ItemMeshCache` uploads a hot form's texture apart from the cold one's and
registers it with `EmissiveTextures.RegisterHot`, so every world draw of it is hot with nothing said at the draw site; an ingot
carried as its block model samples the atlas and is told by `RenderManager.HotDraw`. A hot piece in a hand or on the ground is a
dim point light (`FireLight.HotMetal`, `AmbientEffects.LightCells`). `visual-examples/hot-metal.json`.
The tower's forcefield stays unlit on purpose (see "Forcefield shimmer"). The tower lamps, igloo lamp and brazier each use a
single 32x32 glow mask aligned with the openings in all 16 frames. The lampbell has a hand-drawn mask too.
`tools/generate-emissive-masks.py` generates placeholder masks for other tiles (USER_TODO.md). Both torch variants limit `emissive.tiles` to
`torch` so the shared iron and brass fittings stay unlit on machines and other models.
Glowing now: torch flames, lamp panes, the glow
mushroom, fern and moss, the fungal glow and cap, the ember bloom and crystal, crystal leaves, blocks and
log streaks, magma, the tower altar's gems and every waystone's runes; the ember heart, shard and charms,
the fire charm, both staffs' heads and the lava and molten metal in a bucket (its fluid layer is the mask, no file); the magma elemental, magmaborn,
ashcaller, cinder knight, cinderwitch, scorchback and hellbrute's molten veins, the skeletons' red eyes and the King's rubies,
the spiders' eyes and the broodmother's marks, the shardling's crystals, the sporeling's mint spots and eyes and the jellyfish's bands;
`bloom.json` frames them.

**Wind (SH-27).** `Wind.cs` is the one wind: a GL-free pure function of the lighting clock whose
heading turns slowly (`SkyConfig.Wind*`), with `Wind.Offset` its bounded closed-form
integral. Leaf sway reads it in both vertex shaders (`uWind`, the direction scaled by `WindLean`,
leans the canopy downwind; `uWindOffset` advects the gust pattern, so the gust phase rate is the
same anywhere in the world — keep the two sway blocks byte-identical), fire smoke and embers drift
along it (`FireParticle.Update`'s `wind`), falling leaves (ambient and burst) ease their sideways
motion into it, pushed by the canopy's own gusts (`LeafParticleSystem.Update`'s `windTime`,
`Wind.Gust`, the C# twin of the sway's `0.6 + 0.4 sin(phase)`; a landed leaf stays put;
`visual-examples/leaf-wind.json` at `VOXEL_TIME` 147 and 1347, 1200 s apart so the wind has turned 180 degrees; 1347 is night under the 2400 s day), and the cloud layer and its shadows are carried by it
(`CloudCopies.Drift`, wrapped modulo the field on both axes; `uCloudDrift` is a `vec2`). `World`
gets the same lighting clock through `World.Clock.TimeOffset`, which `Program` sets from `VOXEL_TIME`, so
leaves, smoke and clouds agree; `FrameLighting.WindDirection` exposes the unit direction for future
rain and snow.

**Plants move away.** Plants that stand in the ground (bushes, flowers, tall grass, crops, reeds) lean away from the bodies
near them and ease back. `FloraBodies.Gather` picks who counts at the Plants Move Away level (`FloraPushLevels`): the local
player, the `RemotePlayers`, then every living `Mob`, a client's mirrors as well, so nothing is on the wire. `FloraPushField`
(`RenderManager.FloraPush`, updated in `Program.OnUpdate`) keeps the nearest `MaxBodies` to the eye and eases each one's
strength in, and out again where it last stood once it is gone or was put elsewhere. `FloraPushUniforms` uploads them to
the world and both shadow programs, where `FloraPush` (one text in `test-vertex.glsl` and `shadow-vertex.glsl`, twin
`FloraPush.Offset`) moves only a vertex with `Vertex.IsRooted`: sway flag, not submerged and a `StemCode` in the water
word, the way to the plant's stem and its height. The whole plant leans by where that stem stands, by its sway weight, so
the root stays and a two-cell plant bends as one; inside the body the lean shrinks to 0 at its middle and the plant is
pressed down instead. It does not read `uSwayStrength`. Hanging plants and cells in a column of their own kind (kelp) get no
code, nor does a plant block without `sway` (the Lost Garden's, the petrified ones, cactus). `ChunkOccupancy` and
`FrustumLanes`' margin count the lean; a far shadow map shows it late. Constants:
`FloraPushConfig`. `visual-examples/flora-push.json` (the `florapush` op) films
every level.

**Far shadows glide.** Past the near shadow box (90 blocks, drawn every frame) everything throws its shadow through the far
cascade, whose whole box costs far too much for every frame. `FarShadowMaps` keeps three maps of it: `SampleShadow` samples two
finished ones (units 7 and 18) and blends from the older to the newer by `uShadowFarBlend`, while the third is drawn a share of
its casters a frame. When the blend arrives the third is done, and they change places, every `FarShadowSeconds` (High and Ultra)
or `FarShadowSecondsMedium`. Each map is drawn for the sun and the wind of the moment the blend reaches it, so nothing lags, and
two maps lie about a far texel apart, so the blend reads as one moving edge. A longer time is cheaper but shows two edges at a
low sun. A changed far caster fades in within two maps; near the player the near box shows an edit at once.
- **Shares**: a caster's turn goes by its 64-block column (`TurnOf`), for chunks and far terrain alike, or a volume passing from
  one to the other meanwhile would be missed by both. What `Due` lists and `ShadowPass` did not draw (the camera saw no sky)
  drops the maps.
- **At once**: with no map, a jump of the clock, a teleport, or a near box no longer inside the far core, one map is drawn whole
  in a frame for the sun as it stands, so what was shadowed stays so. A box the look has only turned away from hurries
  (`FarShadowHurrySeconds`) instead.
- **Nothing else steps** with the clock: the near cascade, the clouds' shade (`uCloudDrift`, a filtered map), the sun's color and the
  ambient are all functions of the frame's own time. A client's clock nears the server's reports (`WorldClock.FollowLightingTime`).
- `visual-examples/far-shadow.json`: compare neighboring shots; each pair must differ about as much as the next.

**Contact AO (SH-28).** A cheap screen-space contact AO darkens the crevices the baked vertex AO
cannot see — where pebbles, branch piles and other per-quad emitters meet the ground, and inner
corners between greedy quads. `ScreenPasses.RenderContactAo` (`ContactAoRenderer`,
`contact-ao-fragment.glsl`, GL-free twin `ContactAo`) runs mid entity pass as its own `aoPass`:
after everything that writes honest depth (terrain, drops, stations, explosives, falling blocks, slimes, goblins)
and before the depth-less or blended draws (healthbars, the first-person head, debris, toppling
trees, player, held item), the selection outline, water (whose refraction copy then carries the AO),
clouds and particles. It samples the HDR depth texture through the color-only
`RenderTargets.HdrColorOnlyFbo` (no feedback loop) with multiplicative blending (`Zero, SrcColor`). Four taps
(plus the four 1-pixel neighbors) per pixel, `ContactAoRadiusBlocks` wide in the world (clamped to `ContactAoMaxPx`): for each opposite
pair, the midpoint of their raw depths is reconstructed on the center ray and compared with the
center. Raw depth is affine in screen space over a plane, so planes never darken at any angle;
a concave corner creases positive, convex edges and far silhouettes are rejected by the
`ContactAoMinBlocks..RangeBlocks` window, and it fades out by `ContactAoFadeFar`. A thin object
standing in front of the ground (a torch, a drop, a mob) would crease the ground a tap radius beside
it exactly like a corner and leave displaced copies of its silhouette there, so each pair's crease is
split between its two taps along the center surface's own slope (read from the four 1-pixel
neighbors; of the two one-sided slopes the one that carries the surface out to its own tap wins, the
stronger crease on a tie), and a tap in front of that surface only counts while what it sees lies
within `ContactAoReachNear..ReachFar` tap radii of the center point (`ContactAo.Reach`). A wall or
pebble beside the point is that close, the upper part of a post is not; with every occluder in reach
the crease is exactly the plain midpoint crease. The cost is that a corner seen at a grazing angle
keeps a band about that reach wide in the world rather than a tap radius wide on screen.
The Screen-Space AO setting off (`GameSettings.ContactAo`, factory default `PostProcessConfig.ContactAoEnabled`)
skips the pass entirely.

**Baked vertex AO floor.** The mesher's per-corner AO level (`ChunkFaceTables.VertexAO`, 0..3) becomes the
vertex shade through `ChunkFaceTables.AoBrightness`, a linear ramp from `LightingConfig.VertexAoFloor` to 1.
The shade multiplies all of the face's light (sun, sky and torch), so the darkest level must never be 0: before the
floor, a face with all four corners enclosed (the floor of a 1x1 shaft dug straight down) rendered pitch black
however much light reached its cell.

**Rarity chrome.** An item's rarity dresses its [E] list rows, its chest card rows and its hover
tooltip. `ui-fragment.glsl` has a `uChrome` mode with five vec4 uniforms (`uChromeBox`, `uChromeColor`,
`uChromeLayers`, `uChromeShape`, `uChromeMotion`). With `uChrome` 1 the quad is a row or the tooltip box:
`fTexCoord` runs 0..1 across it with y down, so the unit square needs no new vertex data. `RarityChromeRenderer`
(`Ui.Chrome`, built by `UIRenderer`) draws one such quad over the row or box fill and sets `uChrome` back to 0
right after it, so every rect, icon and text draw (and the DevStudio, where GL's default 0 holds) keeps the
plain path. The layers are a rarity-colored border band and a soft inner glow, both breathing by the pulse; a
wash fading in from the row's left or the tooltip's top; a slanted white sheen that sweeps across once a
`SheenPeriodSeconds` (`MathUtils.Sweep`, staggered `SheenRowStaggerSeconds` per row so it cascades down a list)
and rests between sweeps; and twinkling four-point sparkles in a hashed share of the cells, the hash rescaled so
the stars twinkle out of step. `RarityStyle.Of` maps a rarity to `Rarities.Color` and the layer strengths of
`RarityStyleConfig`: Common has none (no chrome draw, white name, the bevel's own rim), Uncommon the border and
wash, Rare adds the glow and the sheen, Epic the pulse, Legendary the sparkles. The time curves (the sweep, the
pulse, the twinkle phase) run on the CPU on the world's lighting clock; the shader does only the spatial work.
`RarityChrome` is the GL-free twin (`For` packs the uniforms, `Shade` is the fragment): the formula, not the bits,
since GPU `sin` differs (see the shader-sync row). A dimmed row (an
uncraftable recipe) draws it at `DimOpacity`; the row's accent bar stays its status (equipped, ready, a recipe
hit) on top. `visual-examples/inventory-rarity.json` (`VOXEL_TIME=147`) films every tier.

**Liquid bars.** The HUD's mana and stamina bars are one quad each of the ui program with `uLiquid` 1 (six vec4
uniforms, `uLiquidBox`/`Deep`/`Bright`/`Track`/`Flow`/`Shape`, and the vec2 `uLiquidRamp`), drawn by `LiquidBarRenderer` (`Ui.LiquidBars`),
which sets `uLiquid` back to 0 right after, like the chrome and the bevel. The quad is the whole bar, track and fill,
evaluated at art pixel centers (`LiquidBarConfig.PixelSize`, the bevel's), so the motion steps in the UI's grain. Left of
the fill edge is a tube of liquid: a top-lit profile, two value-noise layers drifting toward the edge at different
speeds and a gloss row, posterized to `LiquidBarConfig.RampSteps` colors between the style's deep and bright ones
with a 4x4 ordered dither on the art pixel grid, so the fill stays a closed pixel-art ramp and the flow shows as
dither bands crawling toward the edge.
The edge itself is white-hot, ripples a pixel either way and spills its glow onto the track; a pale ghost marks where
the bar stood before a drain and closes on the fill (`LiquidBar.StepGhost`). A full or an empty bar has no edge
(`LiquidBar.EdgeStrength`). `LiquidBar` (GL-free) packs the uniforms in `For` and owns every time curve (the scroll
offsets, wrapped at the noise period so they stay small, the pulse, the phase); the shader does only the spatial work
and has no C# port of its fragment. A `LiquidBarStyle` is a bar's colors and breath: `HudRenderer` holds the mana,
stamina and exhausted-stamina ones. `visual-examples/stamina.json` (`VOXEL_TIME=147`).

**The look: sprite pieces and pixel bevels.** What the UI is made of is one record, `UiLook` (`UI/Look/`): a sprite sheet and the
palette and `BevelStyle`s of everything drawn without a sprite. There is one for each `MaterialAge` (`UiLooks`: lashed oak, cast bronze,
riveted steel, magmasteel); `UiTheme.Look` is the one in use, set by `LookDirector` (see "The look follows the player's age" in
`launch-and-saves.md`). It changes in play, so nothing may keep a copy of a theme color: write `static Rgba X => Look...`, never
`static readonly`. `UiTheme` hands its colors to every screen; the signal colors (`AccentAmber`, `ReadyGreen`, `DangerRed`) are the theme's own.
A look is a sheet with the same pieces at the same places (`SkinSheet`; `tools/generate-ui-look-art.py` draws
`assets/textures/ui/looks/<look>.png` and `<look>-title.png`) and a `UiLook`. Two things differ by look: what sits on a big frame's
edges (`UiLook.Fittings`: the bronze's sprues, the steel's straps) and whether its plates are fastened at their ends (`SmallPlates`:
oak's cords, steel's rivets), when a button under 60 units wide takes the plain small plate instead (`SkinSheet.SmallOf`). Oak's running
metal is empty: in wood only the plate lights up. `visual-examples/ui-ages.json` films the same screens in all four. Both kinds of box are one quad of the ui program over the same 0..1
unit-square `fTexCoord` as the chrome, and both set `uBevel` back to 0 right after.
A **piece** (`uBevel` 2, `SkinRenderer`: `uSkinSlice`, `uSkinFrom`, `uSkinAccent`) is a nine-slice of the sheet: art pixels of
`Bevel.PixelSize` canvas units are counted in from the nearer edge inside a corner and repeat between the corners, so no pixel is
ever stretched; two pieces of one size blend (a plate lighting up) and an accent colors the rim and tints the face. The pieces are the big
frame with its corner bosses (`Bevel.Panel`, `DrawPanelFrame`; it reaches `SkinSheet.FrameOutset` out of the panel's box and its bosses
`FrameRoom` further, so neighboring panels keep that much apart, and a long edge carries the look's fittings), the slim frame of popups, notices, the
square minimap and DevStudio's panels (`SlimPanel`), the plates (rest, hover, polished, pressed, and the empty mold of a disabled button),
the item slot, and the main menu's taller entry plates, stem, branch, boss and running metal. `Floor` is the frame's middle alone, to
pave a whole screen with. The game's name is a picture beside the sheet (`UiLook.Title`).
**One outline per slot** (the user's rule): a slot is a dark well in one thin edge, on the bare background, with no rail or frame around the
hotbar or the offhand; the selected slot's stronger edge, and in the grid a rarity's rim, take the thin one's place (`ItemSlotRenderer`
draws both the hotbar's slots and the grid's cells). A marked field, tile or equipment slot is
`BevelStyle.Ringed`, which drops the box's own edge lines, so there is never a border inside a border.
A **bevel** (`uBevel` 1, `BevelRenderer`: `uBevelBox` size, pixel size and chamfer; `uBevelShape` outline and band widths; five
colors) is a card, well, field, tooltip, knob or bar: a dark outline, a light band along the top and left, a dark band along the bottom
and right and the fill's vertical gradient, crisp at any size; a corner's distance is the sum of its two edges' (an L1 staircase), which
cuts the corners by `Chamfer` pixels. A sunken box is the same with its band colors swapped.
`BevelRenderer` (`Ui.Bevel`) composes the widgets from both. What is picked (a tab, a page button, a toggle that is on: `Tab`, `Chip`) is a
polished plate lettered in `PlateInk`, and so is the one button a page is there for (`MainButton`: CREATE, SAVE); an unpicked tab is bare lettering. A button eases toward its hover plate over
`UiConfig.HoverEaseSeconds` (`HoverTweens`, keyed by the button's rect) and sinks by `UiConfig.PressDepth` while the left button is held
over it (`UIRenderer.PointerDown`); its accent (green confirm, red delete, amber to stand out) colors the rim. List rows have no box: a
`RowRule` line under each, a fill and a bright top line under the pointer or when picked, and an accent bar only for a status. The other shared widgets are a dialog (a dim over the screen and a panel), a sunken tile (a rune, a
study item, a recipe card) outlined in an accent when picked and lit under the pointer, a slider (`Slider`: a sunken
track, an amber fill and a knob, shared by the settings page and DevStudio), a bare scrollbar for a list that scrolls by
whole rows (`Scrollbar`), and a toggle whose face fills
with a dark shade of its accent while on (a pipe side's LINKED/CUT). A button's
label is the display font shrunk to fit, then the body font, and only then cut (a dense tool panel, DevStudio's,
asks for the body font outright so a row of buttons reads in one face). Page titles and section headers carry an
item or block icon beside them, named in one table (`HeaderIcons`, resolved through the content registry; a name that
no longer resolves just draws no icon). `Bevel` is the GL-free twin (`Classify`, `Shade`, `For`).

**UI text.** The UI has two faces (`UiFont`): kongtext for titles, buttons, tabs and counts and the narrower Pixel
Operator (CC0, `assets/fonts/PixelOperator.ttf`) for body text, which fits about half again as many characters.
`BitmapFont.MatchCapHeight` scales the body font so one draw scale gives the same digit cap height in both, so every
scale constant (`CountScale`, `HeadScale`) keeps its meaning; `UIRenderer.UseFont` switches the face every draw and
measure uses until its scope ends, and `Begin` resets it to the display face. Text that does not fit its box follows
one rule: the layout grows the box to its text where it can (`TextBlockRenderer.Measure` with an unbounded height),
else `TextBlock.Fit` wraps it, shrinks it down to `UiConfig.TextMinScaleShare`, and only then cuts the last line with an
ellipsis and reports it (`FittedBlock.Truncated`) so the caller can show the full text in a tooltip; a one-line label
(a button's) shrinks then cuts by `TextFit.SingleLine`.

**List-based UIs.** The inventory is a list of shared counts against a count capacity, never a grid of slots (a standing
rule; the hotbar is the only slot row): nothing in it has a position, and the player arranges nothing. Its grid view (below) is
another drawing of that same sorted list, not an exception. The [E] panel, its crafting list, the chest card and the other
list screens are built from one GL-free kit in `UI/Widgets/`: the geometry comes from a layout (`PanelFrameLayout` for
every panel and card frame, `ListRowLayout` for a list row's accent bar, icon, hotbar chip, fitted name, count, subline
and any trailing buttons, `TabStripLayout` for a row of equal tabs such as the filter chips and the side panel's pages,
`ScrollList` for row ranges and reveals), and the draw and the hit-test read the same rectangles, so a click lands on
what was drawn; a renderer keeps no geometry of its own. Rows draw through one method
(`InventoryPanelRenderer.DrawEntryRow`, shared by the inventory, recipe and chest lists). Motion is kept to small
interactions: a widget's look follows `WidgetStates.Of` (disabled, then pressed, then hover), hover eases
(`HoverTweens`, `BevelRenderer.HoverEase` for a list row), a held row or button presses in, the pick highlight
cross-fades from the last pick to the new one over `UiConfig.SelectionFadeSeconds` (`SelectionFade`), and a list's
scroll glides (`SmoothScroll`: the wheel, a track click and a reveal ease its target, a thumb drag or a reset jumps, and
the draw and the hit-test both read the shown offset, so a click mid-glide hits the row under it). A clicked row that is
only partly in view, and a keyboard-highlighted search hit, glide just far enough to show whole. Keyboard navigation
of the lists is out of scope. Layout rules are locked by GL-free layout and fit tests (no overflow at the narrowest panel,
hit-tests equal draw rects),
and the look by `visual-examples/inventory-ui.json` at `VOXEL_TIME=147` (see "VOXEL_SCRIPT" in `dev-tools.md`), filmed
before and after a UI change; a standalone UI preview tool was ruled out in favor of those scenario ops, which use the
real renderer.

**The inventory's grid view.** Two buttons right of the item search (`InventoryPanelLayout.ViewButton`,
`IconButtonRenderer.DrawChoice`) switch the [E] panel's list between rows and a grid (`GameSettings.InventoryGrid`, saved with
the settings; the entry at the top of the view stays there). A `ListShape` (how many entries, rows or cells) goes to every
`InventoryPanelLayout` question (`EntryAt`, `VisibleRange`, `OffsetToReveal`, the scrollbar), which answers for a grid from
`InventoryGridLayout`: an index names the same entry in both views, so the order, tabs, search, creative catalog and every click,
drag and key are one code path. A cell is a hotbar slot (`ItemSlotRenderer`, shared with `HudRenderer.DrawHotbar`) with the icon
and count, and the row's marks in a small form: the rarity chrome, the hotbar key or `W` for worn in green
(`SlotMarkers.Equipped`), a bow's shots, the durability bar; the name is the tooltip's (`InventoryGridRenderer`). A creative cell has no
grant buttons: a click grants 1, Shift 10, Ctrl 100 and Delete clears (Delete works over a row too), which its tooltip says. The
chest card and the recipe list have no grid. `InventoryGridLayoutTests`, `visual-examples/inventory-grid.json` (`VOXEL_TIME=147`).

**Round minimap clip.** `ui-fragment.glsl` drops every fragment outside `uClipCircle` (center x, center y, radius in
framebuffer pixels, `gl_FragCoord`'s space, y up) when its radius is above 0. `MapRenderer` sets it for the round
minimap's frame and map (carrying the canvas circle over the way `UiCanvas.ScissorRect` carries a rect, overlay
offset included) and puts it back to 0 right after, so every other UI draw stays unclipped; the square minimap uses a
scissor instead. A layer change's growing circle is the same clip in both shapes (its bright rim is a wider circle drawn
under it). See "Map and minimap" in `player-systems.md`.

**Selection outline pulse.** The targeted block's outline breathes between
`SelectionPulseMinOpacity` (70 %) and full opacity, one breath every `SelectionPulsePeriodSeconds`:
`selection-fragment.glsl` scales the outline's `uOpacity` by `1 - uPulseDepth * (0.5 + 0.5 sin)` of
`uTime`, and `SelectionPulse` is its GL-free twin (`Depth(mining)` is what
`SelectionPasses.RenderQueuedOutlines` uploads, `Opacity` the curve). While the block is being mined
(`LeftClickAction.IsBreaking`, passed as `RenderBlockSelection`'s `mining`) the depth is 0, so the
outline holds steady at full and the crack overlay stays readable; the face highlight (`uDisplayMix`
1) never pulses. The outline beams draw with back faces culled, so each pixel blends exactly one
face of a beam: with both faces blended an alpha `a` read as `1-(1-a)^2` and the breath all but
vanished. `visual-examples/selection-pulse.json` (`VOXEL_TIME=147`).

**Museum skeletons.** `FossilPasses` draws what stands on the museum pedestals (see "Museum pedestals" in `content-blocks-items.md`) in the
entity pass, instanced: one still mesh a part (`FossilMeshes`), a finished skeleton as a single mesh, each lit at its own middle, seen as far as
its chunks are loaded and in the shadow maps too. With a part in hand, each pedestal near by that would take it shows that part
alone, faint and pale, in its place (`RenderHeld`, after the clouds). `PedestalPlateRenderer` writes the plates (`WorldTextBatch`).

**One outline round a whole object.** Whatever fills several cells is outlined as one shape, with no line where two of its
cells or boxes meet (`Interaction/Outlines/OutlineShape`, GL-free): the edges of the union of all its boxes
(`HitboxUnionEdges`), or for a big water wheel two rings round its disc (`WheelShape.Rings`; `SelectionOutlineMesh` turns a
beam along any segment), since its boxes are strips nobody sees. It is drawn in two places by `SelectionPasses`:
- **round what stands** (`RenderBlockSelection`): `WholeBlock.OutlineAt`, the same outline from every cell of a two-cell
  block, a formed multiblock or a wheel. The face highlight, the cracks and the pop keep to `WholeBlock.BoxesAt`;
- **round what would stand** (`QueuePreview`): with a block of several cells in hand (`PlacementPlan.FillsSeveralCells`, read
  from `upperHalf`, `sideHalf` and `wheelRim`, never from ids), the outline of what a click would place, pale where it fits
  and all of it red where it does not (`GhostPass.LookOf`). `BlockPlacer.Preview` plans it with the very
  `PlacementPlanner.Plan` the placement writes from, so the two cannot disagree. Lines the object would hide if it
  stood there are left out (`HiddenLines`), or a waystone's many boxes read as a cage. A one-cell block has no such preview, nor
  is it shown while a held book shows a structure.

`OutlineShapeTests`, `visual-examples/joint-outline.json` (`VOXEL_TIME=147`).

**The outline over water and glass.** The face highlight, the cracks and the pops draw before the translucent pass, which
refracts and absorbs them with the block they lie on. The outline must not: drawn there it ended up in the scene copy, and
the water composed its bent, absorbed look and its reflection over it. So `SelectionPasses.RenderBlockSelection` only queues
the outline, and `RenderQueuedOutlines` draws it right after `TerrainPasses.RenderWorldTranslucent`, before the clouds and the
particles. Water, glass and ice write depth, which would hide it there, so the GL depth test is off for that draw and
`selection-fragment.glsl` (`uSceneDepthTest`, `uSceneDepth`) tests each fragment against the scene's depth copied just before
the translucent pass: solid terrain, entities and the held item still hide it. The pass takes that copy for the water's
refraction anyway; with an outline waiting and only glass or unseen water in view it copies the depth alone
(`outlineWaits`, `CopiedSceneDepth`), and with nothing translucent in view the outline takes the ordinary depth test. The
outline stands on the true cell, the one the click hits, so the refracted block can sit a few pixels off it.
`visual-examples/outline-water.json` (`VOXEL_TIME=147`) films it from above, from under water and through glass.

**Warm sun, cool shade.** The day's direct sun (`LightingConfig.DaySunSrgb`) is warm and the sky ambient
(`DayAmbientSrgb`, the hemispheric fill below) a brighter, cool blue, so a sunlit face reads warm and a face in shade
keeps its own green or brown, cooled, instead of a muddy gray; `FrameLighting.SetLighting` mixes them with their night
ends (`NightSunSrgb`, `NightAmbientSrgb`) by the dayness and decodes them.

**Sealed-room ambient.** Ambient is skylight bounce and nothing else: the world fragment scales the
hemispheric ambient, the ore and water sky mirrors, the forcefield film and the falling-leaf light by
`SkyGate(fSun)` (`fSun` itself, clamped), with no floor, so a fragment the sky does not reach (a sealed
tower or cave, `fSun` 0) is lit by torch, point and emissive light alone: no sky or ambient term follows the solar
clock (local lights keep their own variation, e.g. the block-light flicker). Before, a 12 % floor multiplied the day-varying `uAmbient`, so sealed rooms brightened by day.
Outdoors and under real openings the gate is the baked skylight gradient, which still follows the clock.
GL-free twin `SkyAmbient`.
Verified in-game with `visual-examples/sealed-room.json` (a 9x6x9 `tower_bricks` shell, `coversSky`: by `LightFlood`'s seeding rule sun is seeded at every
air cell at or above the terrain height unless a `coversSky` block covers it, so an ordinary roof does not
seal a room above the heightmap; the scenario writes with `setblock`, the player placement path was not traced or run),
at `VOXEL_TIME` 255 (lighting time ~310, sun elevation 0.94) and 1454 (~1507, -0.94). Interior skylight
sampled 0 at both times. Unlit interior ROI means before the fix: about (4.4, 5.7, 9.6) by day and (0.26, 0.37, 1.0) at night
(the ambient followed the clock); after: exactly 0 at both. A torch lights the room at both times and the open-air control
still follows the clock. In the tunnel of `sealed-ambient.json` the noon/night mean red differs (2.85 vs 3.24), but so does the same sun
2400 s later (255 vs 2655: 2.85 vs 3.31), consistent with the block-light flicker (`FlickAt`/`BlockFlicker`, scaling `torch`
where there is block light, driven by `uTime`, the lighting clock including `VOXEL_TIME`); other time-driven local terms were not
ruled out. Whole-frame means of the room shots include the selection highlight, so the interior ROI numbers are in the evidence bundle.

Limits of the sealed-room rule: it follows the baked skylight, so it only darkens what the light flood leaves at
sky 0. A roof of ordinary blocks over open terrain keeps its sun seeds (only `coversSky` blocks cover them; `setblock` and
`BlockPlacer` share `PlaceBlockAt`, so this is not a scenario artifact), and widening sky coverage was not part of this change. A
fragment with partial skylight is now slightly darker than before, since the floor is gone. The sea-level planar mirror reads
the sky, so a sealed fragment loses that local reflection, while local water and SSR still work. Distant fog and the local
flicker can still follow the clock. No test covers it;
the in-game evidence is a manual GPU A/B (`sealed-room.json`), not an automated GPU regression, and the twin is kept in step with
the shader by hand.

**Leaf backlight.** A leaf-sway face (bit 5: canopy leaves and rooted plants; `test-vertex.glsl`
hands the fragment the flag as the flat `fSwayFlag`, outside the guarded sway block) standing
between the eye and the sun glows warm, as if lit through: the world fragment adds
`albedo * LeafBacklightTint * sun` scaled by `LeafBacklightStrength` and a
`pow(dot(viewRay, sunDir), LeafBacklightPower)` lobe, gated by skylight, the cloud shadow, a risen
sun and dry eyes. Whether sunlight reaches the leaf from behind is the shadow map read
`LeafBacklightReachBlocks` toward the sun from it with the sun as the normal (the faces the eye sees
from the dark side read as self-shadowed at their own position), so a crown's thin, sunlit rim
lights up while leaves deep in its own shadow stay dark; the shadow pass is untouched.
`LeafBacklight.Weight` is the GL-free twin; `uLeafBacklight` 0 (the
DevStudio) switches it off. `visual-examples/leaf-backlight.json` (`VOXEL_TIME=1100`, a morning
sun behind an oak crown).

**Grass wind shimmer.** Soft bright bands lie across the wind on the grass tops and roll downwind
with the leaf sway's gusts: on a biome-tinted up face (bit 4, face 4; never a swaying face) the world fragment reads a crest pattern along `uWind` (normalized) at the
position less `uWindOffset` — the very offset the sway samples its gust wave at, which the fragment
stage now declares too — weights it by the sway's own gust (`0.6 + 0.4 sin(...)`) and brightens the
grass by `GrassShimmerStrength` of its own light, so the bands darken with shade and night. Bands
are `GrassShimmerWavelengthBlocks` apart and fade out between `GrassShimmerFadeNearBlocks` and
`GrassShimmerFadeFarBlocks`. `GrassShimmer` is the GL-free twin (its gust is `Wind.Gust`: banded, carried exactly by the gust offset, faded, grass tops only);
`uGrassShimmer` 0 switches it off. `visual-examples/grass-shimmer.json` (`VOXEL_TIME=147`, three
shots of one meadow 0.7 s apart).

**Sand wind ripples.** The up faces of a block flagged `windRipples` (sand, red sand) wear fine stripes
across the wind, like the ripples on a dune: the world fragment snaps its position to the tile's texel grid
(`SnowTexels`, so a stripe steps in whole texels like the art), reads a ripple phase along
`SandRippleWind` (the sand sea's wind, so the ripples parallel the dune crests) shifted by a slow
`ValueNoise` meander and a sine across the wind, and shapes each ripple as a long windward rise
(`SandRippleStossShare`) and a short lee. The face's lit color is scaled by
`1 + SandRippleStrength * fade * amplitude * shade`, where the shade is an ambient share
(`SandRippleAmbientShare`: crests lighter, troughs darker, left at night and in shadow) plus the sun on the
ripple's tilted sides (how far the sun lies upwind, gated by `fSun`, the shadow and the sun's intensity), so a
low sun along the wind draws them strongest, as at dusk on a real dune field; a second `ValueNoise` sets calm
and strong patches. Static (no wind animation). The shader takes up to four tiles as `uSandRippleLayers`
(`SandRipple.Layers`, -1 for an empty slot), each with how far a slice may lie from it (`uSandRippleReach`,
`SandRipple.Reach`), so the ripples run on over what sand lays on its neighbors ("Top spread" in `meshing-and-chunks.md`). Fades out between `SandRippleFadeNearBlocks` and
`SandRippleFadeFarBlocks`. `SandRipple` is the GL-free twin; `uSandRipple` 0 (the DevStudio)
switches it off. `visual-examples/desert-dunes.json` (`VOXEL_TIME=780`, a low sun).

**Lava glow pulse.** Lava is the fluid path's `isLava` (a water-flagged quad on the lava tile,
`uLavaLayer`), whose glow is worked out in display space and clipped there. After that clip the
glow is multiplied by `1 + LavaPulseStrength * (2 * field - 1)`, where the field (`LavaPulseField`)
is two octaves of the shader's `ValueNoise` drifting slowly against each other, so broad patches of
the surface brighten and dim over seconds on top of the existing fast sine pulse; applied in linear
light, the dim phase reaches the clipped molten texels too. `LavaPulse` is the GL-free twin (its
`Hash12`/`ValueNoise` are float ports of the shader's: bounded, identity at zero
strength, smooth, slow); `uLavaPulse` 0 (the DevStudio) switches it off. `lava.json` ends with
two shots of the pool 2.5 s apart (`pulse_a`, `pulse_b`).

**Fluid sheets.** Every fluid's tile is an animated `spritesheet` (`cols`, `rows`, `frames`, `fps`, `span`), declared by its block
(`data/blocks/fluids/`, `restoring_water.json`) or, for a liquid that only stands in vessels, by its molten material
(`data/molten/{milk,latex,creosote,tannin}.json`); a fluid that shares a tile (`skyfall`) declares nothing. `tools/generate-fluid-textures.py`
paints all but lava's (`SHEETS`: layout and palette of each) and a declaration must match what it prints. It writes `restoring_water` to
`blocks/garden/` and the other sheets to `blocks/fluids/`. Oil, deep mud and creosote use the Pixel Composer
field in `tools/arcana-fx-src/vapor.png` for motion, crossfaded across the loop and both tile edges. The block atlas and its material and emissive twins hold only the first frame of each
sheet, after all plain tiles. This is what a mesh carries and what the map, far terrain and unanimated draws show.

**Animation capacity.** Blocks and molten materials share 64 spritesheets (`MaxSheets` in `SheetUniforms` and
`test-fragment.glsl`) and 4,096 color layers. Budget `frames * span * span` layers per sheet. The current 16 sheets
use 1,992 layers, including 1,888 for fluids, 80 for lamps and the brazier, and 24 for the ember bed.
`TextureAtlas.BuildSheets` fills one array of up to 2,048 layers (`uSheetAtlas`, unit 14), then allocates a second
only for overflow (`uSheetOverflow`, unit 17). When one array suffices both samplers point to unit 14.
The split can fall inside a frame. `SampleSheet` and `SheetTexel` select the array after adding the tile offset,
so filtering, water caustics and unfiltered lava keys all use the same layer numbering.

`SheetUniforms.Init` uploads the table to each world program. `SheetOf(layer)` skips plain tiles with a comparison,
then searches the ordered block-atlas layers by binary search and picks the current frame by time.
`SheetPlace` picks the block of the pattern by world position. `FlowingSheet` moves it down a fall with the
fall scroll, and over a flowing top with two copies half a cycle apart, of which each texel shows one.
Water draws its tile as a film over its own look (`WaterRenderConfig.WaterFilm*`): a quiet skin of ripple cells and glints, each
texel as strong as it is bright, fading in broad patches and with distance so its repeat makes no grid. The alpha of the waters' tiles
is not opacity: water's is the caustic net above, restoring water's how much of the texel covers the water (128 none) and glows.
`visual-examples/fluid-textures.json` (`VOXEL_TIME=147`) shows all of them side by side.

**Lava texture.** `blocks/fluids/lava.png` is the lava block's `spritesheet` (`lava.json`: `cols`, `rows`, `frames`, `fps`
and `span`). One frame is a pattern `span` blocks wide and high (4, so a lake repeats every 4 blocks, not every
block): `TextureAtlas` slices each frame into `span * span` tile layers, row by row, frame after frame
(`TextureSheet.LayerOf`, `LayersPerFrame`, `LayerCount`; `SheetLayerName` names them) of the sheet array
(32 frames of 16 layers; see "Fluid sheets"). The mesh still carries
the plain lava tile; the fragment shader picks the frame by the clock and the block of the pattern by world
position in `LavaLookup(worldPos, uv, sheet, gradX, gradY)`, the one place a lava texel is read: the block
comes from the tile coordinate's whole part plus the face's constant offset to the world position along its
tangent and bitangent, so tops, sides and falls all lay the pattern out by world position and it is seamless
across blocks, chunks, the mirror and the far terrain; `textureGrad` with the undisplaced gradients keeps the
`fract` jump at a block edge off the coarse mips. A caller that drags the texture (the Magma Elemental's stir)
passes a displaced position and tile coordinate.
The shader does not show a lava texel as stored: a texel redder than it is green or blue counts as molten and is
doubled over an orange floor, a neutral one (rock) keeps its color. `LavaGlow` is the GL-free twin (`Molten`,
`Shown`, `ShownLinear`), so the texture is painted in the colors that come out right (dark and brown in an image
viewer), and what shows lava without the shader passes its color through it: `MapColors` paints a burning fluid
as `LavaGlow.ShownLinear` of its first frame's mean. `tools/generate-lava-texture.py` writes `lava.png`,
`lava.aseprite` (two layers: `melt`, the Worley plates and veins, and `rocks`, the floating crust laid over it)
and `lava_still.png` (one block of melt in display colors, which the molten metals tint and draw without the
glow); it draws in display colors and solves the glow backwards for the stored ones.
**Lava patches.** A 4-block repeat still lines up into a grid from high above, so `LavaLookup` varies the lake over
many blocks: a still heat field (`LavaHeatField`, value noise a dozen blocks across) cools the higher-ranked bright
plates one palette step in a cool patch and heats the lower-ranked dark ones in a hot patch, and `LavaRockShare`
sinks the higher-ranked rocks in a bare patch (the melt of another block of the pattern shows in their place). Whole
plates and rocks change, never a wash: the sheet's alpha is not opacity but a key the generator writes (255 a vein,
which never changes; then a band each for bright plates, dark plates and rocks, the rank counted up from the band's
first value), read unfiltered with `texelFetch`, and the change is added to the filtered color so far lava keeps its
mips. `LavaLookup` returns alpha 1. The ramp the plates step along is the generator's stored palette (`LAVA_RAMP`).
`LavaPatches` is the GL-free twin. No extra
atlas layers; two texel reads per lava fragment, up to two more on a sunk rock; no measurable frame cost on the
48x48 lake. The wiki plays the exporter's copy of the sheet in display colors (`SheetExporter`).
`visual-examples/lava-lake.json` (`VOXEL_TIME=147` or `1494`: a 48x48 lake, a fall and the boss in it) and
`lava-realms.json` (`VOXEL_TIME=294`: hell, the Magma Caverns, the volcano chamber).

**Lava stirs.** What moves in the lava (today the Magma Elemental) disturbs the real lava surface instead of drawing a
decal over it. A `LavaStir` (`Particles/LavaStirs`, GL-free) is a disc, or a ring band, with a drag (blocks along a flow), a
swirl (round its center), a heave (blocks, negative sags) and a heat (0..1); its weight falls from 1 in the middle to 0 at
its edge (`LavaStir.Weight`, the twin of `LavaStirWeight` in both world shader stages). `LavaStirSystem` holds the ones
their maker holds for a frame (`Hold`) and the ones left behind (`Leave`: they widen or close in and fade by themselves);
`LavaStirField` packs those within `LavaStirViewBlocks` of the eye, at most `LavaStirMax`, into `uLavaStirShape`/`Flow`/`Heat`
(`LavaStirUniforms`, from `RenderManager.LavaStirs`, packed in `Program.OnUpdate` beside the ripples). With the count at 0
(no boss near) neither stage does any work. `test-vertex.glsl` adds the summed heave to a lava surface vertex after
`LavaWaveHeight`: a pure function of world XZ, so chunk borders and shared corners cannot crack, applied only within
`LavaStirLevelBlocks` of the stir's height, and a lift is clamped `LavaStirCeiling` under the cell's top so it never stands
over footing level with the cell. `test-fragment.glsl` (up faces of lava only) evaluates the stirs at the texel center
(`SnowTexels` grid): the lava texture is sampled shifted by the drag (through `LavaLookup(worldPos, uv, ...)`, the one place
that turns a dragged world position into a texel, so a pattern chosen by world position plugs in there), a whole number of texels, cycling `LavaStirDragCyclesPerSecond`
with two copies half a cycle apart of which each texel shows one (no blending); the summed heat breaks the skin into
value-noise clumps that ride the drag, plates of crust (`LavaStirCrustColor`/`LavaStirCrustDarkColor`) and tears of
`LavaStirHotColor` that glow and bloom, all three from the lava tile's own palette, stored as the tile stores them (they are mixed in before the glow); and the heave's slope joins
`LavaWaveSlope` for the catch-light. Constants: `SurfaceShadingConfig.LavaStir*`; what the boss feeds it:
`JuiceConfig.MagmaStir*` (see "Volcano dungeon mobs" in `realm-mobs.md`). `visual-examples/volcano-boss-lava.json` (`VOXEL_TIME=294`) films it.

**Lava bubbles.** Bubbles swell out of open lava near the eye, strain, tear open and leave a ring and a few flung drops
(`Particles/LavaBubbles/`, tuning `LavaBubbleConfig`; cosmetic, each client for itself, never on a server).
`LavaBubbleSystem` (owned by `AmbientEffects`) picks random cells of what the mesher recorded (`Chunk.HotFluidVents`), the rate
following the open lava in range up to `MostPerSecond`, and takes one only where the whole dome stands on source lava with air
above and nothing falls away under the ring. `LavaBubble` is the life of one (GL-free: `TryDome`, `TryRing`). The nearest vent holds the `lava_simmer` loop.
`LavaBubbleRenderer` draws every dome, ring and drop as instances of one round mesh in a single draw, right after the
translucent pass (inside `SetGlow`): opaque pixels that write depth. `lava-bubble-vertex.glsl` bends the mesh and sets it on a
copy of `LavaWaveHeight`; it takes no lava stir, so the Magma Elemental keeps all of them. `lava-bubble-fragment.glsl` looks
the skin up by the way along it from the crown, in whole texels, picks one of three painted shades by the dome's normal and
tears by the texture's alpha (a rank, not opacity). The skin holds display colors, so it skips the `LavaGlow` step and only
follows the shimmer and `LavaPulse`; its molten texels bloom by `LavaBloomShare`. Art: `tools/generate-lava-bubble-texture.py`;
sound: `lava_bubble`. On the 48x48 lake it costs
under 0.2 ms CPU and about 0.02 ms GPU; it must not ask the driver for state (`glIsEnabled` cost 0.6 ms). `visual-examples/lava-bubbles.json` (`VOXEL_TIME=147` or `1494`).

**Oil surface.** Oil is the fluid path's `isOil` (a water-flagged quad on the oil tile, `uOilLayer`, in both stages).
The vertex stage gives it only a slow, low swell (`OilWaveHeight`, well under the water wave's lift, so
`ReflectionCull.VertexLiftBlocks` holds); the fragment stage skips the water model (no refraction, ripples, foam, flow
streaks or glitter) and draws an almost opaque, near-black diffuse surface: the tile (`oil_still.png`, dark swells
with broken violet, bronze and teal reflections) lit like an albedo, turned toward `uOilEdgeColor` where the scene copy's depth says the oil is thinner than
`uOilEdgeDepth` over its bed (the brown edge), a fresnel `SkySample` sheen off the swell's slope (`OilWaveSlope` times
`uOilNormalScale`), a faint thin-film hue cycle in the sky's light (`uOilSheen`), the sun's image (see "Sun on fluids"), and the lights
near it (`CatchLights`, shared with the lava, at `uOilCatchLight`/`uOilCatchPower`), so it reads at noon, at dusk and
by a torch. Constants `SurfaceShadingConfig.Oil*`. An eye inside oil sees its murk (see "Oil and the eye's murk" in
`player-systems.md`; `FrameLighting.EyeInMurk`/`MurkColor` replace the old lava-only fog). `visual-examples/oil.json`
(`VOXEL_TIME=270`, seed 1337) films a pool from afar at noon, close at dusk, by a held torch at night and from inside,
a poured bucket beside water, and the plastic recipe.

**Thrown fluid.** The splash of a body falling into a fluid (`FluidSplashPass`, shape in `FluidSplashMesh`) is drawn with the
world program as that fluid: its block's own tile, and the lava, oil, water or restoring branch as for a pool, so a change to a
fluid's texture or look carries over. Its vertices are `Vertex.Thrown`: the fluid alpha (254) with face code 6, whose water word
is an octahedral normal instead of a flow. `test-vertex.glsl` gives them no waves, runs them like a fall and passes `fThrown`
(1 + the foam in the red byte, 0 on all else; a constant 0 under `CHUNK_DRAW`). The fragment stage tears the foam share into
ragged texels (`ThrownFoam`: white on water, molten on lava, brown on oil), colors water as `uThrownDepth`
(`WaterRenderConfig.ThrownDepthBlocks`) of it, as no bed lies behind to measure to, and looks lava's pattern up by the skin's own
coordinate. It draws after the translucent pass, over the scene copy, which its presence asks for (`looseWaits`); with the eye
in water it draws before that pass instead, so the surface shows it from below.

**Channel water.** The water in the grooves of a Lost Garden's root channels is ordinary water too, drawn by `ChannelPass`
right after `TerrainPasses.RenderWorldTranslucent` from the quads `ChannelWater` builds each frame: the plain world program, a
draw a cell with its own light. It looks through this frame's scene copy, so `GatherWater` runs first and its answer
(`looseWaits`) makes the terrain pass take the copy even with no other water near. A groove holds a quarter of a block of
it, all but clear by the sea's numbers, so absorption and scatter are set to `ChannelDepthScale` times theirs and the foam band
to `ChannelFoamWidthBlocks`; the splashes, the only other fluid of that program, set their own. Its mirror is always the screen-space one. Heights are
whole numbers scaled down by the model matrix, since the vertex shader raises any other water vertex by the sea's waves.

**Restoring water.** The Lost Garden's fluid (`uRestoringLayer`, its tile's layer) is ordinary water, waves, refraction, fall
streaks and foam included, with a block at the end of the water branch: a milky veil (`uRestoringColor` by
`uRestoringLook.x`) and a light of its own (`uRestoringLight`, strength `.y`, bloom share `.z`) that follows the
veins of its tile, petaled rings opening on a pool and running down on a fall. Constants `SurfaceShadingConfig.Restoring*`; it
has no GL-free twin, being look alone. `visual-examples/garden-falls.json` films it.

**Waterfall foam.** Foam churns wherever moving water comes down onto flat water: under a fall, thin where a stream runs out
on a pool, never on bare ground or open still water. The mesher finds the feet (`Chunks/Meshing/FoamFeet`: a falling or flowing
cell that goes no further down, with a bit for each side that has open flat water before it, either beside it or one row below;
flat is a source, a submerged plant's cell or a sky island's laid stream) and keeps them as `Chunk.FoamFeet`. It also sets the
falling flag (`FallCode`) on the corners of flat tops a fall touches, never on a fall's own skirt. Two things read that:
the water branch of `test-fragment.glsl` lays hard patches of white on the texel grid there (`churn`, at any distance), and
`Particles/Foam/WaterFoam` (owned by `AmbientEffects`, tuning `WaterFoamConfig`) throws the puffs `foam_puff` and
`foam_cluster` along each foot's edges. How many, how large and how far they go rises with the drop, which it counts up the
column every `GatherSeconds`; far off they get fewer and larger. The puffs are gray, half see-through strips, tinted by the
fluid as it is drawn (`DrawnColor`: the water's scatter, or the restoring water's veil, by the `restores` flag; the cave
glow's color where the water glows) and lit by the light there: a change to the shader's water color belongs there too. They live in a `SpriteParticleSystem` of their own (`MaxPuffs`, `MaxPerSecond`),
drawn by one more call of the sprite particles' renderer. Each client derives it all from its own chunks; nothing on a server
or the wire. A 49-wide, 16-high fall at the cap costs about 0.5 ms a frame on a T1000. `FoamFeetTests`,
`visual-examples/waterfall-foam.json`.

**Shore waves.** One definition of where the shores are and when each wave comes, for everything drawn there (the fluid, what
spills, the ground). *Where*: `ShoreField` (`Effects/Water/Shores/`, GL-free) maps the 256x256 columns round the eye, a tile a
chunk column, wrapping by x and z. It finds the still surface of each column nearest the eye's height in the drawn chunks (`Scan`),
and `ShoreSolver` works out from the surfaces within 20 blocks, so tiles agree at their borders: the distance to the edge (above 0
on the fluid, under 0 on land), the strength (none in ponds under about 9 blocks across, channels, or beside flowing fluid; whole
from about 15), and the spill (whether the land there is level with the surface and reached over level land). `ChunkManager.ChunkMeshed`
marks a tile for a new look, so edits show within moments; `ShoreConfig.BudgetMs` bounds the work a frame. `ShorePass` holds
the two textures (`uShoreMap` and `uShoreLevel`, units 15 and 16, bound once) and the uniforms. *When*: the shore block of
test-vertex.glsl and test-fragment.glsl (byte-identical). `Shore s = ShoreAt(p.xz)` gives the distance, strength (0: nothing to do;
the fade at `ShoreConfig.FadeFarBlocks` is in it), spill, surface row and fluid number at a point; compare the row with the
fragment's own height (`abs(fWorldPos.y - s.level - 1.0) < 0.7`), as the map holds one surface a column.
`ShoreWave w = ShoreWaveAt(s, p.xz, 0.0)` gives the running wave: a point has it over it while `s.dist > w.front`;
`w.reach` is how far in it gets, `w.age` the seconds since it was back at the edge. At a wall `s.spill` is 0 while `s.strength` is
not, and the wave washes up it: the face is wet up to `ShoreSurface(s) + w.climb * w.up`, uneven along the wall, and the top of
a wall that ends at height `y` as far in as `ShoreOver(s, w, y)` blocks. With `1.0` for the last argument it is the wave
before, whose `reach`, `climb` and `age` tell how long ago a point was wet. Timing and strength vary along the shore and from wave to wave, and
rain and storms swell them (`uShoreSwell`). *Water's look*: the world vertex shader lifts the still surface by `ShoreLift` (level
with the sheet at a level edge, piled up at a wall) and the water branch adds its slope and `ShoreFoam`, a broken line at the
front with a lace behind it. `ShoreSheetPass` draws what leaves the surface, with `uShoreSheet` 1 after the translucent
pass: a quad on the top of every block a wave can spill over (`ShoreTile.Washed`), two blocks up every wall beside the fluid and on
the top of a wall one block high (`ShoreTile.Walls`, `ShoreWall`), of which the fragment stage keeps what the wave covers now, and four drops
a block of wall, which `ShoreDrop` in the vertex stage throws from a strong wave. The quads are rebuilt when `ShoreField.Version` moves.
None are drawn with the eye under water. The clock is the lighting clock, so players see the same waves. A fluid gets waves by
`flow.waves` in its block's JSON (`ShoreProfile`), up to 8 fluids; `room` there lowers the size a body needs, for a fluid whose
pools are small. `ShoreSolverTests`, `visual-examples/shore-waves.json`.

**Shore waves of the other fluids.** Lava, oil and restoring water run the same waves from their own `flow.waves`; `main` of
test-fragment.glsl works the wave out once for every fluid (`shore`, `wave`, `behindFront`, `shoreFoam`, `shoreRise`) before
the tile is looked up, and each branch draws it its way. With a `thickness` the sheet has a body: `ShoreSheetPass.AddSheet` cuts it into a
grid, the vertex stage stands it off the ground or wall by `ShoreThick`, round at the front, and lifts the surface to meet it, and the pattern is
pushed along with it (`shoreDrag`). *Lava* tears to `uLavaStirHot` along the front (`ShoreFoam`), and plates of crust grow on
what it pushed ashore. *Oil* has no foam (`foam` 0, so no drops either): a brown, glossy rim and hues that run with the wave. *Restoring
water* is water whose front shines. What stays on the ground is `flow.waves.mark` (`ShoreMark`): lava's glows in cracks and
cools to black, oil's is a dark stain with a film's faint colors that outlasts the next wave, restoring water's glows a little.
`visual-examples/fluid-shores.json`.

**Damp shores.** `ShoreDamp` in test-fragment.glsl (chunk programs only) tells from the shore field how damp the last two waves left a
point of the ground, on any block but fluids and ores: the land's top as far in as `w.reach` got, a wall's face up to `w.climb`, the
top of a low wall by `ShoreOver`, and uneven drips down a side face that drops from the shore's top. It has the sheet's outline
(the same texel grid and jitter) and dries in patches from the moment the wave drew back past the point, in
`ShoreConfig.DryFastest`..`DrySlowest` of the time from wave to wave: under 1, as the wave before the last is forgotten. Within
`EdgeDampBlocks` of the edge it stays `EdgeDamp` damp. Damp ground darkens to `DampDarken` (its own strength; a submerged
face keeps to `uWetDarken`, never both) and gets a richer color (`DampRichness`) and on tops a sheen of sky and sun (`DampSheen`) that goes before the darkness does. Where there are
no waves nothing is damp; `ShoreAt` leaves after one texture read there. These constants are water's, the default of every fluid's
`ShoreMark`; one that dries slower than a wave (`dry` over 1) makes `ShoreDamp` look at more of the waves before. `visual-examples/wet-shore.json`.

**Fraying falls.** A fluid with `flow.frays` (`skyfall`, the falls over the rims of the sky islands) thins on its way down until
nothing is left. A falling cell's level bits say how thin it is; `FluidEmitter` draws its sides alone, packs that cell's
thinness into the upper corners and the next cell's into the lower ones (`Vertex.EncodeWaterVeil`: bit 15 of the flow code, read
by the vertex shader as `fWaterFlow.z` 2 to 3), and draws a face between two cells of the fall where the one before is much
thinner, so whole water shows through the spray's holes. The fragment shader cuts the holes (`discard`) before it shades any
water, by streaks of noise that run down with the fall, and mixes the rest toward foam, lit from behind and in the shade too, as spray
scatters light. The stream's last cells carry a veil on their tops too, whole at the lip, and
foam toward it. The far LOD draws the sides too, its only
fluid sides (`LodVoxelMesher.EmitFalls`): its cells hold no state, so the thinness comes from how far down the run a cell lies
(`SkyFall.ThinnessAt`), and `LodCellRules` keeps a cell with two such blocks. `FallSpray` puffs mist (`FireParticleKind.Mist`) at the lip and the ends
(`Chunk.SprayVents`).

**Glass sheen.** Glass blocks and panes share the glass tile (`uGlassLayer`) and draw blended in the
translucent pass; at a graze they mirror the sky. The weight is `GlassSheenStrength` times the
Schlick fresnel of `|V.N|` (a face seen from inside the cube reads the same), the sky is `SkySample`
of the reflected ray blended to `uFogColor` by `uFogWet` and dimmed by skylight. Tinting the color
alone would vanish under glass's low tile alpha, so the sky is folded into the blend: the fragment
writes alpha `a + F - aF` (`glassAlpha`, which replaces `texAlpha` at the end) and color
`(c a (1 - F) + sky F) / alpha`, which straight-alpha blended over any background is exactly the
plain glass composite mixed toward the sky by F. `GlassSheen` is the GL-free twin; `uGlassSheen` 0 (the DevStudio) switches it off.
`visual-examples/glass-sheen.json` (`VOXEL_TIME=147`) places glass and panes on the frozen plain and
frames them head-on, grazing and from above.

**Forcefield shimmer.** The battle tower's roof dome (`tower_forcefield`, see "The sealed roof" under
"Battle tower") shares the translucent pass with glass and the fluids but is barely there: on its tile
(`uForcefieldLayer`) the world fragment swaps the albedo for the film's own color (`uForcefieldColor`,
`ForcefieldColor` decoded times `ForcefieldGlow`) under the scene's light with the face's normal taken
out (`fieldLight`: the ambient halfway between sky and ground, the sun at its mean side weight, so no
down-facing step of the dome reads as a dark square), so it dims at night and in shadow with everything
round it (self-lit, it glowed through the night once eye adaptation lifted it), and replaces the tile's
alpha (`fieldAlpha`, like `glassAlpha`) with `ForcefieldAlpha`: a bare film (`uForcefieldTerms.x`), a
rim that grows with the cube of `1 - |V.N|` (`.y`), a honeycomb in each face's own plane (`fTangent`,
`fBitangent`; `ForcefieldHexEdge`, `uForcefieldCells` cells a block) that shows only in patches drifting
on the shader's `ValueNoise` (`.z`), and a narrow band forever climbing the dome (`.w`); the honeycomb and the band fade
out over `uForcefieldFade` before a cell turns subpixel, so a far dome is only the film and its rim. The
tuning is `SurfaceShadingConfig.Forcefield*`; the shape literals (the lattice, the edge width, the
flicker and band rates) are written in both the shader and `ForcefieldShimmer`, its GL-free twin. `uForcefield` 0 (the DevStudio) leaves the plain
placeholder tile. Like glass it writes depth, so particles behind the dome are hidden.
`visual-examples/tower-dome.json` (`VOXEL_TIME=147`, and 1494 for night) films it.
When the altar's beam strikes the dome ("The forcefield's end" in `tower-and-bosses.md`) `ForcefieldStruck` adds to the
film by its distance from the hit (`uForcefieldHit`: the point and the seconds since, below 0 for none; reach in
`uForcefieldDissolve`): rings running out, a charge that lights the honeycomb behind the first of them, and then the film
thinning and going cell by honeycomb cell from the hit outward, each flaring just before its fragments are discarded. The
lit film is a deep blue and a crest or flare pale (`heat`). `ForcefieldDissolve` is its GL-free twin and also tells the
simulation when a block has no film left, so no cube ever pops. `Rendering/ForcefieldUniforms` uploads both parts; the
beam is its own pass (`BillboardPasses`, `tower-beam-fragment.glsl`), drawn before the translucent pass so it is seen
through the film. `visual-examples/tower-cinematic.json` films it.

Shaders (`assets/shaders/**/*.glsl`), textures (`assets/textures/**/*.png`), fonts (`assets/fonts/**/*.ttf`) and all content JSON (`assets/**/*.json` — blocks, items, loot tables, models) are copied to the output directory via `CopyToOutputDirectory` rules in the csproj — **new asset types/extensions need a matching `<None Update>` entry** or they won't be found at runtime. The JSON rule is a wildcard over the whole `assets` tree, so adding a block, item, loot table or model needs no csproj edit.

Assets are opened by **relative** path (`FileUtils.ReadFile("assets/shaders/...")`, `TextureAtlas.Build(gl, "assets/textures/blocks")` in `RenderManager.LoadResources`), so the app must be launched with a working directory that contains `assets/` — either the build output directory or `OpenGLTest/`. `dotnet run --project OpenGLTest/VoxelEngine.csproj` satisfies this (it runs from the project folder); launching the built executable from an arbitrary directory does not.

**Burning blocks.** A block on fire (`World.Fires`, see "Block fires") is drawn by `BlockFireRenderer`
(`Rendering/Overlays/`, owned by `RenderManager`, called through `BillboardPasses.RenderBlockFires` just before the
fire particles, inside the glow pass so its light blooms) from the cell's **own mesh**: `CellMesher.TryMesh` gives the
quads the chunk draws for that cell (a stair's steps, a fence's post and rails, a trunk's taper, only the faces a
neighbor leaves bare), and the GL-free `BlockFireGeometry` turns them into `FireVertex` quads: a **char quad** on
every face (the face's own UV and atlas layer, lifted a hair, skipped on swaying leaves and plants), a **flame sheet**
standing off every side face over its whole width (a slanted quad, such as a cross plant's diagonal, keeps its own
plane: one sheet through its middle, as wide and tall as the quad, for both of its sides; the leaf fringe's fins, which
name the face they grow from, count as that face), and two crossed, tapered sheets on every top face, their height by
the face's width (`TopHeight`), so a fence post carries a small flame and a plank block a tall one. A spark (a strike on
a block that does not burn) is one small crossed flame on the struck face (`AppendSpark`), and a burning block the
chunk does not draw (a chest) gets sheets round a box (`AppendBox`). All cells share one dynamic vertex buffer and
**two draws**: the char blended with a polygon offset and no depth write, then the flames as opaque cutout pixels that
write depth, so nothing is sorted. A cell is meshed when it catches and again every `RefreshSeconds` (a few cells a
frame), which is how a face bared by a burnt neighbor gets its flames; the buffer is rebuilt only when the set or a
cell's geometry changed, and the draw skips everything past `FireConfig.DrawDistance` and `MaxDrawnCells`. Measured
with 560 burning cells in view: 1.63 ms a frame against 1.44 ms with none. `block-fire-fragment.glsl` keeps to the
blocks' 32-texel grid with hard pixels and the hearth flame's six-color ramp (`fire-particle-fragment.glsl`): the char
creeps in texel by texel from hashed seeds (a brown scorch ahead of a flickering ember front, charcoal black behind it
with a few glowing cracks), following the face's alpha cutout; the flames are stepped at 12 frames a second, three
rolling waves and a per-column jitter shaping the tongues, hotter toward the foot, with flecks torn off the tips; a
side sheet stays low so the face shows, and every sheet rises in its first 0.7 s and sinks as the block gives out.
Both write the glow buffer. `BlockFireEffects` (`Particles/`) adds embers and smoke through the campfire's
`FireParticleSystem` on a fixed budget (`Rate`: per-cell rates until `MaxParticlesPerSecond`), the end of each fire
(`BlockFireManager.TakeEnds`: a collapse into embers, ash and smoke for a block burnt through, steam for one doused),
and up to `MaxLights` warm, flickering point lights, one per cluster of burning cells nearest the eye
(`LightClusterBlocks`), into `AmbientEffects.LightCells`. All of it reads only the burning set, so a client's mirror
looks the same as singleplayer.
