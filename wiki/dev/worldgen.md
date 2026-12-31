# Worldgen

Worldgen is a **pure function of world position and the seed**: each chunk generates its own blocks with no cross-chunk writes, so neighbors agree at their borders without shared state. Only deltas and the seed are saved.

## Invariants

- Nothing the terrain fill lays is ever solid above `height(x, z)`. Heights come from the column cache and already include ravines, sinkholes and the overhanging shapes' real tops.
- Carvers (noise caves, worm tunnels) only remove blocks.
- A per-chunk cave biome map is classified once, right after the column fill and before the carvers, and dresses them: the cave shape, the ore richness, the exclusive cave ores and the palette pass all read it, and its point query equals it across every seam (`plans/BIOMEGEN.md` §12).
- Water fills air up to the column's own level in a wet column. There is no single water plane: oceans sit at sea level, rivers at their own level and ponds at their own surface.
- Generated water and lava are always sources. Cold columns freeze their top water cell into ice.
- Noise seeds derive from the world seed plus fixed per-channel offsets. A new noise takes the next free offset (the table is kept in the biome plan).
- Every feature stamp declares a conservative world-Y band, so chunks outside it skip the stamp with bit-identical output.

## Climate and biomes

Temperature and humidity are read only through one domain-warped reader, so biome, snow, tint, color grade and aurora all agree. The classification is the 3×3 grid on the [biomes page](/game/biomes); borders are smooth weights, and a coherent dither noise breaks material lines into ragged patches.

## Caches

Deterministic worldgen caches (columns, worm cells, tree batches and shapes, canopy tops, site verdicts, hell and sky trees) all use one generational cache. **Only values that are a pure function of the key may live there**: state carrying player edits must never be put in it, because eviction there would be data loss rather than a recompute.

## Layers

The overworld is stacked between a barrier band and the sky. Hell below it and the sky islands above are each a pure function of position, with their own stamps, biomes, flora and trees. A chunk wholly inside a realm skips the overworld pipeline. See the [layers page](/game/layers) for the bands.

Hell's **halls** come from a second, low-frequency noise per layer that lowers the cavern threshold in broad regions; outside them the bias is zero, so the caverns there are untouched, and inside one a cell only ever opens. The **basalt ruins** pick one hashed site per 256-block cell and layer, keep it only in a hall's core, and grow a room layout from the `basalt_ruin` room set out of the site's hash. One cell function, the collapsed room cells over a basalt foundation, serves both the chunk stamp and the point query, so every chunk a ruin crosses draws the same part of it.

## Far-terrain LOD

Full-detail chunks load to 16 chunks (256 blocks). Three rings of regions built of 2-, 4- and 8-block cells extend the view to about 2048 blocks, and an outer ring of 16-block cells takes it as far as 8192 (the Far Distance setting).

The cells are the world's real blocks. One low-priority thread walks the columns nearest first, reads each chunk live when it is loaded, from the save when it was edited, and from worldgen otherwise, and records it as cells, kept per world under `lod/`. A cell is solid when enough of its blocks are, and takes the block most often exposed in it. Every raw block write marks its chunk stale and it is read again, so an edit shows in the distance and no edit path needs a hook of its own for it.
