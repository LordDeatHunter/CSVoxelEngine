// Writes the wiki's screenshot scenarios (OpenGLTest/visual-examples/wiki-*.json) and the manifest
// the wiki reads (wiki/data/screenshots.json) from one spec, so a shot's pose, caption and group
// live in one place. Run from the repo root:  node tools/generate-wiki-shots.mjs
//
// Capture (from OpenGLTest/, Release build; each scenario names the VOXEL_TIME it wants):
//   VOXEL_TIME=<t> VOXEL_SCRIPT=visual-examples/wiki-<name>.json  ->  visual/wiki-<name>/NN-<slug>.png
// then convert with `npm run shots` in wiki/.
//
// The lighting clock follows the wall clock, so each scenario is short enough (see the printed
// budgets) to stay within its intended lighting window; the night scenario starts in full night.
// Poses come from the existing scenarios
// (biomes.json, cold.json, terrain-shape.json, hell.json, barrier.json, sky-*.json, aurora.json, moon.json).
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')

// [slug, title, caption, group, pos, yaw, pitch, settle seconds]; `prelude` is scenario steps run before the first
// shot
const day = (name, time, comment, shots, prelude = []) => ({ name, time, comment, shots, prelude })

const SCENARIOS = [
  day('surface', 30, 'The surface biomes around the spawn.', [
    ['forest', 'Forest', 'Rolling grass hills and oak woods, with the grass tinted by the temperate climate.', 'biome', [-64.5, 60.5, -40.5], -90, -18, 12],
    ['steppe', 'Steppe', 'A dry, open grass plain, yellower than the forest, with scattered dead trees.', 'biome', [40.5, 50.5, 144.5], 180, -14, 12],
    ['steppe_desert', 'Steppe meets desert', 'Borders are slopes and ragged patches rather than lines: sand creeps into the dry grass.', 'border', [64.5, 60.5, -16.5], 45, -18, 10],
    ['savanna_desert', 'Savanna meets desert', 'The warm, dry edge where savanna grass gives way to dunes.', 'border', [192.5, 70.5, -112.5], 90, -20, 12],
    ['taiga', 'Taiga', 'A snowy spruce wood.', 'biome', [-315.5, 40.5, 55.5], 90, -28, 14],
    ['frozen', 'Frozen tundra', 'Permafrost under snow between icy slopes, with leafless snags.', 'biome', [-1170.5, 19.5, 782.5], -90, -6, 14],
    ['ocean_bay', 'Ocean', 'Open sea to the horizon, with waves and sun glitter.', 'biome', [640.5, 6.5, 0.5], 0, -4, 14]
  ]),
  day('far-biomes', 30, 'Biomes found far from the spawn.', [
    ['desert', 'Desert', 'Dunes of sand under a hazy sky.', 'biome', [382.5, 18.5, 37.5], -90, -6, 30],
    ['tundra', 'Frozen plain', 'White terraced slopes around a frozen lake.', 'biome', [-1848.5, 32.5, 350.5], 90, -35, 30],
    ['ragged_border', 'A ragged border', 'A coherent noise breaks material lines into patches, never single columns.', 'border', [480.5, 160.5, 1600.5], 45, -30, 20],
    ['steppe_tundra', 'Steppe meets tundra', 'Dry grass fades into frozen ground, with a wide band between sand and snow.', 'border', [-416.5, 80.5, 1040.5], 159, -18, 20],
    ['savanna', 'Savanna', 'Dry grassland with umbrella-crowned stone pines.', 'biome', [4958.5, 88.5, -986.5], -90, -16, 30],
    ['savanna_ground', 'Savanna, ground level', 'Cotton clumps and stone pines on the warm, dry plain.', 'biome', [1392.5, 28.5, -1236.5], 90, -6, 6],
    ['pack_ice', 'Pack ice', 'In cold seas the water freezes into a walkable sheet, broken into floes.', 'biome', [-951.5, 120.5, -2535.5], 144, -35, 30],
    ['pack_ice_low', 'Pack ice, ground level', 'Open leads and floes where the sea is just cold enough.', 'biome', [-1055.5, 3.5, -2455.5], 144, -6, 10]
  ]),
  day('jungle', 147, 'The jungle and its caves, and the charred land (seed 1337, Dynamic; poses from jungle.json and jungle-caves.json, the charred one located by scan).', [
    ['jungle', 'Jungle', 'A dense mahogany canopy with emergent giants rising over it.', 'biome', [3940.5, 120.5, 811.5], 0, -28, 30],
    ['jungle_floor', 'Jungle floor', 'Tall red trunks over mud, ferns and bushes, with vines hanging from the crowns.', 'biome', [3992.5, 36.5, 811.5], 0, -4, 8],
    ['jungle_tube', 'Jungle tube cave', 'Under a jungle the shallow caves are wide tubes walled in overgrown stone.', 'cave', [1731.5, 91.62, -1724.5], 0, -5, 15],
    ['jungle_shaft', 'A jungle shaft', 'Looking up a leaf-covered shaft from its foot.', 'cave', [4051.5, 23.5, 747.5], 90, 70, 10],
    ['charred', 'Charred land', 'A volcanic province of charred stone, ash and cinder.', 'biome', [0.5, 86.5, 846.5], 90, -16, 20]
  ]),
  day('highlands', 30, 'Highland terrain and mountains.', [
    ['origin_valley', 'The spawn valley', 'Near the spawn the land is kept calm: gentle hills and a wide valley.', 'terrain', [0.5, 45.5, 60.5], -90, -14, 12],
    ['forest_highland', 'Highlands', 'Steep summits rising out of highland meadows.', 'terrain', [-2040.5, 95.5, 8020.5], 130, 10, 25],
    ['range_along', 'A mountain range', 'Ranges are chains hundreds of blocks long, found only inside highlands.', 'terrain', [1017.5, 120.5, 3627.5], 54, -12, 25],
    ['range_across', 'Across a range', 'Looking across a range, with ridges and valleys running along it.', 'terrain', [1434.5, 110.5, 3696.5], 144, -10, 15],
    ['arid_plateau', 'An arid plateau', 'In dry land a highland becomes a lifted plateau instead of broken country.', 'terrain', [-4100.5, 70.5, -4200.5], 45, -14, 25],
    ['massif', 'A massif', 'Rare massifs rise to an absolute summit with a pointed, spurred body.', 'terrain', [-4300.5, 150.5, 2815.5], 180, -4, 25],
    ['massif_summit', 'A massif summit', 'The crown of a massif, with snow even in a warm biome.', 'terrain', [1119.5, 140.5, -4990.5], 90, -20, 15],
    ['lone_peak', 'A lone peak', 'A single peak standing on flat ground.', 'terrain', [-2871.5, 30.5, 3061.5], 0, 3, 25]
  ]),
  day('water-land', 30, 'Islands and great lakes.', [
    ['island', 'An island', 'Islands rise out of deep water, ringed by sand.', 'terrain', [4120.5, 40.5, -9.5], 0, -4, 25],
    ['island_beach', 'An island beach', 'The shore of an island with its beach.', 'terrain', [4325.5, 6.5, -75.5], 85, -8, 15],
    ['archipelago', 'An archipelago', 'Islets string out in chains.', 'terrain', [3158.5, 140.5, 2929.5], -28, -25, 25],
    ['great_lake_elevated', 'A great lake', 'Rare, lobed lakes a few hundred blocks across with islands and shores of their own. In the cold they freeze like any water.', 'terrain', [5780.5, 130.5, 4150.5], 90, -28, 25],
    ['great_lake_island', 'A lake island', 'A great lake with an island in its main lobe.', 'terrain', [-9230.5, 40.5, -9700.5], -141, -10, 15]
  ]),
  day('hell', 147, 'The hell realm (poses probed outside the halls: open cavern ahead, a floor below, the biome at the column).', [
    ['hell_layer0', 'Hell', 'Right under the barrier: a lava-lit cavern under a red haze.', 'hell', [-16.5, -637, 0.5], -90, -20, 24],
    ['hell_layer1', 'The second layer', 'Every layer is a cavern pocket over an unbroken slab of hellrock, and deeper ones are more open.', 'hell', [-16.5, -729, 16.5], -90, -15, 20],
    ['hell_layer4', 'Deep hell', 'Deeper layers pond more lava.', 'hell', [-16.5, -1021, 16.5], -90, -30, 20],
    ['hell_ashlands', 'Ashlands', 'Ash over cinder soil, scorched walls, ember blooms and charred trees.', 'hell', [-16.5, -637, 0.5], 180, -25, 6],
    ['hell_magma', 'Magma Caverns', 'Basalt and magma floors with lava pools.', 'hell', [-240.5, -725, 216.5], -90, -20, 20],
    ['hell_fungal', 'Fungal Grove', 'Glowing teal fungi, glow ferns, thick vines and fungal trees.', 'hell', [-16.5, -729, 16.5], 180, -15, 6]
  ]),
  day('hell-ruins', 147, 'Hell\'s halls and the basalt ruins in their cores (default seed; sites from BasaltRuinPlacement.SiteOf, poses from basalt-ruins.json).', [
    ['hell_hall', 'A hell hall', 'In broad halls the caverns open far wider and longer than elsewhere; the basalt ruins stand in their cores.', 'hell', [146.5, -640, 500.5], -90, -15, 24],
    ['basalt_ruin', 'A basalt ruin', 'Collapsed basalt rooms on a hall floor: broken walls, fallen floors, rubble and magma lights.', 'hell', [-162.5, -648, 472.5], -90, -35, 24],
    ['basalt_ruin_deep', 'A two-floor ruin', 'The upper floors of the bigger ruins are mostly gone; their chests still stand on the ground floor.', 'hell', [-317.5, -645, -333.5], -90, -35, 24]
  ]),
  day('sky', 30, 'The sky realm.', [
    ['sky_cloud_patches', 'Solid clouds', 'Cloud slabs above every mountain that catch a fall.', 'sky', [-10.5, 201.5, 40.5], -40, 0, 20],
    ['sky_cloud_sea', 'The cloud sea', 'A thick sea of solid cloud under the islands, with holes down to the world.', 'sky', [-180.5, 330.5, 120.5], 60, -35, 20],
    ['sky_zone', 'Islands in the sky', 'Islands float everywhere in the band and crowd closer together inside zones.', 'sky', [-30.5, 440.5, 100.5], 150, -25, 20],
    ['sky_island', 'A floating island', 'Domed grass tops over a tapering, stalactite-hung underside.', 'sky', [120.5, 381.5, 558.5], 0, 0, 20],
    ['sky_meadow', 'Meadow island', 'Grass over dirt over stone, with tall grass, flowers and broad sky oaks.', 'sky', [199.5, 369.5, 369.5], 0, -5, 20],
    ['sky_meadow_above', 'A meadow from above', 'Looking down on a meadow island.', 'sky', [259.5, 407.5, 419.5], -90, -45, 12],
    ['sky_frost', 'Frost highland island', 'Frosted turf over permafrost, with crystal outcrops and glowing crystal trees.', 'sky', [-170.5, 372.5, 180.5], 0, -5, 20],
    ['sky_frost_above', 'A frost island from above', 'Looking down on a frost highland island.', 'sky', [-110.5, 410.5, 230.5], -90, -45, 12]
  ]),
  day('waystones', 147, 'A natural waystone structure in each realm (poses from waystones.json).', [
    ['waystone_surface', 'A surface waystone', 'An open pavilion with a lantern over the waystone, a short walk from a ruined hall.', 'waystone', [37.2, 15.5, 72.0], -120, -6, 12],
    ['waystone_underground', 'An underground waystone', 'A sealed, lamp-lit crypt with the waystone on a dais. You dig in to reach it.', 'waystone', [-205.6, -15.6, 124.6], -45, -15, 12],
    ['waystone_sky', 'A sky waystone', 'A stone plaza with a waystone on a sky island.', 'waystone', [154.0, 456.0, 148.0], -59.2, -16.6, 20],
    ['waystone_hell', 'A hell waystone', 'A basalt ring crowned with ember crystal, in the same hell layer as its ruin.', 'waystone', [-376.5, -767.5, -756.5], 112, -23, 20]
  ]),
  day('landmarks', 147, 'Beaches, wheat, rock landmarks, the jungle\'s shrine and halls and the sky people\'s places (default seed; poses from the scenarios of each).', [
    ['beach', 'A wide beach', 'A broad strip of sand with low dunes at the back, palms in loose groves and the tide line by the water.', 'biome', [-94.5, 8.5, -3108.5], -39, -10, 30],
    ['wheat_field', 'A wheat field', 'Wild wheat grows in broad golden fields on the open plain, with patches of goldenrod.', 'biome', [275.5, 13.2, -3051.5], -60, -8, 25],
    ['leaning_rock', 'A leaning rock', 'Huge wedges of gray stone stand alone on open grassland. The back is a ramp to the tip.', 'terrain', [3599.5, 16, 4363.5], 179, 10, 25],
    ['cliff_prow', 'A cliff prow', 'A long beak of rock runs out from a cliff, with open air under it.', 'terrain', [4418, 67, 444], 90, -2, 30],
    ['mountain_passage', 'A mountain passage', 'A wide way leads straight through a mountain, under an arch of rock.', 'terrain', [-195.8, 50.7, -799.1], -10, 2, 25],
    ['jungle_shrine', 'A jungle shrine', 'A stepped shrine of overgrown stone. The way down starts in the chamber on top.', 'place', [415.5, 20, -8778.5], -105, -2, 30],
    ['under_jungle', 'The underground jungle', 'Wide halls under the jungle, lit by their own blue-green haze.', 'cave', [3784.5, -97.5, 799.5], 75, -6, 30],
    ['sky_hamlet', 'A sky hamlet', 'A paved yard round a fire, with the homes of people long gone.', 'sky', [-423, 601, 769], -130.9, -31.4, 25],
    ['sky_waterfall', 'A waterfall off an island', 'A pond spills over the rim of its island and frays into mist.', 'sky', [30, 430, 715], -133.5, -26.9, 25]
  ]),
  day('bamboo', 147, 'A bamboo forest. Run with VOXEL_SEED=42.', [
    ['bamboo_forest', 'A bamboo forest', 'Bamboo stands so close that you walk it by its narrow ways. Pandas live here.', 'biome', [-564.5, 35.5, 254.5], -90, 5, 30]
  ]),
  day('night', 1494, 'The night sky.', [
    ['aurora', 'The aurora', 'Slow green and violet curtains in the night sky of cold lands.', 'night', [-1112.5, 40.5, 584.5], 270, 14, 24],
    ['aurora_up', 'The aurora overhead', 'Looking up into the curtains.', 'night', [-1112.5, 40.5, 584.5], 270, 40, 4],
    ['night_sky', 'Stars', 'The star field turns once a day; there is no aurora over the temperate lands.', 'night', [0.5, 140.5, 0.5], 270, 14, 20],
    ['moon', 'The moon', 'The moon goes through phases, and at night it is the world’s key light.', 'night', [0.5, 200.5, 0.5], -61, 67, 8]
  ])
]

