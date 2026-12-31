using System;
using System.Collections.Generic;
using System.IO;

namespace VoxelEngine.Audio;

/// <summary>
/// Maps the loose <c>.wav</c> files under a folder onto sound groups. A group is the file name
/// with its trailing <c>_N</c> variant index stripped: <c>hit_wood_1</c>, <c>hit_wood_2</c> and
/// <c>hit_wood_3</c> all belong to <c>hit_wood</c>, while <c>hit_default</c> (no numeric suffix)
/// is a group of one. <see cref="SfxManager"/> plays a random clip of a group; the content
/// registry validates block <c>sfx</c> names against the same scan, so authoring a group is
/// just dropping files in the folder. GL-free and device-free, so tests cover it headless.
/// </summary>
public static class SfxLibrary
{
    /// <summary>Group played when a block names no <c>sfx</c> or names an unknown one.</summary>
    public const string DefaultGroup = "hit_default";

    /// <summary>Stone-family hit group (stone, cobblestone, ore, gravel, ...).</summary>
    public const string StoneGroup = "hit_rock";

    /// <summary>Wood-family hit group (log, branch, limb, ...).</summary>
    public const string WoodGroup = "hit_wood";

    /// <summary>Metal-family hit group (ingot blocks, pipes, machines, metal chests).</summary>
    public const string MetalGroup = "hit_metal";

    /// <summary>The anvil's own hit group: a hammer blow on it rings.</summary>
    public const string AnvilGroup = "hit_anvil";

    /// <summary>Glass-family hit group (glass, ice, crystal, lamps).</summary>
    public const string GlassGroup = "hit_glass";

    /// <summary>Plant-family hit group (leaves, flowers, crops, vines): a rustle.</summary>
    public const string PlantGroup = "hit_plant";

    /// <summary>Group played when a hit lands on a mob whose entity file names no <c>hitSfx</c>: a body blow.</summary>
    public const string MobHitGroup = "mob_hit";

    /// <summary>Group played when a hit kills a mob whose entity file names no <c>deathSfx</c>.</summary>
    public const string MobDeathGroup = "mob_death";

    /// <summary>Group played where a fire catches: a campfire, a kiln, a bloomery.</summary>
    public const string IgniteGroup = "ignite";

    /// <summary>Group played where a fire starter's strike did not catch: the sparks fizzle out.</summary>
    public const string IgniteFailGroup = "ignite_fail";

    /// <summary>Group played where the fuse of an explosive is lit.</summary>
    public const string FuseGroup = "fuse";

    /// <summary>The loop heard near an explosive block whose fuse is burning.</summary>
    public const string FuseHissGroup = "fuse_hiss";

    /// <summary>Group played where water puts a lit fuse out.</summary>
    public const string SizzleGroup = "sizzle";

    /// <summary>Group played where an explosion goes off.</summary>
    public const string ExplosionGroup = "explosion";

    /// <summary>Group played where a bell is struck.</summary>
    public const string BellGroup = "bronze_bell";

    /// <summary>Group played when a door starts to swing open.</summary>
    public const string DoorOpenGroup = "door_open";

    /// <summary>Group played when a door starts to swing shut.</summary>
    public const string DoorCloseGroup = "door_close";

    /// <summary>Group played where a hand-built cube of bricks locks into a structure (a kiln, a bloomery, an alloy
    /// furnace).</summary>
    public const string MultiblockFormGroup = "multiblock_form";

    /// <summary>Group played by a quern's stone as it starts to turn, and again while a shaft turns it on: two seconds of stone on stone.</summary>
    public const string QuernGrindGroup = "quern_grind";

    /// <summary>Group played where a quern's rotation crushed its input and threw the result out.</summary>
    public const string QuernDoneGroup = "quern_done";

    /// <summary>Group played by a spinning wheel as it starts to turn, and again with every turn a shaft gives it:
    /// a wooden wheel's patter and creak, one turn long.</summary>
    public const string WheelTurnGroup = "wheel_turn";

    /// <summary>Group played where a spinning wheel's yarn comes off the spindle: the thread snaps.</summary>
    public const string WheelDoneGroup = "wheel_done";

    /// <summary>Group played by a loom as it starts to turn, and again with every turn a shaft gives it: the
    /// shuttle's run and the batten's beat, one turn long.</summary>
    public const string LoomTurnGroup = "loom_turn";

    /// <summary>Group played where a loom's fabric comes off the beam: cut with shears and shaken out.</summary>
    public const string LoomDoneGroup = "loom_done";

