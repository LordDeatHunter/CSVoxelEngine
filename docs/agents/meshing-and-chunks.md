# Meshing and chunk drawing

The vertex layout and texture arrays, the material atlas, the greedy chunk mesher, sky cover, biome tint, chunk drawing through indirect multi-draw and the Hi-Z occlusion cull.

**Textures and the vertex layout.** Every texture a `Vertex`-layout mesh samples is a
`TEXTURE_2D_ARRAY` (`TextureLoader.Upload`/`UploadArray`): the block atlas has one slice per
`assets/textures/blocks/<group>/*.png` in sorted file-name order (`TextureAtlas.TileOf(name)` returns the
slice as a `ushort`, `BlockType.FaceTiles/Top/Bottom/Side` hold it), and item sprites, the font,
the crosshair and the sun are single-slice arrays on layer 0. **Item sprites are authored at 32x32** (and so are the block
tiles); the only exception is the six large sword sprites at 42x42 (iron, tin and bronze, swords and heads), whose blade is longer than a 32px frame. The
extruded sprite is built from the file's own pixel size (its thickness is `size / width * 2`, `SpritePose.HalfThickness`),
so one sprite's size never depends on another's. All eight world/shadow/UI/sun
shaders therefore declare `sampler2DArray` and read `vec3(fTexCoord, float(fLayer))`; there is
no 2D-texture path for meshes. `Vertex` is 32 bytes: position (3 floats), packed rgba, **UV as
two floats in tile units** (0..1 across one tile, 0..W across a quad merged over W cells — the
sampler's REPEAT tiles it, so UVs are never atlas-absolute), sun/block bytes at 24-25, bytes
26-27 read by GL as **one integer ushort** at attribute location 5 (`Normal` + `LightTint`: bits
0-2 face, 3 submerged, 4 biome tint (`IsBiomeTinted`), 5 sway, 6-15 the 10-bit block-light tint code, `Vertex.BlockTint`,
`IsSwaying`; attribute 6 is gone; on a sway vertex the **alpha byte is its sway weight**,
`Vertex.SwayWeight`/`EncodeSwayWeight`: 255 on canopy leaves, eased from 0 at a rooted plant's base
to 255 at its tip, never 253/254, and the vertex shader hands the fragment an alpha of 1, so
the exact-byte water/opaque-foliage flags only ever see non-swaying vertices; the one exception is a closed-style (fast or balanced)
canopy leaf, which keeps `Vertex.OpaqueFoliageAlpha` (253), sways at full weight and hands the flag on, see "Leaf fringe";
252, `Vertex.OneSidedAlpha`, flags a one-sided translucent face, see "Translucent solids"), the `ushort Layer` at 28 (attribute location 7, an integer attribute) and the `ushort
WaterSurface` at 30 (attribute location 8, also integer): the baked water surface over a
submerged face in quarter blocks (`Vertex.EncodeWaterSurface`, 0 on dry terrain). On a dry swaying vertex of a plant
that stands in the ground it holds the plant's `StemCode` (`Vertex.IsRooted`, see "Plants move away" in `rendering.md`). On a dry vertex whose normal is off the
axes (a sloped entity model's face, a facet of a crystal or an ore rock), face code 6 repurposes
that word for the two bytes of an octahedral normal. `Vertex.SetModelNormal` packs the direction and
`test-vertex.glsl` unfolds it, in the chunk programs too, with a tangent frame to match; the one fluid vertex
with that code is a splash's (`Vertex.Thrown`, see "Thrown fluid" in `rendering.md`). Axis-aligned normals keep codes 0–5. The mesher
gets it from `WaterSurfaceCodes.SubmergedSurfaceCode`, which walks the fluid column in the padded snapshot and
resolves a column that leaves the snapshot from the build's resolved `ColumnTerrain.WaterLevel`
(`MeshScratch.Columns`, worldgen or streamed, see "Chunk meshing"); it rides the greedy key
as a 7-bit code in bits 25-31 (`GreedyKey`), so a merge never crosses two water surfaces. On a **fluid** quad
(alpha 254) the same ushort means something else: the per-corner flow code
(`Vertex.EncodeWaterFlow` of `FluidFlow.Corner`, signed 7-bit X and Z plus a falling bit, 0 =
still), one per vertex so neighboring cells agree at shared corners. A surface also has the falling bit at the corners a fall comes
down beside. That is safe only because
the shader reads the surface meaning exclusively on non-water submerged faces. Baked model
quads (`BakedQuad.Uvs` + `.Tile`) and every procedural emitter go through `ChunkFaceTables.TiledUv(face,
local, extent)`, the single definition of per-face texture orientation; `CropUv` is its
extent-1 case. Bind these textures with `TextureTarget.Texture2DArray`.
The block and material atlases sample their mip chains (`TextureLoader.UploadArray(...,
sampleMips: true)`: min filter `NearestMipmapLinear` plus `AtlasAnisotropy`, mag stays `Nearest`,
so close blocks keep crisp pixels while distant ground stops sparkling); every other texture stays
plain `Nearest`. Right after `ContentRegistry.BakeModels`, `TextureAtlas.ApplyCutoutMips`
overwrites levels 1..n of every tile a cutout block wears (`BlockType.CutoutTiles`) with a
`CutoutMipmap` chain whose alpha is rescaled per level to keep the coverage at
`LightingConfig.AlphaCutoff` that level 0 has, so leaf canopies do not thin with distance.

**The material atlas.** `assets/textures/blocks_material/` holds a second `TEXTURE_2D_ARRAY`
(`TextureAtlas.BuildMaterial`, texture unit 6) that is *index-parallel* to the block atlas: slice
`i` describes the same tile as atlas slice `i`, so the world shader's existing `fLayer` addresses
both and nothing new rides the vertex. RGB is a tangent-space normal and A a metallic multiplier;
a tile with no file there gets a flat `(128, 128, 255, 255)` default, which is why only the three
reflective ores need art. **Put normal maps in that sibling folder, never in
`assets/textures/blocks/`** - `TextureAtlas.Load` globs `*.png` unfiltered, in every group folder, so a file dropped in
there becomes an extra atlas slice and renumbers every tile after it.

How reflective each slice is comes from the owning block's `material` JSON, gathered by
`TileMaterials.Build` during `ContentRegistry.BakeModels` into one `vec4` per slice (metallic,
roughness, normal strength, and in `w` the emissive strength the block's `emissive` JSON spreads over the
tiles it is drawn with, `BlockType.WornTiles`; see "Emissive textures") and uploaded as
an SSBO at binding 1 (binding 0 is `ChunkDrawBatch`'s `ChunkInfo`) whenever any tile is reflective or
emissive (`TileMaterials.AnyMaterial`). Material is keyed by tile rather
than by block precisely so the feature stays off the vertex - no new attribute, no wider `Vertex`,
no change to the greedy merge key - at the cost that two blocks sharing a texture share its
material, which `TileMaterials.Build` warns about instead of silently resolving. `uMaterialCount`
is the switch for the whole path and stays 0 wherever the buffer is not bound (the DevStudio
loads the same shaders), so an unbound buffer is never read. `test-vertex.glsl` emits the `fTangent`
/ `fBitangent` frame the normal map is read in, and it has to agree with `ChunkFaceTables.TiledUv`'s per-face
UV orientation or the relief comes out rotated or mirrored per face. `visual-examples/ores.json` is the screenshot check, and wants a `VOXEL_TIME` since the highlight
tracks the sun. The ore body darkens by `metallic * 0.6` and the sun highlight, added in linear light,
is scaled by `SurfaceShadingConfig.OreSpecLinearScale` (`uOreSpecScale`), because the sRGB encode
lifts an add on the near-black body far more than it did in display space and smeared coal's
specks into gray. Every other (non-ore, non-water) tile is plain diffuse: the SH-23 grazing sky
rim was removed because it tinted grazing foliage teal. The one exception is the **snow sparkle**,
not part of the material system: the snow block's tile (`uSnowLayer`, its `Top`, set in
`InitWorldProgram`; `uSnowSparkle` 0 switches it off, as in the DevStudio) gets a separate term
(`SnowGlint`): a `SnowSparkleDensity` share of texels, hashed (`Pcg3d`) from the texel's place on
the face's own plane in texture-pixel space (`SnowTexels` must equal the tile size), carries a random cosine-weighted facet, and its whole texel flashes with
`SnowSparkleStrength` of the sun while the eye/sun half vector lines up with it, so glints move with
the camera. Gated by skylight, a thresholded shadow and cloud shadow (no dimmed glints in a shadow
the low sun has faded), the sun on the face's side, distance (gone by 36 blocks) and a grazing view.
Sunlit snow sits ~2x past the tonemap clip for most of a day, so the glints only read when it is
under the clip, i.e. a low sun: `visual-examples/snow-sparkle.json` at `VOXEL_TIME=405`.

The **ice glint** is a second such tile term, on the ice block's tile (`uIceLayer`; `uIceGlint` 0
switches it off, as in the DevStudio): a fresnel sheen of the sky the face mirrors
(`SkySample` of the reflected view ray, blended to `uFogColor` by `uFogWet`, dimmed by skylight)
mixed over the lit ice by `IceSheenStrength * Schlick`, the way the ore mixes its sky, plus a
Blinn sun highlight (`IceGlintShine`) of `IceGlintStrength` times the direct sun, added in linear
light and gated by skylight, the shadow and cloud shadow and the sun on the face's side. Ice is
see-through (its tile alpha is partial, see "Translucent solids"), so like the glass sheen the sky
is folded into the blend (`iceAlpha = a + F - aF`, the color as `GlassSheen.Color`) and the
highlight is divided by that alpha, so both show at full strength over what the ice lets through. Twin
`IceGlint` (`SheenWeight`, `Highlight`); `visual-examples/ice-glint.json` at
`VOXEL_TIME=405` places a patch of ice on the frozen plain and frames the highlight, the grazing
sheen and an overhead view.

The **ore glint** rides the material path itself (`oreTile`, a non-zero `material.metallic`,
inside the near fade): an `OreGlintDensity` share of the texels, hashed with `Pcg3d` from the
texel's place on the face's plane exactly like the snow glint (salted so the two never pick the same
texels), are sparkle centers, counted only where the material mask (the material atlas alpha, sampled
at the center) reaches `OreGlintGrainMask`, so the stone around the grains never sparkles. Each runs
its own cycle (`OreGlintPeriodMin..MaxSeconds`, hashed phase) and is lit for `OreGlintActiveShare` of
it in three pixel-art frames: a dot, a plus (the center and its four neighbors) and the plus without
its center, then dark (`OreGlintLevel` in the shader holds the frame brightness table, twin
`OreGlint.Level`); a fragment checks its own texel and its four neighbors as centers. Added faintly as
`OreGlintStrength` times the direct sun in the ore's hue leaned `OreGlintWhiteMix` toward white. Gated like the snow glint by skylight, a thresholded
shadow and cloud shadow and the sun on the face's side, and faded out between
`OreGlintFadeNearBlocks` and `OreGlintFadeFarBlocks`, so ore in a cave (no skylight) never glints.
Twin `OreGlint` (`IsGrain`, `Cycle`, `Frame`, `Level`, `Gate`); `uOreGlint` 0
switches it off. `visual-examples/ore-glint.json` (`VOXEL_TIME=147`) sets coal, malachite and
obsidian floating in the open air above the frozen plain and takes eight shots 0.15 s apart.

**Chunk meshing.** The column terrain a build reads (heights for the sun seeding, water levels,
the tint climate) comes from the 3x3 chunk columns around it, resolved once:
`ChunkMeshBuilder.GenerateMeshData` (behind `Chunk.GenerateMeshData`, the one caller of `GenerateMeshDataFromSnapshot`), right after the neighbor resolve and the empty/enclosed early
return, fills `MeshScratch.Columns` (`dx * 3 + dz` order) through
`ChunkLighting.FillColumns(chunkManager.ColumnSource, ...)`, and the sun seeding, the water-surface
codes and the tint fields all read that array (only the pebble, branch-pile and untouched-snow
emitters still read seed-hashed worldgen per cell, see the multiplayer "Known gaps"); a missing
streamed column makes the build return `null`, which the caller treats like a vanished neighbor
(see the threading rules).
`ChunkMeshBuilder.GenerateMeshDataFromSnapshot` runs two passes over the padded 18³
block snapshot. The id snapshots (the padded `ushort[]` and the light flood's id copy, both rented
from `ArrayPool<ushort>`) are dense `ushort`, decoded from the palette storage (`ChunkBlocks`, see the
threading rules) of each chunk in the neighborhood, captured once per build in `MeshScratch.NeighborBlocks`
(`TryResolveNeighbors` fills it beside `Neighbors`/`NeighborStates`): `FillPaddedSnapshot` copies each row's
16 middle cells with one `ChunkBlocks.CopyRun` (a fill for a Uniform storage, a gather for an Indexed one, a
span copy for a Direct one) and reads the two halo cells with `Get`, and `ChunkLighting.FillLightSnapshot`
copies its runs with `CopyRun` the same way. The per-voxel pass reads ids from the padded snapshot, never
the live chunk, so one build sees one consistent set of cells. The state, sun and block-light snapshots
stay `byte`. The enclosed early return (`IsFullyEnclosed`: a full chunk whose cells all occlude and whose
six face neighbors seal the shared planes builds nothing, not even a light volume) answers from the palette
first: a Uniform or Indexed storage whose every `IdSpan` id occludes passes in O(1) or a palette's length,
and a face neighbor whose palette all occludes seals its face; otherwise (a stale air entry left by edits,
a real non-occluder, any Direct storage) it falls back to the exact scan of the chunk's cells and of the
neighbor's facing 16x16 plane, so a solid chunk built by edits keeps the skip. The binary greedy pass (`EmitGreedyFaces`, scratch in the `[ThreadStatic]`
`MeshScratch`) takes every block flagged `BlockType.IsGreedy`: a `Model`-renderer block whose
baked model is exactly the six untransformed cube faces (`ModelBakeSteps.BakesGreedy`; all four
built-in parents qualify, so stone, dirt, grass, logs, lamps, leaves and glass all do). It
builds per-axis bit columns of greedy and occluding cells, finds visible faces with one
shift-and-mask per column (the halo bits cull border faces exactly like the neighbor read),
keys each face by one int (`GreedyKey`: block id in bits 0-15, the four 2-bit corner AO values
in 16-23, the submerged flag in 24, a submerged face's 7-bit water surface code in 25-31; bit 31
may make it negative, which is safe because the plane table hashes it as `(uint)key` and an
empty slot is entry 0) and by the four corner
**smooth light** sums (Minecraft smooth lighting, `ChunkLighting.SmoothCornerLight`): each corner's sun
and lamp light is summed over the front cell plus the same side/side/corner cells AO reads (a
side that blocks light, or a corner behind two blocked sides, is replaced by the front cell, so
an occluder darkens only through AO and light never leaks round a sealed diagonal), one exact
0..60 sum per channel, 12 bits a corner, traveling in a parallel 48-bit key
(`MeshScratch.PlaneLightKeys`) beside the int key, plus a 10-bit per-corner **tint code** in a
third, 40-bit key (`MeshScratch.PlaneTintKeys`). **Colored block light** is a dominant-color
palette tint, not RGB propagation: each block-light cell stores `level | slot << 4` (level bits
0-3, `BlockLightPalette` slot bits 4-6, so every level read masks `& 15`), seeded from
`BlockType.LightSlot`; a chunk with no tinted seed runs the unchanged `SpreadLight`, one with any
runs its twin `SpreadBlockLight`, where the brighter source wins and a tie at equal level goes to
the **lower slot** (re-queued so it propagates), which makes the result depend only on the seed
set, never on BFS order. Both floods stop spreading from a cell whose level is at or under its Manhattan distance
to the **read box** (the chunk's cells plus `ChunkLighting.ReadMargin`, the one cell the corner samples reach past
them; the per-cell `SpreadFloor` table): no path is shorter than that distance, so such a cell cannot light a read
cell, while every cell on a path that does is above it. The read box therefore matches the full flood byte for byte,
color slots included, and the rest of the 46^3 volume is left partial and must never be read (`LightFloodTests`
compares the read box against a naive full flood; cave and hell builds ~29% cheaper in game, 2026-12-01).
The seeding is cheap too: `RaiseSeedsUnderSkyCover` and `SeedSun` walk whole z rows (contiguous memory) instead of
columns, a row of plain air skips the cover test in one vectorized check, and a row above every start and lateral start
of its x plane is one 46-byte fill with nothing queued; the lamp scan reads only the neighborhood slots whose palette
can hold an emitter (`ChunkLighting.EmitterChunks`, called after the snapshot copy since palettes are append-only) and
searches their rows for the up to `MaxLampIds` emitting ids those palettes list with a vectorized `IndexOfAny`. Neither
changes the result, since the flood depends on the seed set alone, never on its order.
`SmoothCornerLight` resolves the corner's four (level, slot) samples
through `LightTint.FromSamples` into `slotA | slotB << 3 | q << 6`, B's share being `q / 30`
(`LightTint.WeightDivisor`, t ≤ 0.5, canonical so equal mixes give equal codes), returned in
bits 12-21 of the corner code; the merge never crosses a tint change either, and the shader
lerps the decoded colors linearly, so greedy output stays pixel-identical. A red and a blue
pool therefore meet at a border softened over about a cell rather than adding up to purple.
`FaceLight` and the fluid corner light carry the tint into the procedural emitters (a blocked
fluid sample takes the lowest slot among the brightest open ones), the published light
snapshot gains a slot half (length `2 * BlockCount`) only in chunks that had a tinted seed, so
`EntityLight` hands entities an `EntityLightSample.Tint`, and the LOD bakes code 0. Uniform light gives `4L/60 == L/15`, so a
uniformly lit face is byte-identical to the old one-sample-per-face light. It gathers each key's
faces per depth slice into a 16×16 bit plane and merges rectangles — but only along an axis
where the key's AO and both corner lights are constant, so the merged quad's interpolated shade
and light equal the per-cell values exactly. Merged quads carry UVs 0..W / 0..H in tile units
(`TiledUv`) and the sampler's REPEAT tiles them. The per-voxel loop then skips greedy cells and
emits everything else as before (tree wood — `TreeWoodEmitter.EmitTreeWood`'s node box and connecting tubes
for a thin cell, `TreeWoodEmitter.EmitRimWood`'s stair-stepped `TreeWoodShape.RimBoxes` for a beveled
pixel-rim trunk shell — pebbles, fluids, any model with cropped or rotated UVs); its full, shaded,
culled cube faces use the same corner rule, and the procedural emitters (tree wood, pebbles, branch
piles, snow layers) bilinearly interpolate the smooth corner light
of the cell face they sample (`FaceLight`, flat where that face's front neighbor occludes). A snow layer drops a side facing an opaque cube or snow at least as deep, and a full stack's top under an opaque cube or more snow (`StackEmitter.SnowFaceHidden`); its bottom draws, at any depth, only over a cell that does not occlude (ice, glass, leaves), so the snow on a frozen lake still covers the ice seen from below.

**Translucent solids.** A `translucent` block (glass, ice, the forcefield) meshes into the blended
lists with the fluids and draws in the sorted translucent pass, which writes depth, keeps both faces
and sorts only whole chunks back to front. Two rules keep a solid tinted volume such as ice right
inside that pass. A `oneSided` block (`BlockType.OneSided`, ice) gives every cube-face vertex the
alpha byte `Vertex.OneSidedAlpha` (252, through `LeafStyle.FaceAlpha`, so the greedy pass and the
per-cell replay agree) and the world fragment discards such a fragment when `!gl_FrontFacing`, so only
the faces toward the eye blend (without it the cube's far side blended in behind the near one only
where it happened to draw first); glass keeps both sides. And `ChunkMeshBuilder.DrawGreedyBlendedLast`
moves the greedy pass's blended quads behind the per-cell ones (a rotation of whole quads, winding
untouched), so a frozen lake's water surface draws before its ice lid and the ice blends
over it instead of hiding it by depth. `cullSelf` hides the faces between two cells of the same
block; ice against water keeps both its face and the water's. Under water the surface's Snell window
still samples the scene copy taken before this pass, so ice seen from below shows only what lies
past it (the snow cover, the sky). `visual-examples/ice-translucent.json`
(`VOXEL_TIME=147`) films a snow-capped frozen lake with a cleared patch, the frost ice spikes and a
placed ice block beside stone.
Fluids average each corner over the same own/dx/dz/diagonal cells `CornerHeight` reads, with a
blocked cell replaced by the brightest open one, an order-independent rule so neighboring fluid
cells agree at every shared corner. `GenerateMeshData(manager, greedy: false)` is the test seam;
`GreedyMeshingTests` rasterizes both outputs into unit cell faces and requires them to be equal. Because a merge never crosses a
lighting or AO difference, this world's rough noise terrain and leaf canopies only give ~15-20 %
fewer vertices (`plans/PERF.md` item 11), not the 5-10× of flat worlds; smooth light left that
almost untouched (+0.2 % vertices over eight sampled surface and cave chunks, mesh-build time
within noise), since generated terrain is mostly uniformly lit and only lamp and shadow
gradients split merges.
The six-quad geometry count tests use `MeshTestWorld.DarkRoofArea`: a stone roof across the
light volume and matching flat column heights make their actual sunlight and block light
uniformly zero. Merely placing test blocks high above generated terrain is insufficient,
because opaque blocks still shade the faces beneath them. Light-gradient and roof tests keep
the normal `WalledArea` fixture.

