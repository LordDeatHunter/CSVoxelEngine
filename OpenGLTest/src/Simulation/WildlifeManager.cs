using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Perching;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Interaction;
using VoxelEngine.Magic;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Dinosaurs;
using VoxelEngine.Simulation.SkyFauna;
using VoxelEngine.Simulation.SpawnBoosts;
using VoxelEngine.Status;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.Simulation;

/// <summary>
/// Owns the animals of the wild (<see cref="Animal"/>: <see cref="Deer"/>, <see cref="Boar"/>,
/// <see cref="Crow"/>, <see cref="Dragonfly"/>): on the shared realm frame (<see cref="RealmMobManager{TMob}"/>)
/// each animal reacts only to the players it heeds (<see cref="Animal.Heeds"/>) and wanders otherwise, an attack
/// is billed at its impact to every target it still reaches (<see cref="Animal.TryTakeStrike"/>), a launched
/// <see cref="Scorchback"/> rams every player and mob in its way (<see cref="Animal.IsRamming"/>), a
/// <see cref="CorpseBloom"/>'s cloud poisons every player and mob standing in it, a <see cref="FireWisp"/>'s
/// firebolt burns the player it touches (<see cref="Firebolts"/>), and no animal
/// despawns for standing idle (the hostile kinds among them do, <see cref="WildlifeSpecies.FillsHostileCap"/>). It spawns herds and flocks on dry surface around the players (a flyer in the open
/// air over its column)
/// (<see cref="MobSpawner.TryFindSurfaceSpawn(ChunkManager, SpawnOrigin, float, float, int, out int, out int, out int)"/>),
/// the species picked for the column's biome (<see cref="WildlifeSpawnRules"/>), under the wildlife budget
/// (<see cref="MobCaps.WildlifeCap"/>) that stands beside the hostile mobs' cap; a fire wisp rises over lava
/// instead (<see cref="TrySpawnWisp"/>), and the critters among the species come from a <see cref="CritterSpawner"/>
/// on a clock and a budget of their own. Where a player stands may boost some species round them on a clock and a
/// headroom of their own (<see cref="SpawnBoostTable"/>: fish at a shore and at sea, crabs on a sandy shore). At night the species that sleep
/// lie down (<see cref="Animal.TickSleep"/>), and a sleeping animal is handed no target. Main thread only.
/// </summary>
public sealed class WildlifeManager : RealmMobManager<Animal>
{
    // The registered species' content by WildlifeKind; null where a species' entity is not registered
    private readonly EntityType?[] _types = new EntityType?[WildlifeSpecies.Names.Length];

    // Every live mob of the world, for the corpse bloom's cloud and a ramming body; null (tests) leaves only the
    // animals
    private readonly IReadOnlyList<Mob>? _bystanders;

    // How deep the night of the frame being ticked is (DayCycle.NightFactor)
    private float _night;

    // The critters among the species spawn on a clock and under a budget of their own
    private readonly CritterSpawner _critters;

    // What lives among the sky islands: whose the spawn turns up there are, and what the cloud sheep do together
    private readonly SkyFaunaSpawner _sky;
    private readonly CloudSheepHerds _herds = new();

    // The spawn boosts of the species it runs, per player
    private readonly WildlifeBoosts _boosts;

    // The dinosaurs of the underground jungle: where they turn up, and the raptors' pack hunt and how they roam
    private readonly DinosaurSpawns _dinosaurs;
    private readonly RaptorPacks _raptors = new();
    private readonly DinosaurRoam _roam = new();

    /// <summary>The boars killed since a dire boar last died, and what they make of the next boar spawn.</summary>
    public MinibossOdds DireBoars { get; } = new(WildlifeConfig.DireBoarOddsCap, WildlifeConfig.DireBoarOddsHalfKills);

    /// <summary>The dinosaurs killed since a T-rex last came, and what they make of the next dinosaur spawn.</summary>
    public MinibossOdds TRexes { get; } = new(TRexConfig.OddsCap, TRexConfig.OddsHalfKills);

    /// <summary>How a T-rex breaks its way through leaves and thin trees (set by <c>World</c> where the world is authoritative;
    /// null in tests).</summary>
    internal TRexTrample? Trample { get; set; }

    /// <summary>The carrion the world's kills leave, and what it tells the vultures.</summary>
    public Scavenging Scavenging { get; } = new();

    /// <summary>Plays a sound group at a position (set by <c>World</c> where the animals are simulated: singleplayer,
    /// and a server, which sends it to the players near it); a body that breaks on what it rams (a tumbleweed) calls
    /// it with its death sound. Null on a client, whose mirrors hear the server's.</summary>
    public Action<string, Vector3>? PlaySound { get; set; }

    /// <summary>Deals a ridden ram's blow to a mob as its front rider's own (set by <c>World</c>; null in tests, where it is
    /// nobody's).</summary>
    public Action<Animal, Mob>? RiderStrike { get; set; }

    /// <summary>Shows an effect to everybody near it (set by <c>World</c>; null in tests): the puff over an animal somebody
    /// spooked.</summary>
    public Action<SpellFx>? ShowEffect { get; set; }

    /// <summary>
    /// Takes every wild animal among <paramref name="types"/>, validating its content first so a model missing a
    /// part, clip or event fails at startup naming its file; any other entity is ignored. Joins
    /// <paramref name="caps"/> (the world's), or caps itself alone when none is given (tests).
    /// <paramref name="bystanders"/> is every live mob of the world (<c>World.Mobs</c>), which a corpse bloom's
    /// cloud poisons; without it only the animals themselves stand in a cloud.
    /// </summary>
    public WildlifeManager(IEnumerable<EntityType> types, MobCaps? caps = null, IReadOnlyList<Mob>? bystanders = null)
        : base(caps)
    {
        _bystanders = bystanders;
        _critters = new CritterSpawner(this, Caps);
        _boosts = new WildlifeBoosts(this, Caps);
        _dinosaurs = new DinosaurSpawns(this, Caps);
        _sky = new SkyFaunaSpawner(this);
        _frost = new FrostAttacks(Hit);
        _trexes = new TRexAttacks(Hit);
        foreach (var type in types)
        {
            if (WildlifeSpecies.KindOf(type.Name) is not { } kind) continue;
            WildlifeSpecies.ValidateContent(type);
            _types[(int)kind] = type;
        }
    }