    /// <summary>Group played where a hot forged part is quenched in water.</summary>
    public const string QuenchGroup = "quench";

    /// <summary>Group played at a mold a crucible starts to pour into.</summary>
    public const string PourGroup = "pour";

    /// <summary>Group played by a bellows pressed by a landing body or a mechanical stroke.</summary>
    public const string BellowsGroup = "bellows";

    /// <summary>Group played by a pressed bellows as the weight comes off it and it draws air back in.</summary>
    public const string BellowsReturnGroup = "bellows_return";

    /// <summary>Group played where a ripe crop is picked.</summary>
    public const string HarvestGroup = "harvest";

    /// <summary>Group played at a museum pedestal when the last part of its dinosaur goes on.</summary>
    public const string MuseumCompleteGroup = "museum_complete";

    /// <summary>Group played at a waystone a player activates for the first time.</summary>
    public const string WaystoneDiscoverGroup = "waystone_discover";

    /// <summary>Group played where a waystone trip leaves from and where it lands.</summary>
    public const string WaystoneTravelGroup = "waystone_travel";

    /// <summary>Group played when a player takes damage and lives.</summary>
    public const string PlayerHurtGroup = "player_hurt";

    /// <summary>Group played when a player takes the damage that kills them.</summary>
    public const string PlayerDeathGroup = "player_death";

    /// <summary>Group played when an item leaves a throwing hand.</summary>
    public const string ThrowGroup = "throw";

    /// <summary>The grappling hook: swung and let go, its claws biting a block, the loop of its rope reeled in, and the
    /// rope straining under a hanging body.</summary>
    public const string GrappleThrowGroup = "grapple_throw";
    public const string GrappleBiteGroup = "grapple_bite";
    public const string GrappleReelGroup = "grapple_reel";
    public const string RopeCreakGroup = "rope_creak";

    /// <summary>The loop heard near anything that burns, and a burned block falling in on itself.</summary>
    public const string FireCrackleGroup = "fire_crackle";
    public const string FireCollapseGroup = "fire_collapse";

    /// <summary>The hum loops of a turning dynamo, a powered motor and a heating electric furnace.</summary>
    public const string DynamoHumGroup = "dynamo_hum";
    public const string MotorHumGroup = "motor_hum";
    public const string ElectricFurnaceHumGroup = "electric_furnace_hum";

    /// <summary>A yeti's roar, both its fists on the ground, and its boulder of ice breaking up.</summary>
    public const string YetiRoarGroup = "yeti_roar";
    public const string YetiSlamGroup = "yeti_slam";
    public const string FrostBoulderBurstGroup = "frost_boulder_burst";

    /// <summary>A boulder of rock breaking up where it ends: a galeraptor's, and the pyramid's.</summary>
    public const string BoulderBurstGroup = "boulder_burst";

    // The pyramid's traps: a plate giving under a foot, a dart leaving its pipe, the spikes' tile grinding down and the spikes coming
    // up, a cracked floor deciding and going, sand coming down (one row of hatches), the boulder let go and a stretch of its roll
    public const string PuzzleSolvedGroup = "garden_puzzle_solved";
    /// <summary>A stone dragged a hand's breadth and knocking home: a garden's pull stone, a shrine's door bolt.</summary>
    public const string GardenPullStoneGroup = "garden_pull_stone";
    public const string TrapClickGroup = "trap_click";
    public const string TrapDartGroup = "trap_dart";
    public const string TrapPlateGroup = "trap_plate";
    public const string TrapSpikesGroup = "trap_spikes";
    public const string TrapCrumbleGroup = "trap_crumble";
    public const string TrapFloorFallGroup = "trap_floor_fall";
    public const string TrapSandGroup = "trap_sand";
    public const string TrapBoulderLooseGroup = "trap_boulder_loose";
    public const string TrapBoulderRollGroup = "trap_boulder_roll";

    /// <summary>Group played when a bow looses its arrow.</summary>
    public const string BowShootGroup = "bow_shoot";

    /// <summary>Group played where a body crosses a water surface hard enough to throw droplets.</summary>
    public const string SplashGroup = "splash";

    /// <summary>Group played where something small (a drop, an arrow, a frog) crosses a water surface.</summary>
    public const string PlopGroup = "plop";

    /// <summary>Group played where a body comes up out of the water: what it carried streams and drips off it.</summary>
    public const string SplashExitGroup = "splash_exit";