const manifest = {}
for (const sc of SCENARIOS) {
  // Clear weather and no mist, and the time the rain takes to stop
  const prelude = [...['/weather clear 3000', '/mist clear'].flatMap((text) => [{ op: 'chat', action: 'type', text }, { op: 'chat', action: 'send' }]),
    { op: 'wait', seconds: 30 }, ...sc.prelude]
  const steps = [{ op: 'creative', on: true }, { op: 'fly', on: true }, ...prelude]
  let budget = prelude.reduce((a, s) => a + (s.op === 'wait' ? s.seconds : 0), 0)
  for (const [slug, title, caption, group, pos, yaw, pitch, settle] of sc.shots) {
    steps.push({ op: 'teleport', pos, yaw, pitch }, { op: 'wait', seconds: settle }, { op: 'teleport', pos, yaw, pitch },
      { op: 'screenshot', name: slug, hideHud: true })
    budget += settle
    manifest[slug] = { title, caption, group }
  }
  const file = path.join(root, 'OpenGLTest/visual-examples', `wiki-${sc.name}.json`)
  const header = `// ${sc.comment} Generated by tools/generate-wiki-shots.mjs. From OpenGLTest/:\n//   VOXEL_TIME=${sc.time} VOXEL_SCRIPT=visual-examples/wiki-${sc.name}.json\n// Shots land in visual/wiki-${sc.name}/ (about ${budget} s of settle time).\n`
  fs.writeFileSync(file, `${header}{\n  "steps": [\n${steps.map((s) => '    ' + JSON.stringify(s)).join(',\n')}\n  ]\n}\n`)
  console.log(`wiki-${sc.name}.json: ${sc.shots.length} shots, ~${budget} s settle, VOXEL_TIME=${sc.time}`)
}
fs.mkdirSync(path.join(root, 'wiki/data'), { recursive: true })
fs.writeFileSync(path.join(root, 'wiki/data/screenshots.json'), JSON.stringify(manifest, null, 2) + '\n')
console.log(`manifest: ${Object.keys(manifest).length} shots`)