    /// <inheritdoc />
    public override bool IsWildlife => true;

    /// <inheritdoc />
    public override int LivingCritters
    {
        get
        {
            var count = 0;
            foreach (var mob in Mobs)
                if (!mob.IsDying && WildlifeSpecies.IsCritter(mob.Kind)) count++;
            return count;
        }
    }

    /// <inheritdoc />
    public override int LivingUnderHostileCap
    {
        get
        {
            var count = 0;
            foreach (var mob in Mobs)
                if (mob is { IsDying: false, IsBoosted: false, IsKept: false } && CountsAsHostile(mob)) count++;
            return count;
        }
    }

    /// <inheritdoc />
    public override int LivingWithin(Vector3 at, float radius) =>
        MobCaps.CountLivingWithin(Mobs, at, radius, CountsAsHostile);

    private static readonly Func<Animal, bool> CountsAsHostile = static mob => WildlifeSpecies.FillsHostileCap(mob.Kind);

    /// <summary>Whether the content of species <paramref name="kind"/> is registered, so it can spawn.</summary>
    public bool Runs(WildlifeKind kind) => _types[(int)kind] != null;

    /// <inheritdoc />
    protected override bool SpawnAllowed => Caps.AllowsWildlifeSpawn;

    /// <inheritdoc />
    protected override float SpawnHaste => Caps.WildlifeSpawnHaste;

    /// <inheritdoc />
    protected override bool DespawnsWhenIdle(Animal mob) => CountsAsHostile(mob) && !mob.Type.IsDinosaur;

    /// <inheritdoc />
    protected override int PickTarget(Animal mob, IReadOnlyList<IMobTarget> targets, float deltaTime, ChunkManager chunks)
    {
        mob.TickBond(deltaTime);
        if (mob.TickFood(targets, deltaTime, chunks)) ShowEffect?.Invoke(TamingInteraction.GrayPuff(mob));
        mob.TickSleep(_night, targets, deltaTime);
        mob.TickStay();
        mob.FeelWind(_wind, _stormy);
        mob.FeelHour(_night, deltaTime, chunks);
        // A tamed animal is nobody's prey and nobody's threat: it reacts to no player (it stays, or follows its owner)
        if (mob.IsTamed || mob.IsAsleep || !mob.Heeds(targets))
        {
            mob.Interest.NoteIdle(deltaTime);
            return -1;
        }
        var picked = mob.PickTarget(targets, deltaTime, chunks);
        // One that knows who wronged it goes for them, however near somebody else stands
        if (mob.Quarry is { IsDead: false, IsImmune: false } quarry && !mob.IsBlinded)
            for (var i = 0; i < targets.Count; i++)
                if (ReferenceEquals(targets[i], quarry)) return i;
        // And one with somebody's food on its mind minds them
        if (!mob.IsBlinded && mob.FoodTargetIn(targets) is >= 0 and var holder) return holder;
        return picked >= 0 && mob.Ignores(targets[picked]) ? -1 : picked;
    }

    /// <summary>Takes a tamed animal that left every player's play out of the world whole (the world keeps its save
    /// data until a player comes near again, <c>WorldPersistence</c>); null keeps it simulated where it is.</summary>
    public Action<Animal>? ParkTamed { get; set; }

    /// <summary>What brings a companion left behind back to its owner.</summary>
    internal CompanionCatchUp CatchUp { get; } = new();

    /// <inheritdoc />
    protected override bool TickCarried(Animal mob, float deltaTime)
    {
        // Only a front rider carries it; with somebody behind alone it stands under its own body (WanderGoalOf)
        if (!mob.IsDriven) return false;
        mob.TickRidden(deltaTime);
        return true;
    }

    /// <inheritdoc />
    protected override bool TickCarriedMirror(Animal mob, float deltaTime)
    {
        if (!mob.IsCarriedHere) return false;
        mob.TickRidden(deltaTime);
        return true;
    }

    /// <inheritdoc />
    protected override Vector3? WanderGoalOf(Animal mob, IReadOnlyList<IMobTarget> targets, float deltaTime,
        ChunkManager chunks)
    {
        if (mob.Bond is not { } bond)
            return mob.Bait?.Position ?? DinosaurDread.GoalOf(mob, Mobs)
                ?? KeptToBamboo(mob, base.WanderGoalOf(mob, targets, deltaTime, chunks), chunks);
        if (mob.IsUndying) return PetRoam.Goal(mob, PetFollow.OwnerOf(bond, mob.Position, targets), deltaTime, chunks);
        // A rider sits on it with nobody steering: it waits where it was left
        if (bond.Ridden || mob.IsBeingMilked) return null;
        return mob.FollowGoal(PetFollow.OwnerOf(bond, mob.Position, targets));
    }

    // A panda keeps to its forest: a stroll that would end outside it leads back to the glade in its middle instead
    private static Vector3? KeptToBamboo(Animal mob, Vector3? goal, ChunkManager chunks)
    {
        if (mob.Kind != WildlifeKind.Panda || goal is not { } to) return goal;
        var (x, _, z) = to.BlockCell();
        if (MobSpawner.IsBambooForest(chunks, x, z)) return goal;
        return BambooGroves.Near(x, z, PandaConfig.HomeRangeBlocks) is { } home
            ? new Vector3(home.X + 0.5f, to.Y, home.Z + 0.5f)
            : goal;
    }

    /// <inheritdoc />
    protected override bool Park(Animal mob)
    {
        if (ParkTamed == null || mob.IsRidden) return false;
        ParkTamed(mob);
        return true;
    }

    private ushort _saddleItem;

    /// <inheritdoc />
    protected override void OnDeath(Animal mob)
    {
        // A player's boar kill raises the dire boar's odds; a dire boar's death, whoever dealt it, starts them over
        if (mob.Kind == WildlifeKind.DireBoar) DireBoars.Reset();
        else if (mob.Kind == WildlifeKind.Boar && mob.KillerQuests != null) DireBoars.NoteKill();
        // A dinosaur's raises the T-rex's, which start over once one has come (DinosaurSpawns)
        else if (mob.Type is { IsDinosaur: true, IsMiniboss: false } && mob.KillerQuests != null) TRexes.NoteKill();
    }