    /// <summary>The group of a splash thrown by a body <paramref name="scale"/> times a player's width: a plop below
    /// <see cref="AudioConfig.SplashMinScale"/>; from there up a splash when it <paramref name="entered"/> the water
    /// and the lighter run-off when it left it.</summary>
    public static string SplashGroupFor(float scale, bool entered = true) =>
        scale < AudioConfig.SplashMinScale ? PlopGroup : entered ? SplashGroup : SplashExitGroup;

    /// <summary>The group a player's health moving from <paramref name="before"/> to <paramref name="after"/> plays:
    /// the death for a drop to nothing, the hurt for any other drop, null when it did not drop.</summary>
    public static string? PlayerDamageGroup(int before, int after) =>
        after >= before ? null : after <= 0 ? PlayerDeathGroup : PlayerHurtGroup;

    /// <summary>Group played when the player collects an item drop.</summary>
    public const string PickupGroup = "item_pickup";

    /// <summary>A battle tower's altar gathering light for its beam, up to the moment it fires.</summary>
    public const string AltarChargeGroup = "altar_charge";

    /// <summary>The altar's beam breaking loose and striking the forcefield.</summary>
    public const string AltarBeamGroup = "altar_beam";

    /// <summary>The forcefield's shimmer dying away as it dissolves.</summary>
    public const string DomeFadeGroup = "dome_fade";

    /// <summary>A defeated tower trembling before it collapses, played over itself again and again.</summary>
    public const string TowerRumbleGroup = "tower_rumble";

    /// <summary>The small key turning in a Lost Garden gate and its plate coming loose.</summary>
    public const string GardenUnlockGroup = "garden_unlock";

    /// <summary>A bud or a carved sigil of a Lost Garden gate waking.</summary>
    public const string GardenBloomGroup = "garden_bloom";

    /// <summary>Thorn vines creaking as they grow over a doorway or let go of it.</summary>
    public const string GardenVinesGroup = "garden_vines";

    /// <summary>A Lost Garden gate that stays shut, shaken.</summary>
    public const string GardenRattleGroup = "garden_rattle";

    /// <summary>The leaves of a gate withering and falling.</summary>
    public const string GardenRustleGroup = "garden_rustle";

    /// <summary>The soft low chord of an opened gate and of a finished room.</summary>
    public const string GardenChordGroup = "garden_chord";

    /// <summary>A small key taken.</summary>
    public const string GardenKeyGroup = "garden_key";

    /// <summary>A Lost Garden statue's joints grinding loose as it wakes.</summary>
    public const string StatueWakeGroup = "statue_wake";

    /// <summary>A woken statue's stone foot coming down.</summary>
    public const string StatueStepGroup = "statue_step";

    /// <summary>A woken statue's fists breaking the ground.</summary>
    public const string StatueSlamGroup = "statue_slam";

    /// <summary>A thornling bursting out of its bush.</summary>
    public const string ThornlingBurstGroup = "thornling_burst";

    /// <summary>A thornling leaping at its target.</summary>
    public const string ThornlingLeapGroup = "thornling_leap";

    /// <summary>A spitter bloom spitting a seed.</summary>
    public const string SpitterSpitGroup = "spitter_spit";

    /// <summary>A spitter bloom's petals clapping shut.</summary>
    public const string SpitterShutGroup = "spitter_shut";

    /// <summary>A moss boar raking the turf before it charges.</summary>
    public const string BoarPawGroup = "boar_paw";

    /// <summary>A moss boar bellowing into its charge.</summary>
    public const string MossBoarBellowGroup = "moss_boar_bellow";

    /// <summary>A woken statue's fist coming round.</summary>
    public const string StatueSwingGroup = "statue_swing";

    /// <summary>A thornling's claws, or a bloom's bite, through the air.</summary>
    public const string ThornlingSwipeGroup = "thornling_swipe";

    /// <summary>A moss boar throwing its tusks up.</summary>
    public const string BoarGoreGroup = "boar_gore";

    /// <summary>A moss boar running head first into a wall.</summary>
    public const string BoarCrashGroup = "boar_crash";

    /// <summary>A garden boss striking the hall's floor with its whole weight.</summary>
    public const string GardenSlamGroup = "garden_slam";

    /// <summary>The slab of a pyramid's burial chamber grinding down into its doorway, or back up.</summary>
    public const string PyramidSlabGroup = "pyramid_slab";

    /// <summary>That slab landing on the doorway's floor.</summary>
    public const string PyramidSlabLandGroup = "pyramid_slab_land";

    /// <summary>The pharaoh's eyes catching light on its throne.</summary>
    public const string PharaohStirGroup = "pharaoh_stir";

    /// <summary>The pharaoh rising from its throne.</summary>
    public const string PharaohRiseGroup = "pharaoh_rise";