**32-bit chunk indices.** A chunk's index lists are `uint` (`ChunkMeshData`, `MeshBufferPool`, every emitter's
`List<uint>`/`ref uint indexOffset`) and drawn with
`DrawElementsType.UnsignedInt` (`ChunkDrawBatch`), so no build has a vertex limit. A dense chunk needs it: a snowy
spruce forest with Fancy leaves (open leaf faces, fringe fins, snow on the leaves) passes 65,536 vertices, and the
old `ushort` lists stopped emitting there, which dropped the chunk's last-built quads (the per-cell logs and snow
layers, built after the greedy faces) while the cells stayed solid. The meshes that reuse the emitters (the mining pop's
`BlockPopGeometry`, `CellMesher`, `BlockCubeCache`'s debris and drop cubes, a felled tree) go through `Mesh`'s `uint`
constructor. The far LOD shares the pool's lists but stops a region at `LodRegion.MaxVertices` (196,608), so it fits one `LodNetCodec`
transfer. `GreedyMeshingTests` (`AFullLeafChunkDrawsEveryFaceOnBothPaths`,
`AChunkOfManyQuadShapesDrawsEveryCell`).

**Chests are not meshed.** A chest block (`BlockType.Chest`) emits no quads: `GenerateMeshDataFromSnapshot` records its
cell in `ChunkMeshData.ChestCells` (local `Chunk.Idx` indices, published as `Chunk.ChestCells` like the flame points) and
the entity pass draws it from the shared chest model with its lid as it stands (`ChestPasses`, see "Chest model and lid").
`ChunkRenderLists.ChestChunks` (`ChunkManager.ChestChunks`) lists the chunks with one, apart from `Renderable`, because a
chunk holding nothing but a chest has no mesh at all.

**Sky cover.** Sun seeds start at each column's terrain height, which stays unchanged because far LOD, water and
spawns read it. `ChunkLighting.RaiseSeedsUnderSkyCover` also scans each light-volume column from the top and moves its
first seed above the highest block that does not pass light. Ordinary opaque roofs and generated overhangs therefore
shade the cells below, including battle-tower interiors; glass, leaves, fluids and partial blocks still pass sky light.
The scan uses the blocks already in the mesh snapshot, with no saved light or wire change. Placement and removal use
the existing 15-block dirty radius to relight loaded chunks, but only when the swap changes light or shadow
(`ChunkMeshScheduler.MarkEditDirty`, the rule `ChunkCellCache.ChangesLightOrShadow` the random ticks and the bucket
share): breaking a flower or placing glass into air queues just the chunks the cell touches, not the ~26 in radius,
because the flood reads nothing of a cell but its emission, color slot and light passing. The light volume extends only 15 cells beyond a chunk,
so a roof above that ceiling can leave a tall room's lower chunk sunlit. An all-air chunk publishes no light snapshot,
and a missing edge or corner neighbor reads as air: a build that lit with one absent sets `Chunk.LitWithMissingNeighbor`, and
`ChunkManager.MarkNeighborsDirtyOnArrival` (both arrival paths, `QueueChunk` and `ApplyStreamedChunk`) re-dirties such a
neighbor when a chunk that is not all air arrives, or a tower ceiling in a late diagonal chunk would leave a
sunlit patch on the floor under it for good. `LightFloodTests`.

**Leaf fringe.** A leaf block with a `fringe` tile (`BlockType.HasFringe`/`FringeTile`, resolved in
`ModelBakeSteps.ResolveFringes`) grows an X of two crossed fins out of every face that looks out of the canopy (`LeafFringe.Grows`: the
neighbor is no fringe block and the face was not culled), like a cross plant's planes: each fin stands perpendicular to
the face along one of its diagonals, turned a hashed few degrees off it (so fins of neighboring faces on one diagonal line
never share a plane), roots behind the face, sticks a hashed height out of it and runs past the face's corners
(`LeafFringe.ReachBlocks`, within `ReflectionCull.MeshOverhangBlocks`, so the chunk culls need no new margin), drawn
from both sides and wearing a sparse tile of loose clumps, so the crown's outline breaks up into tufts
(`visual-examples/leaf-fringe.json`). It never merges: the greedy pass emits
it from the face's keying step with the face's own decoded corner values, and the per-voxel replay right after the face's
quad, so both paths agree. It sways and takes the leaves' biome tint (sampled at the face's corners)
and is an alpha-tested tile in `BlockType.CutoutTiles`. A felled crown (`CellBatchMesher`) carries it too.