    /// <inheritdoc />
    protected override void DropWorn(Animal mob, DropManager drops)
    {
        // A sheep shorn a while ago has no wool to leave
        if (mob is CloudSheep { IsWoolly: true })
            drops.SpawnAt(ContentRegistry.RequireItem(CloudSheep.WoolItem).Id, mob.Position,
                count: Random.Shared.Next(CloudSheepConfig.WoolMin, CloudSheepConfig.WoolMax + 1));
        // What it carried spills once, with the chest itself
        if (mob.Bond is { Chests: { } chests } laden)
        {
            laden.Chests = null;
            ChestManager.SpillAt(chests, mob.Position, drops);
            drops.SpawnAt(mob.Type.Mount!.Chests!.Item, mob.Position);
        }
        if (mob.Bond is not { Saddles: > 0 and var saddles }) return;
        if (_saddleItem == 0) _saddleItem = ContentRegistry.RequireItem(MountItems.SaddleItem).Id;
        drops.SpawnAt(_saddleItem, mob.Position, count: saddles);
    }

    /// <summary>Where the birds find a wire to sit on and a place no other bird has (set by <c>World</c> where it is
    /// authoritative; null in tests, whose birds know trees and ground alone).</summary>
    internal PerchFinder? Perches { get; set; }

    /// <inheritdoc />
    protected override Animal? Create(string kind, Vector3 position, bool spawnIn)
    {
        if (WildlifeSpecies.KindOf(kind) is not { } species || _types[(int)species] is not { } type) return null;
        var animal = WildlifeSpecies.Create(type, position, spawnIn);
        if (animal is FlyingAnimal flyer) flyer.PerchFinder = Perches;
        return animal;
    }

    /// <inheritdoc />
    protected override bool DropsLoot(Animal mob) => mob is not GiantScarab { IsSummoned: true };

    /// <summary>A giant scarab a sandworm called (<see cref="GiantScarab.IsSummoned"/>), digging itself out of the sand with
    /// its body center at <paramref name="position"/>: a forced spawn like <see cref="RealmMobManager{TMob}.Spawn"/>. Null
    /// for unregistered content or a full hard cap.</summary>
    public GiantScarab? SummonScarab(Vector3 position)
    {
        if (Caps.ForcedRoom <= 0 || _types[(int)WildlifeKind.GiantScarab] is not { } type) return null;
        var scarab = new GiantScarab(type, position) { IsSummoned = true };
        Track(scarab);
        return scarab;
    }

    /// <summary>A wasp coming out of its nest at <paramref name="at"/>: while the wildlife budget has room, or past it when
    /// the nest is angry (<paramref name="forced"/>). Null when none may.</summary>
    internal GiantWasp? LetOutWasp(Vector3 at, bool forced)
    {
        if (!forced && !Caps.AllowsWildlifeSpawn) return null;
        var wasp = SpawnNaturally(GiantWasp.EntityName, at) as GiantWasp;
        wasp?.ApplyRegionDanger(Random.Shared);
        return wasp;
    }

    private Vector2 _wind;
    private bool _stormy;

    /// <summary>The wind the animals feel from now on (<see cref="Animal.FeelWind"/>): the unit downwind
    /// <paramref name="direction"/> (x, z; zero for still air) and whether a storm blows. Authoritative side.</summary>
    public void SetWind(Vector2 direction, bool stormy)
    {
        _wind = direction;
        _stormy = stormy;
    }

    /// <summary>
    /// A block of earth was mined at <paramref name="cell"/> (the cell is air now): for <paramref name="roll"/>
    /// (uniform in [0, 1)) under <see cref="WildlifeConfig.EarthwormChance"/>, with solid ground under the hole and
    /// room in the hard cap, an earthworm turns up in it. Returns the worm, or null.
    /// </summary>
    public Animal? TurnUpWorm(ChunkManager chunks, Vector3 cell, float roll)
    {
        if (!Earthworm.TurnsUp(roll) || _types[(int)WildlifeKind.Earthworm] == null) return null;
        var (x, y, z) = cell.BlockCell();
        if (!BlockType.IsSolid(chunks.GetBlockGlobal(x, y - 1, z))) return null;
        return Spawn(Earthworm.EntityName, new Vector3(x + 0.5f, y + WildlifeConfig.EarthwormHeight * 0.5f, z + 0.5f));
    }