    /// <summary>A blow on the pharaoh once his mask is off.</summary>
    public const string PharaohBareHitGroup = "pharaoh_hit_bare";

    // The pharaoh's fight (PharaohEffects): his blade cut and thrown, his body running to sand and standing up again, the
    // crook cast and struck on the floor, his blade let into it, a curse let go, an obelisk breaking out, a sunbeam, his scarabs and his storm (one gust or wave of them,
    // played over and over while they last), the sun drawing light and flaring, the ward, and his mask breaking
    public const string KhopeshSweepGroup = "khopesh_sweep";
    public const string KhopeshThrowGroup = "khopesh_throw";
    public const string SandDissolveGroup = "sand_dissolve";
    public const string SandFormGroup = "sand_form";
    public const string CrookCastGroup = "crook_cast";
    public const string CrookStrikeGroup = "crook_strike";
    public const string PharaohSlamGroup = "pharaoh_slam";
    public const string CurseCastGroup = "curse_cast";
    public const string ObeliskRiseGroup = "obelisk_rise";
    public const string SunBeamGroup = "sun_beam";
    public const string ScarabSwarmGroup = "scarab_swarm";
    public const string SandStormGroup = "sand_storm";
    public const string SunChargeGroup = "sun_charge";
    public const string SunFlareGroup = "sun_flare";
    public const string SandWardGroup = "sand_ward";
    public const string MaskCrackGroup = "mask_crack";
    public const string PharaohScreamGroup = "pharaoh_scream";

    /// <summary>One pass of a cloud of locusts (<see cref="Particles.Swarms.SwarmFlock"/>), played over and over while it is
    /// about.</summary>
    public const string LocustBuzzGroup = "locust_buzz";

    /// <summary>The loops of a giant wasp's wings (<see cref="Entities.Wildlife.WaspBuzz"/>): about its nest, and after
    /// somebody.</summary>
    public const string WaspBuzzGroup = "wasp_buzz";
    public const string WaspAngryBuzzGroup = "wasp_buzz_angry";

    /// <summary>A dead garden boss coming down.</summary>
    public const string GardenFallGroup = "garden_fall";

    /// <summary>The Old Bloom's vine sweeping round the hall.</summary>
    public const string VineLashGroup = "vine_lash";

    /// <summary>One of the Old Bloom's hearts bursting.</summary>
    public const string HeartBurstGroup = "heart_burst";

    /// <summary>A thorn seed of the Old Bloom burying itself in the floor.</summary>
    public const string BloomSeedGroup = "bloom_seed";

    // The Antlered One's hooves: one set down on purpose, one at a walk or a gallop, both hind ones out behind it; and a
    // blow on its soft back
    public const string AntleredHoofGroup = "antlered_hoof";
    public const string AntleredStepGroup = "antlered_step";
    public const string AntleredKickGroup = "antlered_kick";
    public const string AntleredWeakGroup = "antlered_weak";

    /// <summary>The Antlered One's antlers swung sideways.</summary>
    public const string AntlerSweepGroup = "antler_sweep";

    /// <summary>The Antlered One springing off the floor into a leap.</summary>
    public const string AntleredLeapGroup = "antlered_leap";

    /// <summary>The Antlered One's antlers ramming into stone.</summary>
    public const string AntlerRamGroup = "antler_ram";

    /// <summary>A drift spore letting a lit seed go.</summary>
    public const string SporeShootGroup = "spore_shoot";

    /// <summary>The leaf glider snapping open.</summary>
    public const string GliderOpenGroup = "glider_open";

    /// <summary>The leaf glider crumpling shut.</summary>
    public const string GliderFoldGroup = "glider_fold";

    /// <summary>A partial orb's gas let out.</summary>
    public const string OrbVentGroup = "orb_vent";

    /// <summary>An orb table starting to infuse an orb.</summary>
    public const string OrbInfuseGroup = "orb_infuse";

    /// <summary>Gas bubbling into an orb table's orb.</summary>
    public const string OrbBubbleGroup = "orb_bubble";

    /// <summary>A bubble bursting on lava.</summary>
    public const string LavaBubbleGroup = "lava_bubble";

    /// <summary>An orb table's orb filled to the brim.</summary>
    public const string OrbFullGroup = "orb_full";

    /// <summary>A filled orb hopping off an orb table.</summary>
    public const string OrbPopGroup = "orb_pop";

    /// <summary>Group played when the player equips an item on the hotbar or wears gear.</summary>
    public const string EquipGroup = "equip";

