import { defineConfig } from 'vitepress'

export default defineConfig({
  title: 'CSVoxelEngine Wiki',
  description: 'Blocks, items, mobs and engine docs for the CSVoxelEngine voxel game',
  base: '/CSVoxelEngine/',
  cleanUrls: true,
  themeConfig: {
    search: { provider: 'local' },
    nav: [
      { text: 'Game', link: '/game/' },
      { text: 'Developer', link: '/dev/' },
      { text: 'Credits', link: '/credits' }
    ],
    sidebar: {
      '/game/': [
        { text: 'Game', items: [
          { text: 'Overview', link: '/game/' },
          { text: 'Controls', link: '/game/controls' },
          { text: 'Survival', link: '/game/survival' },
          { text: 'Map and quest book', link: '/game/map-and-quests' },
          { text: 'Crafting and building', link: '/game/crafting' },
          { text: 'Metals and progression', link: '/game/progression' },
          { text: 'Settings', link: '/game/settings' },
          { text: 'Commands', link: '/game/commands' }
        ] },
        { text: 'World', items: [
          { text: 'Biomes', link: '/game/biomes' },
          { text: 'Wildlife', link: '/game/wildlife' },
          { text: 'Terrain', link: '/game/terrain' },
          { text: 'Layers', link: '/game/layers' },
          { text: 'Places', link: '/game/places' },
          { text: 'Battle tower', link: '/game/battle-tower' },
          { text: 'Bosses', link: '/game/bosses' },
          { text: 'Waystones', link: '/game/waystones' }
        ] },
        { text: 'Systems', items: [
          { text: 'From fire to steel', link: '/game/metalworking' },
          { text: 'Leatherworking', link: '/game/leatherworking' },
          { text: 'Machines', link: '/game/machines' },
          { text: 'Railway', link: '/game/railway' },
          { text: 'Farming, fishing and taming', link: '/game/farming-and-fishing' },
          { text: 'Arcana', link: '/game/arcana' }
        ] },
        { text: 'Reference', items: [
          { text: 'Blocks', link: '/game/blocks/' },
          { text: 'Items', link: '/game/items/' },
          { text: 'Mobs', link: '/game/mobs/' },
          { text: 'Recipes', link: '/game/reference/crafting' },
          { text: 'Structures', link: '/game/structures/' },
          { text: 'Quests', link: '/game/reference/quests' },
          { text: 'Trees', link: '/game/reference/trees' },
          { text: 'Arcana reference', link: '/game/reference/magic' }
        ] }
      ],
      '/dev/': [
        { text: 'Developer', items: [
          { text: 'Overview', link: '/dev/' },
          { text: 'Architecture', link: '/dev/architecture' },
          { text: 'Threading model', link: '/dev/threading' },
          { text: 'Worldgen', link: '/dev/worldgen' },
          { text: 'Saves and multiplayer', link: '/dev/saves-and-multiplayer' }
        ] },
        { text: 'Working with content', items: [
          { text: 'Content schemas', link: '/dev/content-schemas' },
          { text: 'Adding content', link: '/dev/adding-content' },
          { text: 'Testing and visual checks', link: '/dev/testing' },
          { text: 'This wiki', link: '/dev/wiki' }
        ] }
      ]
    },
    socialLinks: [{ icon: 'github', link: 'https://github.com/LordDeatHunter/CSVoxelEngine' }]
  },
  vite: { build: { chunkSizeWarningLimit: 1500 } }
})