**Grass skirt.** A turf block with a `skirt` tile (`BlockType.HasSkirt`/`SkirtTile`, resolved in
`ModelBakeSteps.ResolveSkirts`; grass, sky grass, garden turf, petrified turf and frosted turf) hangs one quad of long blades in front of each open side
(`GrassSkirt`): hinged on the block's top edge, swung out `SurfaceShadingConfig.GrassSkirtDegrees`, over the ordinary side
texture, which stays. `GrassSkirt.Hangs` leaves a side bare when its neighbor closes the upper half of it
(`BlockShape.ClosesUpperSide`: any full cube including glass and leaves, a stair's back, a top slab, a door panel against
it) or holds a fluid. It takes the side's corner light and AO and the block's biome tint if it has one, but its own slope as normal
(`Vertex.SetModelNormal`), so it is lit between the top and the side. Both mesh paths emit it right after the face, like the
fringe, and its slice is one of `BlockType.FringeLayers`: it lies in the *fins* part of the mesh, so the **Leaf Fringe
Distance** option leaves it off far chunks too, and the Fast **Leaves** style hangs none at all, like the fringe
(`LeafStyle.GrowsFringe`). The tile covers the top 18 of 32 rows (`GrassSkirtLength`;
the untinted turfs' blades and sheets are that art in their own colors). A slab or stair of turf has neither blades nor a spread. `visual-examples/grass-skirt.json`.

**Top spread.** A block with an `edgeSheet` (`EdgeSheets`, `BlockType.Spreads`/`SpreadTiles`,
`ModelBakeSteps.ResolveSpreads`; the turfs, sand, gravel, the planks, the cobbles and raw stones) creeps onto the tops of the blocks
beside it at its own height (`TopSpread`). The sheet is one drawing of 3 by 3 tiles seen from above, +X to the right and
+Z to the top like any up face: the block's top in the middle, the strips that lie along its four edges, and the corners
for a block that only touches it diagonally. The atlas cuts it into nine consecutive tiles, the middle one under the
texture's own name and the others as `<name>_left`, `_top`, `_bottom_right` and so on; a block wears the one that lies
where it stands. Of two blocks with a sheet the higher `spreadRank` lies on the other (planks 50, turf 40, sand 30, gravel
20, cobbles 10, raw stones 5), and a block without a sheet takes every one. Two different blocks of one rank lie on each
other by position: the one whose world cell hashes higher (`TopSpread.Outranks`), so the border between two cobbles weaves
and both sides, in whichever chunk, agree. A `spreadWhitelist` or `spreadBlacklist` (`SpreadTargets`,
`BlockType.MaySpreadOnto`) narrows what a block lies on; the raw stones lie only on ores and each other (`#ore`, `#raw_stone`). The receiving block
emits it, so a chunk border needs nothing special. `TopSpread.Takes` allows only the open, dry top of a plain opaque cube,
and none in the Fast **Leaves** style; a block with a solid block on it (`BlockType.IsSolid`: a slab, a chest, glass, not a plant or a torch) spreads nowhere. Such a top never merges: both mesh
paths emit it as four quarters (solid faces like any other top, so the shadow pass still draws the merged one) and over
each the overlays, lowest rank first (then lowest hash), with the quarter's very vertices, which win at equal depth under Lequal. (A lift off the face showed the block below along the roots.) A tile goes only onto the
quarters it has texels in (`TextureAtlas.TileQuarters`), as an empty quarter would bleed the tile's other edge in where
the sampler repeats it. The overlays are the *spread* part of the mesh (see "Shadow caster range"): a chunk farther than
`SurfaceShadingConfig.TopSpreadReachBlocks` (96), or than the Leaf Fringe Distance, leaves them off
(`FringeDistance.SpreadReach`). At 1080p they are plain at 64 blocks and gone past 112.
`visual-examples/top-spread.json`, `stone-spread.json`. Edit the full 96x96 sheets for cobbles and oak planks so the shapes continue past
the block edges. Run `tools/generate-edge-sheets.py` after editing the center tiles of raw stone or other listed planks.

**Face clusters: crystals and ore rocks.** A block with a `crystals` or a `rocks` tile (`BlockType.Cluster`, a `ClusterShape`,
and `ClusterTile`, resolved in `ModelBakeSteps.ResolveClusters`) grows a cluster out of every open face (`FaceCluster`; its
pieces are rolled by `ClusterGrowth`).
- **Spikes** (`crystals`: the four gem and ember crystal blocks, `SurfaceShadingConfig.Crystal*`): 3 to 6 flat-sided spikes, a
  lead one near the middle, tall, medium or low by the hash, and a ring of smaller ones leaning outward.
- **Rocks** (`rocks`: every other block of the `ore` tag, `SurfaceShadingConfig.Rock*`): 2 to 4 squat frustums with flat tops,
  half sunk into the face and barely tilted. A fat six-sided one half a face wide stands about 3 of 16 pixels out, and each
  further one is four-sided and clearly smaller than the one before, in a spot clear of the others when a few tries find one.
- **What covers a face** (`FaceCluster.Grows`): anything but air or a fluid in the cell in front, so a slab, a torch or a
  kelp stalk takes the cluster as a full cube does. A cluster keeps inside that one cell (its roots, lean and radius are
  held within `ClusterHalfSpan` of the face's middle, and it is shorter than a block), so nothing else can be pierced and no
  other neighbor matters. A change of the cell in front already remeshes the block's chunk, across borders too.
- **Shape** (`ClusterPiece`, in the face's own space, `ClusterFrame`): a spike is a tapering shaft with a pyramid point, or
  just the point when short; a rock is one ring of sides and a flat top, its corners unevenly far out. Neither has a bottom.
  Every facet is a quad of four own vertices, a triangle one with its last two corners joined, which is what the shadow
  caster range expects; the pieces cast shadows as part of its rest. The cluster is a pure hash of the
  **world** cell and the face, so it survives remeshes and the pop draws the very same one.
- **Look**: a facet samples one of the tile's four strips by how it faces the painted light, at 32 texels a block from the
  tip down; a rock's strips are the tile's lower half, and its flat top reads one of two patches above them, lit or dark. Its
  shade is the face brightness of its own normal, darkened at the root and by the face's corner occlusion, which a spike
  leaves toward its tip and a rock, being low, does not; its light is the face's corner light at the vertex's place over the
  face. A dry facet carries its exact normal (face code 6);
  one in a fluid snaps to the nearest axis, since the word holds the water surface.
- Emitted from the same two hooks as the fringe, so both mesh paths and the pop agree. The far LOD, the hitbox, the cracks
  and the break chips stay the plain cube. The item (`BlockCubeCache.WholeModel`) adds shorter clusters on all six sides
  (`FaceCluster.ItemQuads`), rocks as they are in the world.

- **Reach** (`ClusterReach`, `StreamingConfig.ClusterRadius`): only chunks within 6 chunks (96 blocks) of a focus mesh their
  clusters. In the whole load sphere they were a third of all chunk geometry (2.27 -> 3.33 GB at the `perf-bench` spot), nearly
  all of it in caves nobody was near. The scheduler sets `Chunk.GrowsClusters` when it starts a build, the greedy pass reports
  what it left out (`ChunkMeshData.LeftOutClusters`), and such a chunk is queued again when a focus crosses a chunk border and
  comes within reach. A chunk left behind keeps its clusters until something else remeshes it.
- **Sparkles** (`CrystalShine`, owned by `AmbientEffects`): every block with `crystals` glints at its spike tips and edges.
  Both mesh paths note each face that grew spikes (`SpikeFace`, evenly thinned to `ParticleConfig.ShineFacesPerChunk` a chunk,
  kept on `Chunk.SpikeFaces`), so a covered face or a bare far chunk has none. The nearest `ShineMaxFaces` in view share
  the `crystal_sparkle` sprite particles, placed by growing the face's cluster again (`FaceCluster.SparklePoint`) and tinted
  by the block's `shine`. Cosmetic: each client's own, none on a server. `visual-examples/crystal-sparkles.json`.

Crystals take about 30 quads an open face against a leaf fringe's four, which their rarity pays for: they are accents in
cave walls, geodes and hell ceilings, never a whole terrain layer. Ores are all over the cave walls, so rocks take 13, 18 or
23 (the big rock 8, each other one 5), 16.75 on average: 40% of the faces carry two, 45% three and 15% four. To make them
cheaper drop the smallest rock first (`RockFourthShare`, then `RockThirdShare`). The stone around an ore merges as before,
and so do the ore's own cube faces. `visual-examples/ore-rocks.json` (`VOXEL_TIME=147` and `1494`)
films every ore in a wall, alone and up close, covered faces, the pop and the item, `ore-rocks-cave.json` two natural caves;
`visual-examples/crystal-clusters.json` (`VOXEL_TIME=147` and `1494`) films single blocks, a vein, covered faces, a
neighbor being broken, the pop, the item and a crystal cave.

**Leaves (Fast, Balanced, Fancy).** How canopy leaves mesh is the graphics setting `GameSettings.Leaves` (High and Ultra
Fancy, Medium and Low Fast), which `MenuInput.SyncWindowSettings` hands to the mesher as `LeafStyle.Current` (a volatile
static the mesh threads read).
- **Fancy** (the default): the fringe, and every leaf-vs-leaf face open.
- **Fast**: no fringe (`LeafFringe.Grows`) and no grass skirts (`GrassSkirt.Hangs`) or spread (`TopSpread.Takes`), and a closed crown: `LeafStyle.Hides` culls a fringe leaf's face against another
  fringe leaf in both mesh paths, like a solid block, and `LeafStyle.FaceAlpha` gives every remaining leaf face
  `Vertex.OpaqueFoliageAlpha`, the far LOD's opaque-foliage flag, so `test-fragment.glsl`'s `lodLeaves` path fills the texture
  holes with the leaf color (gray times the biome tint, or `uLodLeafColor` on an untinted species) instead of showing the
  hollow crown through them. The shadow pass still cuts the holes.
- **Balanced**: the closed crown of Fast with the fringe, grass skirts and spread of Fancy, so the outline stays bushy. A style that instead kept the
  outer leaves open and closed only the leaves behind them gained nothing (`plans/PERF.md`, F76 under Ruled out).

A change remeshes every loaded chunk whose palette may hold a fringe leaf, and those that may hold turf, with the chunks around
them, when the change turns the skirts and spread on or off (`ChunkManager.RemeshFoliage`); a build already in
flight meshes again. Client-side only: the server meshes nothing. `visual-examples/fancy-leaves.json` (the
`fancyleaves` scenario op) films an oak and a forest in all three. With a style that grows the fringe, the **Leaf Fringe
Distance** option draws the fins only on chunks within its reach (see "Shadow caster range");
`visual-examples/fringe-distance.json` (the `fringedistance` op) films and times every level.

**Biome-tinted grass and leaves.** Grass and every species' leaves (`oak_leaves`, `spruce_leaves`,
`baobab_leaves`, `stone_pine_leaves`, all on the `foliage` palette) take their color from the
climate at their position, Minecraft style, while `FaceTiles` keep the default colored tiles, so
inventory icons, item drops and the held block never change. A face entry's `paints` names such a colored tile and
needs no texture for it: the atlas makes it at load from the gray one in the tint's `itemColor` (`PaintedTiles`; the
grass block's `grass_top` and `grass_side`). It is block data: a `biomeTint`
object on the block JSON (`BlockDefinition.BiomeTintDefinition`) names a `palette` (`grass`, the
default, `foliage`, or `sky`, the sky grass's, see below) and a `faces` map keyed by face name (`north`..`down`, or the shorthands
`side` and `all`). A face entry is either `{ "tile" }`, a tinted tile drawn *instead of* the
model's face (one quad; the leaves use it on every face), or `{ "overlay", "base"? }`, a tinted
cutout tile drawn *over* the face with `base` optionally replacing the untinted tile beneath (the
grass side: a `dirt` base, then the turf sheet's bottom tile `grass_top_textureless_bottom`). `ModelBakeSteps.ResolveBiomeTints`
resolves it in `ContentRegistry.BakeModels` into `BlockType.BiomeTint` (`Content/Blocks/BiomeTintFaces.cs`: `Palette` plus
per-face `Base`/`Tinted` tiles, `NoTile` where a face has none) and throws naming the file unless
the block `BakesGreedy` and is not translucent, so both mesh paths can treat every tinted face as a
plain cube face; an `overlay` is further refused on a cutout block, which has no opaque base quad.
The alpha-tested tint tiles (every overlay, and a cutout block's replacement tile) join
`BlockType.CutoutTiles`, so they get the coverage-preserving mips a leaf tile gets. The color is
`TerrainGenerator.Climate`, the temperature and humidity noises normalized through the biome ramps
to warmth 0..1 (exactly 0.5 across the temperate band) and wetness 0..1 (the two humidity ramps
read the same way, `BiomeClassifier.WetnessOf`: 0 fully dry, exactly 0.5 between the dry and the
semi-dry ramp, 1 wet), so the palette's three rows of a cold and a warm sRGB corner
(`SurfaceShadingConfig.GrassColorColdDry/WarmDry`, `ColdMid/WarmMid`, `ColdWet/WarmWet` and the
slightly darker `FoliageColor*`) sit on the biome lines: Dry on the desert and tundra, Mid on the
steppe, the savanna and the dry taiga edge, Wet on the forest and taiga. `BiomeTint.PaletteSrgb`
interpolates them piecewise (Dry to Mid up to wetness 0.5, Mid to Wet above), and each Mid corner
is yellower than the plain average of its Dry and Wet corners, so the grass dries monotonically
and the dry grasslands read dry (`TheGrassDriesMonotonically`). A fourth, **marsh** row
(`GrassColorColdMarsh/WarmMarsh`, `FoliageColorColdMarsh/WarmMarsh`, a darker olive) lies past the wet one: the tint's
climate is `TerrainGenerator.TintClimate`, which pulls the wetness toward 2 by the wetland weight's shape share
(`BiomeClassifier.WetlandWeight`, `Wetland.ShapeShare`; Dynamic only, exactly the plain `Climate` elsewhere), and
`PaletteSrgb` blends Wet to Marsh over wetness 1..2, so a swamp or a mangrove wears the marsh tint and its fringe fades back
continuously. It rides the stored corner wetness (a float), so the wire and saves needed no change. `BiomeTint` samples it on a 16-block lattice of
chunk-column corners: `TintsAt` reads the climate once and returns both palettes (through
`TintsFromClimate`), `FieldsFor(cx, cz)` gives a chunk column's `BiomeTintFields` (a grass, a
foliage and a sky `BiomeTintField`, four corners each; `BiomeTintFields.Field(palette)` is the one lookup every consumer uses) and `BiomeTintField.Sample` interpolates bilinearly in
weighted-sum form, which makes two columns sharing lattice points agree bit for bit, so the color
is continuous across chunk borders. The lattice climate is stored per column:
`TerrainGenerator.Compute` evaluates `TintClimate` once at the column's minimum corner into
`ColumnData.CornerWarmth/CornerWetness`, and the chunk mesher reads that through
`ChunkManager.ColumnSource` (`BiomeTint.FieldsFromNeighborhood` over the build's resolved 3x3
`ColumnTerrain`; `TryFieldsFor`/`TryCellTint` for any `IColumnSource`, false when a streamed corner
column is missing; `FieldsFor`/`CellTint` are those over `WorldgenColumnSource`), so a build
evaluates no noise and a multiplayer client tints from the server's streamed climate. The **sky** palette
(`sky_grass`, `sky_tall_grass`, and the plants that stand on sky grass) reads no climate: `BiomeTint.SkySrgb` lerps `SurfaceShadingConfig.SkyGrassColorMeadow`
to `SkyGrassColorFrost` by the sky frost weight (`SkyBiomeField.FrostWeight`, see "Sky biomes" in
`content-blocks-items.md`), stored the same way as `ColumnData.CornerSkyFrost` and `ColumnTerrain.SkyFrost`, written by
the column file (version 2) and the network column (protocol 171), so it is pure at both ends and continuous across
chunk and biome borders.
`FieldsAt`/`LatticeTints` still evaluate `Climate` directly (the felled tree's arbitrary origin, the
far LOD); the stored value is the same call at the same int-to-float lattice arguments, so both are
the same bits. Because
it is a function of the vertex *position*, not of the cell, the greedy key is unchanged and a
merge never splits (a merged quad interpolates per triangle on the GPU where the field is bilinear;
over 16 blocks of a field with a wavelength of thousands that cross term is far below a byte step,
and it is accepted). The tint rides the vertex rgb as `shade * tint` (`BiomeTint.Shade`), flagged by
`Vertex.Normal` bit 4 (`IsBiomeTinted`), and the world fragment multiplies a flagged face by
`BiomeTint.Gain` (4, mirrored by the literal `4.0` behind `fTintGain` in `test-vertex.glsl` — keep
the two together): the textureless tiles are gray around `SurfaceShadingConfig.BiomeTintTextureGray`
(sRGB 98), so a byte rgb capped at 1 needs that headroom to reach grass green. The two grass tiles
are supplied art, and every leaf block has its own gray `<name>_leaves_textureless.png` beside it
(Rec. 601 luminance of `<name>_leaves.png`, alpha copied, scaled to the same mean gray), so the tint
multiplies the same art at any species' color. Both chunk mesh paths go through the one `ChunkMesher.EmitTintedCubeFace`, which draws the
base quad first and then the coplanar tinted quad, the overlay winning by draw order under
`Lequal`; the reflection and shadow passes reuse the same lists and inherit the order, and the
shadow pass's alpha test punches the overlay's holes over the opaque base. The far LOD (`LodVoxelMesher`)
emits a tinted block face as a base quad plus a tinted quad like the chunk mesher, sampling the same
lattice bilinearly across the region from the region's own origin (`rx * regionChunkSpan`, never the
prefetch origin `baseChunkX`); chunks, LOD and the felled tree
all bake the tint into their rgb. The felled tree is meshed by the real chunk mesher through
`CellBatchMesher.Build` (one scratch chunk per chunk its cells span, each at its real position), so
every chunk uses its own `BiomeTint.FieldsFor` and a falling canopy keeps the climate it stood in. Its optional `columns`
argument tints from another `IColumnSource` than worldgen: the forest ent's oak passes the world's (`EntOakMesh`).
The mining pop is the cell's own chunk geometry (`BlockPopGeometry` over `CellMesher`), so its tint
is baked into its rgb exactly like the chunk's, and so do the pieces a broken block crumbles into
(`CellMesher.TryMeshAlone`, see "A broken block crumbles" in `animation.md`). The mining chips are a standalone copy drawn at many
cells from cached geometry, so it wears the `BiomeTint` tiles (`BlockCubeEmitter.EmitCube`'s
`biomeTint` argument; `BlockCubeCache.GetTinted`/`BuildTintedCube`, one cached debris mesh per
block; a `modelTint` plant's debris is its own model with every quad
flagged, `BuildTintedModel` through `BlockCubeEmitter.EmitModel`'s `tinted` argument, and `TintAt` reads
its `ModelBiomeTint` palette, or the one of the turf under it, `PlantTint.PaletteAt`) with gray shade-only rgb, and the cell's color comes from
the plain program's per-draw `uBiomeTint` uniform (`BiomeTint.TryCellTint` at the mined cell over the
world's `ColumnSource`, passed as `BlockDebrisSystem.Burst`'s `columns:` argument, carried by
`BlockDebris.Tint` for each cube, and untinted white when a streamed column is missing), multiplied
into bit-4 vertices in the vertex shader. The falling leaves (`LeafParticleSystem`) draw in their own program, so each leaf carries its look
(`LeafLook.TryFor`: a tinted species' `Tinted` top tile with `BlockDebrisSystem.TintAt`'s field as the vertex rgb
and bit 4, which `leaf-particle-vertex.glsl` scales by the gain; an untinted species, crystal, its own tile in
white; a log's burst its species' leaves), and the ambient fall drips off any species' canopy. The uniform's white
default is written in `RenderManager.InitWorldProgram`, which binds the program first;
`Shader.SetUniform` writes to whatever program is bound, so every per-draw set sits after
`worldShader.Use()` and is reset to white straight after the debris draw for the plain
draws that follow (the chunk program has no such uniform). `visual-examples/grass-tint.json` (run with `VOXEL_TIME=147`) frames the forest
toward the desert edge, a grass rise, a broadleaf crown, the LOD meet, the taiga spruce, a mining
pop next to the default hotbar icon and a felled tree. Tests: the `biomeTint` rules in `ContentTests`.

**Chunk drawing.** Chunks do not own `Mesh` objects. `Chunk.UpdateMesh` uploads its vertex
lists into the two `ChunkGeometryPool`s owned by `RenderManager` (opaque and translucent:
one `BufferStorage` VBO + VAO each, allocated by `GeometryAllocator`, a first-fit free list
with coalescing in units of 64 vertices. No indices are uploaded: every mesh is quads in order
(`QuadIndices`, for every block), so each pool draws all its slices through one index buffer
as long as its largest mesh, and a pass that reorders quads has to move their vertices. The vertex buffer grows in place where the driver has `GL_ARB_sparse_buffer`
(`SparseBufferPages`: it reserves `SparseReserveFactor` times the starting size, at least 4 GB, and a grow commits the next
`SparseStepUnits`, 32 MB of vertices, so nothing is copied and the VAO keeps its buffer; the startup line `Chunk geometry
pools grow ...` says which; `TryMakeRoom` is false when there is no memory for it), else by doubling plus `CopyBufferSubData`; a GPU with at least
`LargePoolMinVramMb` of memory, `GpuMemory`, starts both pools at the size a long flight grows them to,
`ChunkGeometryPool.InitialUnitsFor`, since a doubling mid-play froze the frame for 0.7-1.5 s, and one with at least
`MediumPoolMinVramMb` starts the opaque pool at 1.5 GB, since each 32 MB commit costs a long frame; an upload is written in
`UploadPieceBytes` (64 KB) pieces, because the driver waited on the GPU for bigger writes, PERF.md F32), and keeps a
`GeometrySlice` per list (`OpaqueSlice`/`TranslucentSlice`; `HasMesh`/`HasTranslucentMesh` are
just those being non-null). Every frame each chunk pass — shadow, reflection, opaque
front-to-back, translucent back-to-front — frustum-culls and sorts on the CPU exactly as before,
but instead of a draw call per chunk it appends a `DrawElementsIndirectCommand` plus a
`vec4(origin, fade alpha)` per draw into `ChunkDrawBatch`'s persistent-mapped 3-slot ring (fenced
with `FenceSync`/`ClientWaitSync`, since VSync is off) and issues one
`MultiDrawElementsIndirect`. The chunk vertex shaders are compiled more than once from the same source
(`Shader`'s `defines` prefix): the `#define CHUNK_DRAW` variants read the `ChunkInfo` SSBO at
binding 0 at `uDrawBase + gl_DrawID` and transform with `uViewProj`. The world program has two of them
(`ChunkWorldProgram`): `RenderManager.OpaqueChunks` for the opaque chunk, LOD and mirror passes, also compiled with
`OPAQUE_ONLY` (no fluid quad is ever in those meshes, so `test-fragment.glsl`'s `isWater` is a constant false and the
compiler drops the water shading: about 0.8 ms a frame on the T1000, PERF.md F47), and
`RenderManager.TranslucentChunks` for water and glass, with no cutout. The plain variant
keeps `uModel`/`uMVP`/`uAlpha` for drops, primed blocks, lit sticks, falling blocks, toppling trees, block pops and debris
(`SetDrawUniforms`; the far terrain draws through `OpaqueChunks`), and takes its light per draw as `uEntitySun`/`uEntityBlock`, sampled from the
world at the entity's cell by `EntityLight.Sample` (each chunk keeps its mesh-time light snapshot
for that) and passed through `SetDrawUniforms`'s required `EntityLightSample` argument. Per-draw fade alpha reaches the fragment stage as the `flat` varying
`fAlpha`, because a uniform cannot vary between the sub-draws of one multi-draw. The mobs (`MobPasses.RenderMobs`
and the mirror's `DrawMirrorMobs`) and their near shadow casters skip the per-draw uniforms: each pass gathers
every visible part, armor piece and held item into an `EntityInstanceBatch` keyed by (mesh, unit-0 texture, self-lit)
and draws each group with one `glDrawElementsInstancedBaseInstance` (`Mesh.RenderInstanced`) whose `EntityInstance`
records (the model and MVP matrices computed on the CPU exactly as the uniform path did, the light, alpha and the
look: hit flash, status tint, champion aura, biome tint less white, and in `Paint` the local foliage color of a mob's painted
leaves as an offset from 1, `FoliagePaint`, which the vertex stage multiplies into `fColor`) sit in `EntityInstanceRing`'s SSBO at binding 3. The plain programs'
`uInstanced` switch makes the vertex stage read the record at `gl_BaseInstance + gl_InstanceID` instead of the
uniforms (the world program hands the look to the fragment stage as flat varyings; the shadow program reads only the
record's MVP, since no entity vertex sways, and for a body coming apart its model and dissolve), so an instanced draw transforms and shades exactly like the uniform one.
The ring rotates in step with `ChunkDrawBatch` (`EntityInstanceRing.BeginFrame` right after its `BeginFrame`), whose
fence wait is what frees the slot. The falling cubes and the break, dust and splash chips (`ObjectPasses.DrawCubes`)
go the same way, so a collapse's hundred cubes and 512 chips are a draw per block. The wave and
sway blocks of `test-vertex.glsl` and `shadow-vertex.glsl` must stay byte-identical — a
`TO_WORLD(p)` macro is what lets them be, and `ChunkDrawShaderTests` guards the sway block and
its weight decode (both read `vColor.a` at location 1). The `FloraPush` function and its call are held in step the same
way.

**A decaying body** (`BodyDecay`, the record's `Wither`, `Paint.w`, `Dissolve` and `Edge`; `Decay` in `test-fragment.glsl`).
A mob answers `RiggedMob.DecayOf(part)` with how far that part has withered (from the part's tips inward: the vertex's
distance from the pivot over the part's reach, saturation first and then toward a color, its emissive glow with it), is
overgrown with moss and blossoms (from `Bottom` to `Top` in world height) and has dissolved (from `Top` down, texel by texel
in ragged crumbs of three, the rim in `Edge`'s color). `BodyDecay.Scattered` thins a body evenly instead. The default is a
whole body and costs a branch. `MobPasses` and `ShadowPass` write it into the instance record; plain draws and chunks have
none. The dissolve functions are byte for byte the same in `test-fragment.glsl` and `shadow-fragment.glsl`
(`BodyDecayTests`), with `BodyDecay.DepthAt` their C# twin.

**Back faces.** The camera's opaque chunk pass (`TerrainPasses.DrawOpaqueRun`) culls back faces: every chunk quad
is wound to face out of its block, so from inside the rock a cave wall or the surface's top is not drawn from behind.
A model element with no thickness (the `cross` plant planes) is baked with its back side as a second quad
(`ModelBaker.BackSide`), so a plant still shows from both sides. The shadow cascades, the mirror (whose reflection
flips the winding) and the translucent pass (a water surface seen from below) keep both sides.

**Face buckets.** The rasterizer culls a back face only after the vertex stage has run on it, so the camera and the
mirror also leave whole face directions out before the draw. The greedy pass emits the solid caster faces (the
*solid* part, see "Shadow caster range" below) one face direction after the other, and `ChunkMeshData.SolidFaceEnds`
(`FaceBucketEnds`, recorded by `ShadowCasterMesh.EndSolidFace`) says where each direction's bucket ends.
`ChunkIndexRanges.FacingRuns` turns a pass's range into at most four index runs (one command each): the buckets that
may face the eye (`FaceBucketEnds.MayFace`: a +axis face lies one to 16 blocks past the chunk box's minimum, so it
faces away from every eye at or below it, and a -axis face mirrors that) and everything after the solid part, which
draws as before. The camera tests its `RenderEye` (the view matrix adds the head bob and shake, which the box test's
one-block margin covers); the mirror tests the mirrored eye, since a face turned away from it is never the first thing
a reflected ray meets on the closed solid surface. Exact: a left-out face drew no pixel. A chunk's draw order changes
only by the runs it leaves out. Each bucket holds its own direction, and every
quad a run leaves out is a solid face turned away from the eye; measured at the perf-lab worldgen pose, `worldPass`
10.74 -> 10.28 GPU ms (PERF.md F38). The shadow cascades keep their caster range whole: the same buckets on the merged
caster quads, left out by the sun's direction, saved under 0.1 ms there.

**Shadow caster range.** The shadow cascades draw a depth-only range of each chunk's opaque slice, not its camera
mesh (`ShadowCasterMesh`, built off the main thread by the mesh scheduler's builds, `GenerateMeshData(..., shadowCasters:
true)`; the tests and the felled-tree cell batches keep the plain build). The opaque list is laid out
`[solid | moved | rest | fins | spread | casters]` and `Chunk.IndexRanges` (`ChunkIndexRanges`, from
`ChunkMeshData.CasterIndexStart`/`CasterIndexCount`/`FinIndexStart`/`FinIndexCount`/`SpreadIndexCount`) says which ranges each pass draws:
the camera everything before the casters, the cascades the rest onward (`ShadowRanges`: the rest, then the fins' second
windings and the casters, two commands a chunk when it has fins). *Solid* holds the visible greedy
quads of every solid caster face, `BlockType.SolidCasterFaces` (`ModelBakeSteps.ResolveSolidCasterFaces`: a non-swaying,
non-translucent greedy cube face whose tile, or a biome-tinted face's base or tinted tile, is fully opaque,
`TextureAtlas.TileOpaque`), and *casters* the same faces merged again per face slice as one bit plane, ignoring
everything a depth map cannot see (texture, tint, AO, light), with plain vertices on `BlockType.SolidCasterTile` so the
alpha test always passes. *Moved* holds the rest's quads the shadow range does without, in build order: the first of
every two consecutive quads that are the same quad wound the other way as the shadow program sees it (a fringe fin's or
a cross plant's two sides; same positions, UVs, slice and sway: the depth pass culls no faces, so the second writes the
same depth, and the first still draws before it in the camera order), and every solid axis-aligned rectangle (fully
opaque slice, no sway, its four corners a rectangle's: tree wood's node boxes, tubes and rim shells, snow layers) that
`ShadowCasterMesh.CoalesceRectangles` joins with another sharing a whole edge in the same plane and face (along one axis,
then the other), each joined group becoming one more caster quad. *Fins* are the leaf fringe fins (`LeafFringe`) and the grass skirts (`GrassSkirt`): a twin pair on a
fringe slice (`BlockType.IsFringeLayer`) leaves the rest for this part, every pair's first winding, then every pair's
second, in build order, near the camera range's tail. *Spread* is the overlays of the top spread (`TopSpread.IsOverlay`), the tail
itself: only the camera draws them by distance, the mirror never (they lie on tops), and the cascades take them along
with the fins, where they write no new depth. The fins are what the **Leaf Fringe Distance** option
(`FringeDistance`, `GameSettings.FringeDistance`: 32, 64, 128 blocks or All; High 64, Ultra All) cuts: a chunk whose box
lies farther than the reach from the camera's eye draws its camera, mirror and shadow ranges without the fins
(`FringeDistance.ShowsFins`, read every frame, so nothing remeshes), its crowns keeping their fancy cutout faces. The
mirror culls no faces, so it draws only the first windings (the second would redraw the same fragments). Moving the
fins to the tail changes the camera's draw order only among a chunk's own quads, which matters only for exactly
equal-depth fragments. A grazing view over a forest stacks fins many layers deep at mid distance: at 128 blocks the
camera pass at such a pose fell 23.7 -> 12.0 GPU ms (PERF.md F36). The camera
range is the plain build, the shadow range covers the same solid area per plane and the same other quads, and
a far chunk's ranges leave out exactly the fins;
`MeshBuildCostProbe` prints the range's index share. Measured on the T1000 (PERF.md F34): near-cascade indices a frame
at the perf-lab worldgen pose down 47% (3.9 M -> 2.0 M), and the frame identical in-process with either range within
the re-render noise. `ShadowPass.DrawChunkCasters` hands the
cascades' chunks to the GPU nearest the light first (`SortTowardLight`, by the clip depth of each chunk's center): a
depth-only map keeps each texel's nearest depth in any order, so this changes no texel, but the crowns and roofs drawn
first let the GPU reject the leaves and ground under them before their alpha-tested fetch (PERF.md F48).

**Chunk cull table.** The camera, shadow and mirror passes never walk the `Renderable` chunk objects: `ChunkCullTable`
(`ChunkManager.CullTable`) keeps each one's box corner, flags (opaque mesh; may cast, `MayCast`) and cave cell in flat arrays
beside the list, written by `ChunkRenderLists.SyncRenderable` on every mesh change and moved by its swap-remove, and the passes
test eight rows at a time (`FrustumLanes`, `ShadowCasterCull.MayShadowReceivers`), so only a drawn chunk's object is touched.
Anything new a pass tests of every chunk belongs in a column there. The fade-in is separate: `ChunkRenderLists.AdvanceFades` moves
`Chunk.lifetime` of the chunks still fading only, once a frame before `RenderWorld`, on screen or not (the LOD cover waits for it).

**Cave cull.** Every mesh build also records the chunk's face-to-face visibility set (`ChunkVisibility.Compute`, a
flood fill over its open, non-occluding cells: bit `a * 6 + b` when one open run touches faces a and b; all-air chunks
see through everything, enclosed ones through nothing), carried by `ChunkMeshData.Visibility` onto `Chunk.Visibility`;
a remesh that changes it bumps `ChunkRenderLists.VisibilityVersion` (a first mesh moves `MeshVersion` instead).
`WorldRenderer.Render` calls `ChunkManager.UpdateCaveCull` before the chunk passes, and `ChunkVisibilityGraph` re-walks
at once when the camera's chunk or `VisibilityVersion` moved (an edit opened or closed a set), and at most every
`PostProcessConfig.CaveCullMeshRewalkFrames` frames when only `MeshVersion` moved (streaming, which changes the meshed
set every frame), from the camera's chunk, open on every face, breadth-first over the load
sphere: a chunk entered through one face is left only through the faces its set joins to it and never back against a
direction the path already took (Minecraft's advanced cave culling); a position with no loaded, meshed chunk counts as
open. The walk reads the sets from `ChunkMap.Meshed` (`MeshedChunkWindow`: one flat array by position modulo 64 that a chunk's
mesh upload fills and its unload empties), never the chunk table, and stamps the positions it reaches;
`TerrainPasses.RenderWorld` and `CullWater` skip the rest (`ChunkVisibilityGraph.Sees`), so a sealed cave, or the underside of the surface seen from inside the rock, is
never drawn. A walk that never reached the load radius's edge or an unloaded or unmeshed chunk
(`ChunkVisibilityGraph.SeesBeyondLoaded` false) also skips the camera's LOD pass (`TerrainPasses.RenderLod`): no line
of sight leaves the drawn chunks. The walk also records `SeesSky`: whether it reached a chunk whose last light flood lit a
cell with sun (`Chunk.HasSkyLight`, from `ChunkMeshData.HasSkyLight`; a change bumps `VisibilityVersion`), or, where no
flood says (an unmeshed, unloaded, all-air or enclosed chunk, the load radius's edge), one whose top lies within
`Chunk.LightBorder` of the lowest terrain of its 3x3 columns (`IColumnSource.TryPeek`, which never generates a column on
the main thread; unknown terrain counts as sky). With it false (deep caves, the hell) `WorldRenderer.Render` skips the
sun shadow pass and the LOD pass, which runs after the cull now. The shadow cascades and the mirror are not cave-culled (a hidden chunk can still cast onto a visible one),
and the LOD cover still counts every meshed chunk. `PostProcessConfig.ChunkCaveCullEnabled` switches it off.

**Draw order of the opaque scene.** `WorldRenderer.Render` draws the chunks, then the far LOD (`RenderLod`), then the sky
(`SkyPasses.RenderSceneSky`, depth-tested at the far plane), so hidden far terrain and sky cost no shading. The LOD keeps the
`LEQUAL` test: a grass side is a dirt quad with its overlay at the same depth, which a strict test drops. Only a stream-in fade
blends with what lies behind it: with a chunk fading (`ChunkManager.AnyFading`) the order is sky, LOD, chunks, and with only a LOD
region fading (`LodManager.AnyFading`) chunks, sky, LOD. A new blend in the opaque pass has to join those conditions.

**Opaque occlusion cull (PERF_TODO F9).** The camera's opaque pass (`TerrainPasses.RenderWorld`)
adds its whole front-to-back run in one `BeginPass` but draws it as consecutive
`ChunkDrawBatch.DrawRange` segments, split at the shares of the run in
`PostProcessConfig.ChunkOcclusionSplits` (`HizOcclusion.SegmentStarts`). At each split
`ChunkOcclusionCuller.Cull` builds a half-resolution max-depth pyramid (R32F, its storage padded to a power of
two, only the texels covering the frame written, four levels a dispatch; `hiz-build-compute.glsl`, twin `HizPyramid`) from the HDR depth the LOD and the earlier segments
wrote, then `hiz-cull-compute.glsl` (twin `HizOcclusion`) tests every later command: the bounds of the chunk's own
geometry (`ChunkOccupancy`, made by the mesh worker, sway and a body's push on plants included and packed into the command's `ChunkInfo` record; opaque
vertices have no waves), cut into `PostProcessConfig.ChunkOcclusionSubBoxes` cubed sub-boxes (`HizOcclusion.SubBox`). Only
the sub-boxes the command's 64-bit mask marks as holding geometry of its index run are tested (one mask per face bucket and
one for the rest, `ChunkOccupancy.MaskOf`), each projected with the very
`uViewProj` the chunk program draws with, its rect rounded outward plus one texel; a command whose every sub-box is
wholly off the frame or has its nearest corner depth strictly behind the pyramid max over its rect plus `DepthMargin`
gets its `InstanceCount` zeroed in place in the ring (a sub-box corner at or behind the eye plane always draws;
`HizOcclusion.IsBoxOccluded`). The sub-boxes' rects hug the chunk's footprint far tighter than the whole box's, so a
chunk half behind a ridge is culled when its other half is off screen or behind something else. Nothing
is reordered and a culled chunk has no fragment that could pass `LEQUAL`, fading or not, so the frame
is pixel-identical (a temporary occlusion-query and bit-diff check found 0 differences across the
scenarios, see PERF_TODO F9; for the sub-boxes, every culled command redrawn against the final depth under a
samples-passed query passed 0 samples in ~230 checks, PERF.md F51). Barriers: image access plus texture fetch after every build dispatch, the
last included, and `COMMAND` after the cull. Bindings: SSBO 0 ChunkInfo, 1 tile materials, 2 the
indirect ring (rebound every call, since a ring grow renames it); texture units
`RenderManager.HizDepthUnit` (10, unbound again before the next segment draws into that depth) and
`HizPyramidUnit` (11); image units 0 and 1. `ChunkOcclusionCullEnabled` switches it off. The cost sits
inside the `worldPass` row. The shadow cascades, the mirror and the translucent pass are not culled
this way (light-space occlusion measured ~0%).