    /// <summary>Group played when the player takes worn gear off.</summary>
    public const string UnequipGroup = "unequip";

    /// <summary>Group played when an item moves between slots of the open panel.</summary>
    public const string UiClickGroup = "ui_click";

    /// <summary>Group played when the mouse button goes down on a button, a tab, a toggle or a list row.</summary>
    public const string UiPressGroup = "ui_press";

    /// <summary>Group played when the mouse button comes back up from one: <see cref="UiPressGroup"/>'s clips
    /// reversed.</summary>
    public const string UiReleaseGroup = "ui_release";

    /// <summary>Group played when the inventory panel opens.</summary>
    public const string UiOpenGroup = "ui_open";

    /// <summary>Group played when the inventory panel closes: <see cref="UiOpenGroup"/>'s clip reversed.</summary>
    public const string UiCloseGroup = "ui_close";

    /// <summary>Group played when the player crafts a recipe.</summary>
    public const string CraftGroup = "craft";

    /// <summary>Group played when a tool or a shield runs out of durability and shatters.</summary>
    public const string ToolBreakGroup = "tool_break";

    /// <summary>Group played when a chest lid starts to swing open.</summary>
    public const string ChestOpenGroup = "chest_open";

    /// <summary>Group played when a chest lid starts to swing shut.</summary>
    public const string ChestCloseGroup = "chest_close";

    /// <summary>Group played when a chest that stays shut (locked, or not to be reached yet) rattles under a hand.</summary>
    public const string ChestLockedGroup = "chest_locked";

    /// <summary>Group played when a battle tower's floor is cleared and its door opens.</summary>
    public const string FloorClearGroup = "floor_clear";

    /// <summary>Group played as a quest-complete toast slides in (one per card).</summary>
    public const string QuestCompleteGroup = "quest_complete";

    /// <summary>Group played when a staff casts a spell (the caster's own cast).</summary>
    public const string SpellCastGroup = "spell_cast";

    /// <summary>Group played where a spell bolt lands near the camera.</summary>
    public const string SpellImpactGroup = "spell_impact";

    /// <summary>Group played ambiently from time to time by a skeleton near the camera.</summary>
    public const string SkeletonRattleGroup = "skeleton_rattle";

    /// <summary>Group played when a slime launches a hop (a random clip: slime_jump_1 or _2).</summary>
    public const string SlimeJumpGroup = "slime_jump";

    /// <summary>Group played when a slime lands on the ground after a hop or a fall.</summary>
    public const string SlimeLandGroup = "slime_land";

    /// <summary>Group played ambiently from time to time by a crow near the camera.</summary>
    public const string CrowCawGroup = "crow_caw";

    /// <summary>Group played ambiently from time to time by a duck near the camera: a few quacks.</summary>
    public const string DuckAmbientGroup = "duck_ambient";

    /// <summary>Group played ambiently from time to time by a camel near the camera: a low, gurgling groan.</summary>
    public const string CamelAmbientGroup = "camel_ambient";

    /// <summary>One pull at an udder: a jet of milk into the pail.</summary>
    public const string MilkSquirtGroup = "milk_squirt";

    /// <summary>Group played ambiently from time to time by a cow near the camera: a moo.</summary>
    public const string CowAmbientGroup = "cow_ambient";

    /// <summary>Group played ambiently from time to time by a panda near the camera: a soft, wavering bleat.</summary>
    public const string PandaAmbientGroup = "panda_ambient";

    /// <summary>Group played ambiently from time to time by a buffalo near the camera: a deep grumble.</summary>
    public const string BuffaloAmbientGroup = "buffalo_ambient";

    /// <summary>Group of a raptor's call: two rising barks and a trill, which its pack answers.</summary>
    public const string RaptorCallGroup = "jungle_raptor_call";

    /// <summary>Group of a pterodactyl's call from its perch or its circle: a hoarse, falling cry.</summary>
    public const string PterodactylCallGroup = "pterodactyl_call";

    /// <summary>Group of a pterodactyl starting its dive: a long shriek.</summary>
    public const string PterodactylDiveGroup = "pterodactyl_dive";

    /// <summary>Group played ambiently from time to time by a triceratops near the camera: a low, breathy rumble.</summary>
    public const string TriceratopsAmbientGroup = "triceratops_ambient";

    /// <summary>Group of a triceratops losing its temper, charging and ramming: a deep bellow.</summary>
    public const string TriceratopsRoarGroup = "triceratops_roar";