    /// <summary>Ticks every animal against <paramref name="targets"/>, then the herd spawner.
    /// <paramref name="night"/> is the lighting clock's <c>DayCycle.NightFactor</c> (0 full day .. 1 full night),
    /// which sends the animals to sleep.</summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, IReadOnlyList<IMobTarget> targets,
        BlockDebrisSystem? debris = null, float night = 0f)
    {
        if (chunks == null || targets == null) return;

        _night = night;

        SendThieves(drops);
        GroundBait.Update(Mobs, drops, PlaySound);
        PetFetching.Update(deltaTime, Mobs, drops, targets);
        CatchUp.Update(deltaTime, Mobs, targets, chunks);
        SquashUnderfoot(targets);
        TouchBarefoot(targets);
        UpdateMobs(deltaTime, chunks, drops, targets, debris, WildlifeConfig.DespawnRadiusBlocks);
        DropAcorns(drops);
        UpdateGlobs(deltaTime, chunks, targets);
        UpdateFirebolts(deltaTime, chunks, targets);
        _frost.Update(deltaTime, chunks, targets, Mobs, _types[(int)WildlifeKind.Yeti]?.DisplayName,
            _types[(int)WildlifeKind.FrostWisp]?.DisplayName);
        _trexes.Update(deltaTime, chunks, targets, _types[(int)WildlifeKind.TRex]?.DisplayName);
        RallyFlocks(targets);
        _raptors.Update(deltaTime, Mobs, targets);
        _roam.Update(deltaTime, Mobs);
        _herds.Update(deltaTime, Mobs, _bystanders ?? Mobs);
        TakeLoot(drops);
        Scavenging.Update(deltaTime, _bystanders ?? Mobs, Mobs, targets);
        UpdateSpawning(deltaTime, chunks, targets);
        _boosts.Update(deltaTime, chunks, targets);
        _critters.Update(deltaTime, chunks, targets, night);
    }

    /// <summary>The place a player was last judged in for the spawn boosts.</summary>
    public SpawnPlace BoostPlaceOf(IMobTarget target) => _boosts.PlaceOf(target);

    // A step squashes the tiny critters of the ground under it (WildlifeSpecies.IsSquashable, MobTargets.StepsOn)
    private void SquashUnderfoot(IReadOnlyList<IMobTarget> targets)
    {
        foreach (var mob in Mobs)
        {
            if (mob.IsDying || mob.IsDead || !mob.IsGrounded || !WildlifeSpecies.IsSquashable(mob.Kind)) continue;
            for (var t = 0; t < targets.Count; t++)
            {
                if (!MobTargets.StepsOn(targets[t], mob.Position, mob.BodyHalfHeight)) continue;
                mob.Slay();
                break;
            }
        }
    }

    // A skin that carries an effect (a dart frog's venom) puts it on whoever walks into it without boots
    private void TouchBarefoot(IReadOnlyList<IMobTarget> targets)
    {
        foreach (var mob in Mobs)
        {
            if (mob.IsDying || mob.TouchEffect is not { } effect) continue;
            for (var t = 0; t < targets.Count; t++)
            {
                var target = targets[t];
                if (target.IsImmune || target.FeetCovered) continue;
                if (MobTargets.BodyTouches(target.Eye, mob.Position, mob.BodyHalfExtent))
                    StatusEffects.Apply(target, effect, WildlifeConfig.DartFrogVenomScale);
            }
        }
    }

    // Each thief (IItemThief: a calm crow, a seagull) with nothing in its claws picks the nearest loose item within
    // its range; a prize another one took, or a player collected, is forgotten
    private void SendThieves(DropManager drops)
    {
        var loose = drops.Drops;
        if (loose.Count == 0) return;
        foreach (var mob in Mobs)
        {
            if (mob is not IItemThief thief) continue;
            if (thief.Prize is { } prize)
            {
                var stillThere = false;
                for (var i = 0; i < loose.Count && !stillThere; i++) stillThere = ReferenceEquals(loose[i], prize);
                if (stillThere && thief.HoldsToPrize) continue;
                thief.SetPrize(null);
            }

            if (!thief.WantsPrize) continue;
            ItemDrop? nearest = null;
            var nearestSquared = thief.ThiefRangeBlocks * thief.ThiefRangeBlocks;
            for (var i = 0; i < loose.Count; i++)
            {
                var drop = loose[i];
                if (drop.IsAttracted || !drop.IsGrounded) continue;
                var distance = Vector3.DistanceSquared(drop.Position, thief.Position);
                if (distance >= nearestSquared) continue;
                nearestSquared = distance;
                nearest = drop;
            }
            thief.SetPrize(nearest);
        }
    }

    // A crow that was hurt, or is already going after a player, calls its flock: every calm crow within earshot
    // (one that wandered into range later included) turns on the attacker as well
    private void RallyFlocks(IReadOnlyList<IMobTarget> targets)
    {
        var rangeSquared = WildlifeConfig.CrowFlockCallRangeBlocks * WildlifeConfig.CrowFlockCallRangeBlocks;
        foreach (var mob in Mobs)
        {
            if (mob is not Crow caller) continue;
            if (!caller.ConsumeRallyCall() && !caller.Heeds(targets)) continue;
            foreach (var other in Mobs)
            {
                if (other is Crow flockmate && !ReferenceEquals(flockmate, caller) &&
                    Vector3.DistanceSquared(flockmate.Position, caller.Position) <= rangeSquared)
                    flockmate.JoinFlock();
            }
        }
    }

    // A fright shook an acorn out of a squirrel: it lies where the squirrel was
    private void DropAcorns(DropManager drops)
    {
        foreach (var mob in Mobs)
        {
            if (mob is not Squirrel squirrel || !squirrel.TakeAcorn()) continue;
            var suspicious = Random.Shared.NextSingle() < WildlifeConfig.SquirrelSuspiciousShare;
            drops.SpawnAt(ContentRegistry.RequireItem(suspicious ? Squirrel.SuspiciousAcornItem : Squirrel.AcornItem).Id,
                squirrel.Position);
        }
    }

    // A thief that reached its prize flies off with one of it, leaving the rest of a pile
    private void TakeLoot(DropManager drops)
    {
        foreach (var mob in Mobs)
        {
            if (mob is not IItemThief { PrizeInReach: true } thief) continue;
            drops.TakeOne(thief.Prize!);
            thief.FinishErrand();
        }
    }

    // The venom spitters' globs in flight, and the puddles the ones that splatted on the ground left (where, the
    // seconds left, the seconds to the next pulse)
    private readonly MobMissiles _globs = new();
    private readonly List<(Vector3 Center, float Left, float Pulse)> _puddles = [];
    private ushort _globItem;

    /// <summary>The venom globs in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Globs => _globs.Flying;

    /// <summary>The venom puddles on the ground, for their looks.</summary>
    public IReadOnlyList<(Vector3 Center, float Left, float Pulse)> Puddles => _puddles;

    // The globs fly: a hit deals its damage and venom, a splat on the ground leaves a puddle; each puddle pulses venom
    // onto whoever stands in it until it dries
    private void UpdateGlobs(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _globs.Update(deltaTime, chunks, targets);
        foreach (var hit in _globs.Hits)
        {
            Hit(hit.Target, hit.Damage, HitKind.Projectile, hit.Position, 0f, 0f, null);
            StatusEffects.Apply(hit.Target, Centipede.VenomEffect, 1f);
        }
        foreach (var landing in _globs.Landings)
            _puddles.Add((landing, WildlifeConfig.SpitterPuddleSeconds, 0f));
        for (var i = _puddles.Count - 1; i >= 0; i--)
        {
            var (center, left, pulse) = _puddles[i];
            left -= deltaTime;
            pulse -= deltaTime;
            if (pulse <= 0f)
            {
                pulse += WildlifeConfig.SpitterPuddlePulseSeconds;
                for (var t = 0; t < targets.Count; t++)
                    if (!targets[t].IsImmune && MobTargets.InShockwave(center, targets[t].Eye,
                            WildlifeConfig.SpitterPuddleRadius, WildlifeConfig.SpitterPuddleHeight))
                        StatusEffects.Apply(targets[t], Centipede.VenomEffect, 0.5f);
            }
            if (left <= 0f) _puddles.RemoveAt(i);
            else _puddles[i] = (center, left, pulse);
        }
    }

    // The frost lands' mobs: the yeti's roar and its boulders
    private readonly FrostAttacks _frost;

    /// <summary>The yetis' boulders in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Boulders => _frost.Boulders;

    private readonly TRexAttacks _trexes;

    /// <summary>The stones a T-rex shook off a ceiling; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Rocks => _trexes.Rocks;

    /// <summary>A noise that carries <paramref name="radius"/> blocks went off at <paramref name="at"/>: every animal hears it
    /// (<see cref="Animal.Hear"/>).</summary>
    public void Hear(Vector3 at, float radius)
    {
        foreach (var mob in Mobs)
            if (!mob.IsDying) mob.Hear(at, radius);
    }

    /// <summary>The frost wisps' bolts in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> FrostBolts => _frost.Bolts;

    // The fire wisps' firebolts in flight
    private readonly MobMissiles _firebolts = new();
    private ushort _fireboltItem;

    /// <summary>The fire wisps' firebolts in flight; drawn and mirrored like every mob missile, their trail shed by
    /// the item's <c>flightTrail</c> (<c>ProjectileTrails</c>).</summary>
    public IReadOnlyList<ThrownProjectile> Firebolts => _firebolts.Flying;

    // A firebolt burns the first non-immune target it touches; one that meets a block or outlives its short flight
    // burns out
    private void UpdateFirebolts(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _firebolts.Update(deltaTime, chunks, targets);
        foreach (var hit in _firebolts.Hits)
        {
            Hit(hit.Target, hit.Damage, HitKind.Projectile, hit.Position, WildlifeConfig.WispBoltKnockbackSpeed, 0f,
                _types[(int)WildlifeKind.FireWisp]?.DisplayName);
            StatusEffects.Apply(hit.Target, FireSalamander.BurningEffect, WildlifeConfig.WispBoltBurnScale);
        }
    }

    // An attack (a gore, a swoop, a bite) lands on every non-immune target it still reaches at its clip's impact
    /// <inheritdoc />
    protected override void Attack(Animal mob, IReadOnlyList<IMobTarget> targets)
    {
        if (mob is CorpseBloom bloom) PoisonInCloud(bloom, targets);
        if (mob is VenomSpitter spitter && spitter.TryTakeSpit(out var mouth, out var aim))
        {
            if (_globItem == 0) _globItem = ContentRegistry.RequireItem("slimeball").Id;
            GoblinAim.TryLaunchVelocity(mouth, aim, WildlifeConfig.SpitterGlobSpeed, ThrownProjectile.Gravity, out var velocity);
            _globs.Launch(_globItem, mouth, velocity, spitter.DangerDamage(WildlifeConfig.SpitterGlobDamage));
        }
        if (mob is FireWisp wisp && wisp.TryTakeBolt(out var from, out var boltVelocity))
        {
            if (_fireboltItem == 0) _fireboltItem = ContentRegistry.RequireItem(FireWisp.BoltItemName).Id;
            _firebolts.Launch(_fireboltItem, from, boltVelocity, wisp.DangerDamage(WildlifeConfig.WispBoltDamage),
                WildlifeConfig.WispBoltGravityScale, WildlifeConfig.WispBoltLifeSeconds);
        }
        _frost.Take(mob, targets);
        _trexes.Take(mob, targets, FrameChunks, FrameDelta);
        if (mob is TRex rex) Trample?.Update(rex, FrameChunks, FrameDelta);
        if (mob.TakeVoice() is { } voice) PlaySound?.Invoke(voice, mob.Position);
        if (mob.IsRamming) Ram(mob, targets);
        if (!mob.TryTakeStrike()) return;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || !mob.StrikeReaches(target.Eye)) continue;
            if (!Hit(target, mob.DangerDamage(mob.StrikeDamage), HitKind.Melee, mob.Position, mob.StrikeKnockbackSpeed, mob.StrikeKnockbackLift,
                mob.LabelName)) continue;
            if (mob.StrikeEffect is { } effect) StatusEffects.Apply(target, effect, mob.StrikeEffectScale);
            RegionDanger.OnHit(mob, target);
        }
    }

    // A corpse bloom's cloud lingers after its burst: each pulse poisons every target still standing in it
    // and every mob too; a kind immune to poison (the bloom itself, a dragonfly) refuses it in its effect set
    private void PoisonInCloud(CorpseBloom bloom, IReadOnlyList<IMobTarget> targets)
    {
        if (!bloom.TakeCloudPulse()) return;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (!target.IsImmune && bloom.CloudReaches(target.Eye)) StatusEffects.Apply(target, CorpseBloom.PoisonEffect, 1f);
        }

        var bystanders = _bystanders ?? Mobs;
        for (var i = 0; i < bystanders.Count; i++)
        {
            var mob = bystanders[i];
            if (bloom.CloudHolds(mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f)))
                StatusEffects.Apply(mob, CorpseBloom.PoisonEffect);
        }
    }

    // A body thrown as a blow (a launched scorchback) hurts every player and every mob it touches, each once per
    // lunge and never one of its own kind, and knocks them away; a mob it kills is rolled by its own manager
    private void Ram(Animal ball, IReadOnlyList<IMobTarget> targets)
    {
        var (center, half) = ball.RamFront;
        // A tamed one rams for its rider: no player, and nobody's pet
        for (var t = 0; !ball.IsTamed && t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || !MobTargets.BodyTouches(target.Eye, center, half)) continue;
            if (!ball.TryClaimRamHit(target)) continue;
            SoundRamBreak(ball);
            Hit(target, ball.DangerDamage(ball.StrikeDamage), ball.RamKind, ball.Position, ball.StrikeKnockbackSpeed,
                ball.StrikeKnockbackLift, ball.LabelName);
        }

        var bystanders = _bystanders ?? Mobs;
        for (var i = 0; i < bystanders.Count; i++)
        {
            var other = bystanders[i];
            if (ReferenceEquals(other, ball) || other.IsDying || other.IsDead || other.IsAmbient) continue;
            if (ball.IsTamed ? other.IsKept : other.Type == ball.Type) continue;
            if (!other.OverlapsBox(center, half) || !ball.TryClaimRamHit(other)) continue;
            if (ball.IsTamed && RiderStrike != null)
            {
                RiderStrike(ball, other);
                continue;
            }
            SoundRamBreak(ball);
            other.TakeDamage(other.ScaleDamage(ball.StrikeDamage, ball.Position));
            other.Shove(other.Position - ball.Position, ball.StrikeKnockbackSpeed);
        }
    }

    // A body that breaks on the one it rams (a tumbleweed) is not struck, so MobStrikes never sounds its death: the
    // ram that spends it does, once, as its claim is the only one it gets
    private void SoundRamBreak(Animal ball)
    {
        if (ball.BreaksOnRam && ball.DeathSoundGroup is { } group) PlaySound?.Invoke(group, ball.Position);
    }

    /// <inheritdoc />
    protected override float ShoveSpeedOf(Animal mob) => mob.ShoveSpeed;

    // Each turn of the shared timer first may raise a fire wisp over lava near the next target in turn, then
    // searches the surface ring round it (never round one underground, who would not see the herd), rolls the animal
    // its column holds (never a critter: those are the critter spawner's) and places that one.
    private void UpdateSpawning(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        if (!TryTakeSpawnTurn(deltaTime, targets, WildlifeConfig.SpawnIntervalSeconds, out var target)) return;
        // Among the sky islands the turn is the sky's: the land far below is nobody's to see
        if (MobSpawner.InSkyBand(MathUtils.FloorToInt(target.Eye.Y - Camera.EyeHeight)))
        {
            _sky.TakeTurn(chunks, target);
            return;
        }

        // A wisp rises wherever lava lies open near the target, in a cave as on the surface
        if (Random.Shared.NextSingle() < WildlifeConfig.WispSpawnChance && TrySpawnWisp(chunks, target)) return;
        if (MobSpawner.TargetUnderground(chunks, target.Eye))
        {
            if (_dinosaurs.TryTakeTurn(chunks, target, targets)) return;
            if (InsectSpawns.TakeTurn(chunks, target, Mobs) is { } insect)
            {
                Place(chunks, insect.Kind, insect.X, insect.GroundY, insect.Z);
                return;
            }
            // Underground the turn is the giant scarabs' in the desert's caves, else the rats', when it is anybody's
            if (GiantScarabSpawns.TakesCaveTurn(Random.Shared.NextSingle()) && TrySpawnCaveScarab(chunks, target)) return;
            // No rats come to somebody in the dinosaurs' land, not even out of the caves beside it
            var (tx, ty, tz) = target.Eye.BlockCell();
            if (UnderJungleLand.Contains(tx, ty, tz)) return;
            if (Random.Shared.NextSingle() < WildlifeConfig.RatSpawnChance) TrySpawnRats(chunks, target);
            return;
        }
        if (Random.Shared.NextSingle() < WildlifeConfig.SeaSpawnChance && TrySpawnNearSea(chunks, target)) return;

        if (!MobSpawner.TryFindSurfaceSpawn(chunks, SpawnOrigin.Of(target), WildlifeConfig.SpawnMinRadiusBlocks,
                WildlifeConfig.SpawnMaxRadiusBlocks, WildlifeConfig.SpawnTries, out var x, out var groundY, out var z))
            return;

        if (PickLand(chunks, x, groundY, z, kind => !WildlifeSpecies.IsCritter(kind)) is not { } picked) return;
        // The scarabs that walk the sand at night are few, and hostile: they wait for the hostile caps like the rats
        if (picked == WildlifeKind.GiantScarab)
        {
            if (GiantScarabSpawns.SurfaceHasRoom(Mobs, new Vector3(x, groundY, z))) PlaceHostile(chunks, picked, x, groundY, z);
            return;
        }
        if (picked == WildlifeKind.Boar && TurnsDire(new Vector3(x + 0.5f, groundY + 1f, z + 0.5f), Random.Shared.NextSingle()))
            picked = WildlifeKind.DireBoar;
        Place(chunks, picked, x, groundY, z);

        // A species that keeps company (the parrot's pair) brings the rest of its group down beside it
        var (min, max) = WildlifeSpecies.GroupOf(picked);
        var company = Random.Shared.Next(min, max + 1) - 1;
        for (var i = 0; i < company; i++)
        {
            var nx = x + Random.Shared.Next(-WildlifeConfig.CompanySpreadBlocks, WildlifeConfig.CompanySpreadBlocks + 1);
            var nz = z + Random.Shared.Next(-WildlifeConfig.CompanySpreadBlocks, WildlifeConfig.CompanySpreadBlocks + 1);
            if (MobSpawner.TryScanFloor(chunks, nx, groundY + 3, nz, 6, out var floorY))
                Place(chunks, picked, nx, floorY, nz);
        }
    }

    /// <summary>Whether a natural boar spawn at <paramref name="at"/> is a dire boar instead: <paramref name="roll"/> (0..1)
    /// falls under the world's odds (<see cref="DireBoars"/>) and the miniboss rules allow one there. A refused one stays a
    /// plain boar, and the count stands.</summary>
    internal bool TurnsDire(Vector3 at, float roll) => TurnsInto(WildlifeKind.DireBoar, DireBoars, at, roll);

    /// <summary>Whether a natural dinosaur spawn at <paramref name="at"/> is a T-rex instead, on the same rules
    /// (<see cref="TRexes"/>).</summary>
    internal bool TurnsTRex(Vector3 at, float roll) => TurnsInto(WildlifeKind.TRex, TRexes, at, roll);

    private bool TurnsInto(WildlifeKind miniboss, MinibossOdds odds, Vector3 at, float roll) =>
        roll < odds.Chance && Runs(miniboss) && Caps.AllowsMiniboss(at);

    // The species among those allowed (and whose content runs) that the surface column's
    // biome, waterside, height, beach, bamboo and hour roll; a miniboss only where the miniboss rules allow one
    internal WildlifeKind? PickLand(ChunkManager chunks, int x, int groundY, int z, Func<WildlifeKind, bool> allowed)
    {
        var nearWater = MobSpawner.IsNearSurfaceWater(chunks, x, z, WildlifeConfig.NearWaterRadiusBlocks);
        var at = new Vector3(x + 0.5f, groundY + 1f, z + 0.5f);
        return WildlifeSpawnRules.Pick(MobSpawner.SurfaceBiomeAt(chunks, x, z), nearWater, Random.Shared.NextSingle(),
            kind => allowed(kind) && _types[(int)kind] is { } type && (!type.IsMiniboss || Caps.AllowsMiniboss(at)),
            WildlifeSpawnRules.IsHighland(groundY), _night, nearWater && MobSpawner.IsBeach(chunks, x, groundY, z),
            MobSpawner.IsBambooForest(chunks, x, z))?.Kind;
    }

    /// <inheritdoc />
    protected override bool IsOutOfHours(Animal mob) =>
        mob.HasStrayed
        || (mob is not Hummingbird { IsRestored: true } && !CritterHoursRule.Admits(WildlifeSpecies.HoursOf(mob.Kind), NightAt(mob.Position)));

    // The night factor where a mob is (CritterSpawnRules.NightIn): always night in the underground jungle
    private float NightAt(Vector3 at) =>
        UnderJungleLand.Contains((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), (int)MathF.Floor(at.Z)) ? 1f : _night;

    // Dark cave floors of every cave biome the rats live in, torch-safe like every hostile spawn
    private static readonly CaveSpawnSearch RatSearch = new(
        WildlifeConfig.RatSpawnMinRadiusBlocks, WildlifeConfig.RatSpawnMaxRadiusBlocks, WildlifeConfig.RatSpawnTries,
        WildlifeConfig.RatSpawnSearchHalfHeight, WildlifeConfig.RatSpawnScanDepth, WildlifeConfig.RatSpawnMaxSkyLight,
        MobConfig.MobSpawnBlockLightLimit, CaveSpawnRules.RatMask);

    // A turn of the desert's caves: one giant scarab on a dark floor there, while the hostile cap has room
    private bool TrySpawnCaveScarab(ChunkManager chunks, IMobTarget target)
    {
        if (_types[(int)WildlifeKind.GiantScarab] == null || !Caps.AllowsNaturalSpawn) return false;
        return GiantScarabSpawns.TryFindCaveFloor(chunks, target, out var x, out var groundY, out var z)
               && PlaceHostile(chunks, WildlifeKind.GiantScarab, x, groundY, z);
    }

    // Places a hostile kind the way every hostile ring spawn is placed: only while the natural cap and the crowd cap at
    // the spot have room
    private bool PlaceHostile(ChunkManager chunks, WildlifeKind kind, int x, int groundY, int z) =>
        Caps.AllowsNaturalSpawnAt(new Vector3(x + 0.5f, groundY + 1f, z + 0.5f)) && Place(chunks, kind, x, groundY, z) != null;

    // A turn of the caves: a pack of rats on a dark floor round a target standing underground, each while the hostile
    // caps have room for it (the pack stops growing once the spot is crowded). Deep enough, some packs are led by
    // a plague rat, or are one alone.
    private void TrySpawnRats(ChunkManager chunks, IMobTarget target)
    {
        if (_types[(int)WildlifeKind.CaveRat] == null || !Caps.AllowsNaturalSpawn) return;
        if (!MobSpawner.TryFindCaveSpawn(chunks, SpawnOrigin.Of(target), RatSearch, null, out var x, out var groundY,
                out var z, out _))
            return;

        var plague = _types[(int)WildlifeKind.PlagueRat] != null
                     && RatPack.LedByPlague(CaveDifficulty.TierAt(groundY + 1), Random.Shared.NextSingle());
        var pack = RatPack.SizeOf(plague, Random.Shared.NextSingle(), Random.Shared.NextSingle());
        for (var i = 0; i < pack; i++)
        {
            var kind = plague && i == 0 ? WildlifeKind.PlagueRat : WildlifeKind.CaveRat;
            if (i == 0)
            {
                PlaceHostile(chunks, kind, x, groundY, z);
                continue;
            }

            var spread = WildlifeConfig.RatPackSpreadBlocks;
            var nx = x + (int)MathF.Round((Random.Shared.NextSingle() * 2f - 1f) * spread);
            var nz = z + (int)MathF.Round((Random.Shared.NextSingle() * 2f - 1f) * spread);
            if (MobSpawner.TryScanFloor(chunks, nx, groundY + 3, nz, 6, out var floorY))
                PlaceHostile(chunks, kind, nx, floorY, nz);
        }
    }

    // A turn of the sea: when surface water lies near the target, a sea spawn in the ordinary ring
    private bool TrySpawnNearSea(ChunkManager chunks, IMobTarget target)
    {
        var (tx, _, tz) = target.Eye.BlockCell();
        return MobSpawner.IsNearSurfaceWater(chunks, tx, tz, WildlifeConfig.SeaSpawnNearBlocks)
               && TrySpawnSea(chunks, target, WildlifeConfig.SeaSpawnMinRadiusBlocks, WildlifeConfig.SeaSpawnMaxRadiusBlocks,
                   WildlifeConfig.SeaSpawnTries, Runs, boosted: false);
    }

    // One water column of the ring round the target and the species among those allowed that its depth and biome
    // give (a fish arrives with its school, Fish.SchoolSizeOf), each marked boosted when a boost placed it; false when
    // there was none to place, so the turn falls through to the land
    internal bool TrySpawnSea(ChunkManager chunks, IMobTarget target, float minRadius, float maxRadius, int tries,
        Func<WildlifeKind, bool> allowed, bool boosted)
    {
        if (!MobSpawner.TryFindWaterSpawn(chunks, SpawnOrigin.Of(target), minRadius, maxRadius, tries, out var x,
                out var bedY, out var waterTopY, out var z, out var biome))
            return false;

        var depth = waterTopY - bedY;
        if (WildlifeSpawnRules.PickSea(biome, depth, Random.Shared.NextSingle(), kind => allowed(kind) && Runs(kind))
            is not { } rule)
            return false;

        var first = PlaceInWater(chunks, rule.Kind, x + 0.5f, bedY, waterTopY, z + 0.5f);
        if (first == null) return false;
        first.IsBoosted = boosted;
        if (first is not Fish leader) return true;

        var (min, max) = Fish.SchoolSizeOf(rule.Kind);
        var school = Random.Shared.Next(min, max + 1);
        var spread = WildlifeConfig.SchoolSpreadBlocks;
        for (var i = 1; i < school; i++)
        {
            var mate = PlaceInWater(chunks, rule.Kind, x + 0.5f + MathUtils.Lerp(-spread, spread, Random.Shared.NextSingle()),
                bedY, waterTopY, z + 0.5f + MathUtils.Lerp(-spread, spread, Random.Shared.NextSingle()));
            if (mate == null) continue;
            mate.IsBoosted = boosted;
            (mate as Fish)?.Follow(leader);
        }
        return true;
    }

    // A turn of the lava: one lava column of the wisps' ring, and a fire wisp in the air over it, unless
    // enough of them already keep that pool; false when there was none to place, so the turn falls through to the land
    private bool TrySpawnWisp(ChunkManager chunks, IMobTarget target)
    {
        if (_types[(int)WildlifeKind.FireWisp] == null) return false;
        if (!MobSpawner.TryFindLavaSpawn(chunks, SpawnOrigin.Of(target), WildlifeConfig.WispSpawnMinRadiusBlocks,
                WildlifeConfig.WispSpawnMaxRadiusBlocks, WildlifeConfig.WispSpawnTries, WildlifeConfig.WispSpawnSearchHalfHeight,
                out var x, out var lavaTopY, out var z))
            return false;

        var center = new Vector3(x + 0.5f,
            lavaTopY + 1f + WildlifeConfig.WispSpawnLiftBlocks + WildlifeConfig.WispHeight * 0.5f, z + 0.5f);
        if (WispsNear(center) >= WildlifeConfig.WispMaxPerPool) return false;
        if (BoxSweep.IsColliding(center,
                new Vector3(WildlifeConfig.WispHalfExtent, WildlifeConfig.WispHeight * 0.5f, WildlifeConfig.WispHalfExtent), chunks))
            return false;

        var wisp = SpawnNaturally(FireWisp.EntityName, center);
        wisp?.ApplyRegionDanger(Random.Shared);
        return wisp != null;
    }

    // How many living fire wisps keep the lava around a spot
    private int WispsNear(Vector3 center)
    {
        var count = 0;
        var rangeSquared = WildlifeConfig.WispCrowdRadiusBlocks * WildlifeConfig.WispCrowdRadiusBlocks;
        foreach (var mob in Mobs)
            if (mob is FireWisp { IsDying: false } wisp && Vector3.DistanceSquared(wisp.Home, center) <= rangeSquared)
                count++;
        return count;
    }

    // One sea animal at a random height in the water of column (x, z) between its bed and its top water cell, kept
    // off the bed and under the surface; null when that cell is not water, the water there is shallower than its body
    // needs (a school mate's column on a shelf), its body overlaps a block or the hard cap is full
    private Animal? PlaceInWater(ChunkManager chunks, WildlifeKind kind, float x, int bedY, int waterTopY, float z)
    {
        var name = WildlifeSpecies.NameOf(kind);
        var height = WildlifeSpecies.HeightOf(name);
        var halfWidth = WildlifeSpecies.HalfExtentOf(name);
        var lowest = bedY + 1f + height * 0.5f + 0.2f;
        var highest = waterTopY + 0.5f - height * 0.5f;
        if (highest < lowest) return null;

        var center = new Vector3(x, MathUtils.Lerp(lowest, highest, Random.Shared.NextSingle()), z);
        var (cx, cy, cz) = center.BlockCell();
        if (!chunks.TryGetCell(cx, cy, cz, out var id, out _) || !BlockType.IsFluid(id)) return null;
        if (SwimDepth.WaterDepth(chunks, cx, cy, cz) < SwimDepth.Needed(height)) return null;
        if (BoxSweep.IsColliding(center, new Vector3(halfWidth, height * 0.5f, halfWidth), chunks)) return null;
        return SpawnNaturally(name, center);
    }

    /// <summary>The one way the ring spawners (the critters' and the boosts' included) add an animal: null where nature
    /// keeps out (<see cref="MobCaps.IsClosedToNature"/>) or the hard cap is full.</summary>
    internal Animal? SpawnNaturally(string name, Vector3 center) =>
        MobCaps.IsClosedToNature(center) ? null : Spawn(name, center);

    // One animal of the species over ground cell (x, y, z): standing on it, or for a flyer in the air a few
    // blocks above; none (null) when its body would overlap a block there (a wide body beside a trunk, a flyer under
    // a canopy), nature keeps out of the spot or the hard cap is full
    internal Animal? Place(ChunkManager chunks, WildlifeKind kind, int x, int y, int z)
    {
        var name = WildlifeSpecies.NameOf(kind);
        var height = WildlifeSpecies.HeightOf(name);
        var halfWidth = WildlifeSpecies.HalfExtentOf(name);
        var center = new Vector3(x + 0.5f, MobSpawner.StandingCenterY(y, height * 0.5f), z + 0.5f);
        if (WildlifeSpecies.Flies(kind))
            center.Y += MathUtils.Lerp(WildlifeConfig.AirSpawnLiftMinBlocks, WildlifeConfig.AirSpawnLiftMaxBlocks,
                Random.Shared.NextSingle());
        if (BoxSweep.IsColliding(center, new Vector3(halfWidth, height * 0.5f, halfWidth), chunks)) return null;
        // A natural spawn takes the danger of where it stands (the regional ladder)
        var animal = SpawnNaturally(name, center);
        animal?.ApplyRegionDanger(Random.Shared);
        return animal;
    }
}