    /// <summary>Group of a triceratops' footfall, over the sound of the ground it treads: a dull thud.</summary>
    public const string TriceratopsStepGroup = "triceratops_step";

    /// <summary>Group of a T-rex's footfall: tons set down, felt as much as heard.</summary>
    public const string TRexStepGroup = "trex_step";

    /// <summary>Group of a T-rex's jaws snapping shut on somebody or on nothing.</summary>
    public const string TRexBiteGroup = "trex_bite";

    // The rest of a T-rex's fight: its tail coming round, a foot or its whole body coming down, its skull into rock
    public const string TRexTailGroup = "trex_tail";
    public const string TRexStompGroup = "trex_stomp";
    public const string TRexRamGroup = "trex_ram";

    /// <summary>Group of a T-rex's roar: as it wakes, before a charge, to stagger and as it starts to rage.</summary>
    public const string TRexRoarGroup = "trex_roar";

    /// <summary>Group of a sleeping T-rex's snore, now and then: what tells a careful player it is there.</summary>
    public const string TRexSnoreGroup = "trex_snore";

    /// <summary>Group of a T-rex stirring in its sleep: a growl and a sniff, the last warning.</summary>
    public const string TRexStirGroup = "trex_stir";

    /// <summary>Group played ambiently from time to time by a boar near the camera.</summary>
    public const string BoarAmbientGroup = "boar_ambient";

    /// <summary>Group played ambiently from time to time by a dire boar near the camera.</summary>
    public const string DireBoarAmbientGroup = "dire_boar_ambient";

    /// <summary>Group played when a blade (slice, sword or axe chop) starts a swing: a swoosh.</summary>
    public const string SwooshGroup = "swoosh";

    /// <summary>Group played as a whip is wound up: its leather creaks.</summary>
    public const string WhipCreakGroup = "whip_creak";

    /// <summary>Group played as a wound-up whip swings round behind.</summary>
    public const string WhipSwishGroup = "whip_swish";

    /// <summary>Group played when a whip's lash ends on nothing or on a wall: a sharp dry crack.</summary>
    public const string WhipCrackGroup = "whip_crack";

    /// <summary>Group played when a whip's lash lands on a body: a duller smack.</summary>
    public const string WhipHitGroup = "whip_hit";

    /// <summary>Group played when the cloud boots' air jump bursts its cloud ring under the jumper: a poof.</summary>
    public const string PoofGroup = "poof";

    /// <summary>Group played when a garden boss's root breaks through the floor.</summary>
    public const string RootBurstGroup = "root_burst";

    /// <summary>Group played when the Old Bloom wakes, or shrieks over a dead heart.</summary>
    public const string BloomCryGroup = "bloom_cry";

    /// <summary>Group played while the Old Bloom's petals peel off its hearts: a slow, wet creak.</summary>
    public const string BloomPeelGroup = "bloom_peel";

    /// <summary>Group played when a leaf of the covered Old Bloom shrugs off a blow: a dull, springy, leafy thwack.</summary>
    public const string BloomShrugGroup = "bloom_shrug";

    /// <summary>Group played when the Antlered One bellows, waking or starting to rage.</summary>
    public const string AntleredRoarGroup = "antlered_roar";

    /// <summary>Group played now and then by a forest ent asleep: a tree that creaks with no wind in it.</summary>
    public const string EntCreakGroup = "ent_creak";

    /// <summary>Group played as a waking forest ent's bark splits over its face.</summary>
    public const string EntSplitGroup = "ent_split";

    /// <summary>Group played when a forest ent roars, out of the ground or starting to rage.</summary>
    public const string EntRoarGroup = "ent_roar";

    /// <summary>Group played when a forest ent's crown is shaken or loses its leaves.</summary>
    public const string EntRustleGroup = "ent_rustle";

    /// <summary>A planted ent shoots up out of the ground: soil heaving, wood growing under strain, leaves unfolding.</summary>
    public const string EntSproutGroup = "ent_sprout";

    /// <summary>A forest ent's roots tear out of the soil.</summary>
    public const string EntUprootGroup = "ent_uproot";

    /// <summary>A forest ent's whole trunk comes down.</summary>
    public const string EntToppleGroup = "ent_topple";

    // A forest ent's blows: an arm through the air, dragged through the turf, a fist or a foot coming down, an acorn landing
    public const string EntSwingGroup = "ent_swing";
    public const string EntRakeGroup = "ent_rake";
    public const string EntPoundGroup = "ent_pound";
    public const string EntAcornGroup = "ent_acorn";

    // What the Skeleton King's hazards do: a spike of bone up through the roof, a ring of them at once, bones out of the sky
    public const string KingBurstGroup = "king_burst";
    public const string KingCageGroup = "king_cage";
    public const string KingRainGroup = "king_rain";

    /// <summary>Group played when a sandworm roars at the head of its call.</summary>
    public const string WormRoarGroup = "worm_roar";

    /// <summary>Group played over and over by a sandworm swimming under the sand, and as it drums.</summary>
    public const string WormRumbleGroup = "worm_rumble";

    /// <summary>Group played when a sandworm breaks out of the ground.</summary>
    public const string WormBreachGroup = "worm_breach";

    /// <summary>Group played when a spout of sand bursts out of the ground.</summary>
    public const string WormEruptGroup = "worm_erupt";

    /// <summary>Group played when a sandworm's tail, or its dying head, comes down flat.</summary>
    public const string WormSlamGroup = "worm_slam";

    /// <summary>Group played when a sandworm lands or goes back under the sand.</summary>
    public const string WormDiveGroup = "worm_dive";

    /// <summary>Group played over and over while a sandworm slides along the sand.</summary>
    public const string WormSlideGroup = "worm_slide";

    /// <summary>Group played when a sandworm spits out a mouthful of sand.</summary>
    public const string WormHeaveGroup = "worm_heave";

    /// <summary>Group played when a standing sandworm's throat swells before it spews its venom.</summary>
    public const string WormHissGroup = "worm_hiss";

    /// <summary>Group played when a plate on a sandworm's back turns a blow.</summary>
    public const string WormPlateGroup = "worm_plate";

    // The sandworm about to strike: its throat, the length of it going up, venom on its way up; and the strike: its jaws
    // shutting, a moment of the stream it spews, a glob of venom landing
    public const string WormGrowlGroup = "worm_growl";
    public const string WormRearGroup = "worm_rear";
    public const string WormGulpGroup = "worm_gulp";
    public const string WormChompGroup = "worm_chomp";
    public const string WormSpewGroup = "worm_spew";
    public const string WormSplatGroup = "worm_splat";

    /// <summary>A line cast out.</summary>
    public const string FishingCastGroup = "fishing_cast";

    /// <summary>A fish taking the lure.</summary>
    public const string FishingBiteGroup = "fishing_bite";

    /// <summary>The loop of a reel winding.</summary>
    public const string FishingReelGroup = "fishing_reel";

    // A felled tree (FellSounds): its trunk giving way, the loops of its groan and its crown's rush, a piece snapping off
    public const string TreeGiveGroup = "tree_give";
    public const string TreeFallGroup = "tree_fall";
    public const string TreeRushGroup = "tree_rush";
    public const string TreeBreakGroup = "tree_break";

    /// <summary>A felled tree coming down.</summary>
    public const string TreeCrashGroup = "tree_crash";

    /// <summary>The ground under a whole tree coming down, played with its crash.</summary>
    public const string TreeBoomGroup = "tree_boom";

    /// <summary>A harmful status effect taking hold.</summary>
    public const string EffectHarmGroup = "effect_harm";

    /// <summary>A helpful status effect taking hold.</summary>
    public const string EffectBoonGroup = "effect_boon";

    /// <summary>A status effect wearing off.</summary>
    public const string EffectEndGroup = "effect_end";

    /// <summary>The tick of an effect that hurts, unless its file names another.</summary>
    public const string EffectTickGroup = "effect_tick";

    /// <summary>A dead player breathing again.</summary>
    public const string RespawnGroup = "respawn";

    /// <summary>The loop of a machine of cogs a shaft turns (a trip hammer, an assembler, a track drive).</summary>
    public const string MachineGearsGroup = "machine_gears";

    /// <summary>The loop of a sawmill at work.</summary>
    public const string MachineSawGroup = "machine_saw";

    /// <summary>The loop of a stamp mill at work.</summary>
    public const string MachineStampGroup = "machine_stamp";

    /// <summary>The loop of a water wheel turning, and of an ore washer at work.</summary>
    public const string MachineWashGroup = "machine_wash";

    /// <summary>The loop of a steam engine running.</summary>
    public const string MachineSteamGroup = "machine_steam";

    /// <summary>The loop of a windmill turning.</summary>
    public const string MachineSailsGroup = "machine_sails";

    /// <summary>The loop of a lit campfire.</summary>
    public const string CampfireCrackleGroup = "campfire_crackle";

    /// <summary>The loop of open lava.</summary>
    public const string LavaSimmerGroup = "lava_simmer";

    /// <summary>The loop of a scorchback rolling.</summary>
    public const string ScorchbackRollGroup = "scorchback_roll";

    /// <summary>A lunging scorchback striking something.</summary>
    public const string ScorchbackImpactGroup = "scorchback_impact";

    /// <summary>A fire wisp's bolt bursting.</summary>
    public const string FireboltImpactGroup = "firebolt_impact";

    /// <summary>Thunder overhead.</summary>
    public const string ThunderNearGroup = "thunder_near";

    /// <summary>Thunder far off.</summary>
    public const string ThunderFarGroup = "thunder_far";

    /// <summary>A drop falling in a cave.</summary>
    public const string CaveDripGroup = "cave_drip";

    /// <summary>The Magma Elemental's roar.</summary>
    public const string MagmaRoarGroup = "magma_roar";

    /// <summary>The Magma Elemental's fist, or its boulder, striking.</summary>
    public const string MagmaSlamGroup = "magma_slam";

    /// <summary>A wave or a jet of the Magma Elemental's lava.</summary>
    public const string MagmaSurgeGroup = "magma_surge";

    /// <summary>The Magma Elemental's lance: a jet the length of its hall.</summary>
    public const string MagmaLanceGroup = "magma_lance";

    /// <summary>Lava bursting up out of the floor.</summary>
    public const string MagmaEruptGroup = "magma_erupt";

    /// <summary>A gob of melt landing.</summary>
    public const string MagmaBombGroup = "magma_bomb";

    /// <summary>The lava opening or closing over the Magma Elemental.</summary>
    public const string MagmaGurgleGroup = "magma_gurgle";

    /// <summary>The Magma Elemental's body running down into the lake.</summary>
    public const string MagmaMeltGroup = "magma_melt";

    /// <summary>The loop of a quill writing in the codex.</summary>
    public const string QuillScratchGroup = "quill_scratch";

    /// <summary>A page turned.</summary>
    public const string PageTurnGroup = "page_turn";

    /// <summary>A book opened.</summary>
    public const string BookOpenGroup = "book_open";

    /// <summary>A book shut.</summary>
    public const string BookCloseGroup = "book_close";

    /// <summary>A thing written into the codex.</summary>
    public const string StudyNoteGroup = "study_note";

    /// <summary>An aspect learned.</summary>
    public const string AspectLearnedGroup = "aspect_learned";

    /// <summary>The loop of an alembic smelting.</summary>
    public const string AlembicSimmerGroup = "alembic_simmer";

    /// <summary>An alembic's glass stirred.</summary>
    public const string AlembicStirGroup = "alembic_stir";

    /// <summary>Gas going through a pipe into an orb table.</summary>
    public const string GasHissGroup = "gas_hiss";

    /// <summary>The group a hit on (or the mining of) a block plays: its authored <c>sfx</c>, the default for an
    /// unknown or air id, which is also what a block with no authored sfx plays.</summary>
    public static string HitGroupOf(ushort blockId) => BlockType.ById[blockId]?.Sfx ?? DefaultGroup;

    /// <summary>
    /// Every group directly under <paramref name="root"/> (subfolders are ignored, so the
    /// ambience tracks in <c>ambience/</c> never become hit groups). Clips are file-name
    /// sorted, which makes the random picker's output reproducible in tests.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Scan(string root)
    {
        var groups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (Directory.Exists(root))
        {
            var paths = Directory.GetFiles(root, "*.wav", SearchOption.TopDirectoryOnly);
            Array.Sort(paths, StringComparer.Ordinal);
            foreach (var path in paths)
            {
                var group = GroupOf(Path.GetFileNameWithoutExtension(path));
                if (!groups.TryGetValue(group, out var clips))
                    groups[group] = clips = [];
                clips.Add(path);
            }
        }

        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (group, clips) in groups)
            result[group] = clips;
        return result;
    }

    /// <summary>
    /// Group a <c>.wav</c> file (without extension) belongs to: strips a trailing
    /// <c>_&lt;digits&gt;</c> variant index, otherwise keeps the whole name. So
    /// <c>hit_rock_2</c> is <c>hit_rock</c> and <c>hit_default</c> is <c>hit_default</c>.
    /// </summary>
    public static string GroupOf(string fileNameWithoutExtension)
    {
        var underscore = fileNameWithoutExtension.LastIndexOf('_');
        if (underscore > 0 && underscore < fileNameWithoutExtension.Length - 1
            && int.TryParse(fileNameWithoutExtension.AsSpan(underscore + 1), out _))
            return fileNameWithoutExtension[..underscore];
        return fileNameWithoutExtension;
    }
}
