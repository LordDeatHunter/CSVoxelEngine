using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Entities;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.GardenMobs.Deaths;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Simulation.Garden;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The mob draws: the live slimes from the shared entity mesh, the goblins part by part with the
/// flint and the torch they hold, the realm (hell, sky, tower and cave) mobs part by part with the item their
/// entity file holds (<see cref="EntityType.Held"/>) and the sandworm's segments, for the entity pass and the water
/// mirror. Each pass gathers every visible part into an <see cref="EntityInstanceBatch"/> and draws it with one
/// instanced draw per part mesh and skin. Owns the slime mesh and skin and one <see cref="RigMeshes"/> per clip-animated kind,
/// built from their Blockbench projects at load; the world program and the item and block caches stay owned by
/// <see cref="RenderManager"/>. Render thread only.
/// </summary>
internal sealed class MobPasses : IDisposable
{
    private readonly GL _gl;
    private readonly RenderManager _owner;

    // The slime entity mesh and skin, built from its data-driven Blockbench project at load.
    // Null only when no 'slime' entity kind is registered, in which case the pass is a no-op.
    private Mesh? _slimeMesh;
    private uint _slimeTexture;

    // One rig per registered kind, including separate skins for goblins and their chieftains.
    private readonly Dictionary<EntityType, RigMeshes> _rigs = [];
    // The sandworm rig (one mesh per part: Body, Plate0..7, Head, Jaw, Petal0..5, Tail) drawn once per chain segment; null when the
    // entity is not registered. The part indices are looked up once from its sorted names.
    private RigMeshes? _sandworm;
    private int _wormBody;
    private int _wormHead;
    private int _wormMouth;
    private int _wormTail;
    // The mouth's petals: each one's mesh and its hinge in the head's space
    private readonly List<(int Mesh, Vector3 Pivot)> _wormPetals = [];
    // The plates of a body segment, each about its hinge in the segment's space
    private readonly List<(int Mesh, Vector3 Pivot)> _wormPlates = [];
    private readonly List<(Matrix4x4 Model, int Mesh, Vector3 LightAt)> _wormParts = [];
    private readonly List<(Mesh Mesh, Matrix4x4 Model, BodyDecay Decay)> _sprigs = [];
    // The pass's mob draws, gathered and then drawn instanced, and the view-projection they are gathered through
    private readonly EntityInstanceBatch _batch = new();
    private Matrix4x4 _viewProj;
    private readonly Dictionary<(EntityType Type, SkeletonArmor Material), ArmorMeshes?> _outfits = [];
    // The flint item: the stone a goblin holds while it still has ammo.
    private ushort _flintId;
    private ushort _torchId;

    // Live views of the slime mesh and flint ID, for the shadow and mirror passes.
    internal Mesh? SlimeMesh => _slimeMesh;
    internal ushort FlintId => _flintId;

    private TextureUnits Units => _owner.Units;

    private static readonly string[] RigNames =
        ["goblin", Goblin.ChieftainEntityName, Hellbrute.EntityName, Cinderwitch.EntityName, Galeraptor.EntityName,
            Cloudgolem.EntityName, Skeleton.EntityName,
            Skeleton.WarriorEntityName, SkeletonKing.EntityName, Shardling.EntityName, Sporeling.EntityName,
            Magmaborn.EntityName, Spider.EntityName, Spider.BroodmotherEntityName, Spider.SpiderlingEntityName,
            Scorpion.EntityName,
            CinderKnight.EntityName, Ashcaller.EntityName, MagmaElemental.EntityName, Mummy.EntityName, Pharaoh.EntityName,
            TrainingDummy.EntityName, OldBloom.EntityName, AntleredOne.EntityName, ForestEnt.EntityName,
            .. GardenMobManager.Names, .. WildlifeSpecies.Names];

    internal MobPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        if (EntityRegistry.TryGet("slime") is { } slimeType)
        {
            var slimeModel = EntityModel.FromData(slimeType.Model, slimeType.ModelPath);
            _slimeMesh = slimeModel.BuildMesh(gl);
            _slimeTexture = TextureLoader.Upload(gl, slimeModel.TexturePixels,
                slimeModel.TextureWidth, slimeModel.TextureHeight, srgb: true);
        }
        // The parse happened once at content load (EntityType.Model); only GL work is left.
        foreach (var name in RigNames)
            if (EntityRegistry.TryGet(name) is { } realmType)
                _rigs[realmType] = RigMeshes.Build(gl, realmType);
        if (EntityRegistry.TryGet(Sandworm.EntityName) is { } wormType)
        {
            _sandworm = RigMeshes.Build(gl, wormType);
            _wormBody = Array.IndexOf(_sandworm.PartNames, "Body");
            _wormHead = Array.IndexOf(_sandworm.PartNames, "Head");
            _wormMouth = Array.IndexOf(_sandworm.PartNames, "Jaw");
            _wormTail = Array.IndexOf(_sandworm.PartNames, "Tail");
            for (var i = 0; i < _sandworm.PartNames.Length; i++)
            {
                var name = _sandworm.PartNames[i];
                var hinged = name.StartsWith("Petal", StringComparison.Ordinal) ? _wormPetals
                    : name.StartsWith("Plate", StringComparison.Ordinal) ? _wormPlates : null;
                hinged?.Add((i, _sandworm.Rig.Parts[name].Pivot));
            }
            if (_wormBody < 0 || _wormHead < 0 || _wormMouth < 0 || _wormTail < 0 || _wormPetals.Count == 0 || _wormPlates.Count == 0)
                throw new InvalidOperationException(
                    $"Entity model '{wormType.ModelPath}' needs the groups Body, Plate0.., Head, Jaw, Petal0.. and Tail (tools/generate-sandworm-model.py).");
        }
        _flintId = ContentRegistry.RequireItem("flint").Id;
        _torchId = ContentRegistry.RequireBlock("torch").Id;
    }

    /// <summary>
    /// Draws every live mob of the entity pass: the slimes, the goblins, each realm kind in
    /// <paramref name="realmKinds"/> and the sandworms, gathered into one <see cref="EntityInstanceBatch"/> and
    /// drawn with one instanced draw per part mesh (and skin), each part posed, lit and looked (hit flash, status tint,
    /// champion aura) by its own record. Restores the world textures on unit 0 on the way out, so the passes that follow
    /// (the water and cloud passes) see them again.
    /// </summary>
    internal void RenderMobs(Camera camera, IReadOnlyList<Slime> slimes, IReadOnlyList<Goblin> goblins,
        IEnumerable<IReadOnlyList<RiggedMob>> realmKinds, IReadOnlyList<Sandworm> worms)
    {
        if (camera == null) return;
        _viewProj = camera.GetViewProjection();
        var frustum = new Frustum(_viewProj);
        using (TraceRecorder.Zone("mobs.gather"))
        {
            GatherSlimes(slimes, frustum);
            GatherGoblins(goblins, frustum);
            foreach (var mobs in realmKinds)
                GatherRealmMobs(mobs, frustum);
            GatherSandworms(worms, frustum);
        }

        using (TraceRecorder.Zone("mobs.draw"))
            DrawBatch(mirror: false);
    }

    /// <summary>The water mirror's mobs through <paramref name="viewProj"/>: the slimes, goblins and realm mobs it
    /// gathered (no sandworms), drawn like <see cref="RenderMobs"/>.</summary>
    internal void DrawMirrorMobs(IReadOnlyList<Slime> slimes, IReadOnlyList<Goblin> goblins,
        IReadOnlyList<RiggedMob> realmMobs, in Matrix4x4 viewProj)
    {
        _viewProj = viewProj;
        var frustum = new Frustum(viewProj);
        GatherSlimes(slimes, frustum);
        GatherGoblins(goblins, frustum);
        GatherRealmMobs(realmMobs, frustum);
        DrawBatch(mirror: true);
    }

    // The gathered draws, one instanced draw per (mesh, skin, self-lit) group, through the world program with the
    // entity textures bound; the batch is empty again after
    private void DrawBatch(bool mirror)
    {
        if (_batch.GroupCount == 0) return;
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror);
        _owner.SetInstanced(true);
        for (var i = 0; i < _batch.GroupCount; i++)
        {
            var (texture, glows) = _batch.StateOf(i);
            Units.BindUnit(0, TextureTarget.Texture2DArray, texture);
            _owner.SetDrawEmissive(glows);
            _batch.DrawGroup(i, _owner.EntityInstances);
        }
        _owner.SetInstanced(false);
        _batch.Clear();
        _owner.BindEntityTextures(mirror);
    }

    // The live slimes from the shared entity mesh, each squashed/stretched and yawed by its own state and on its skin
    private void GatherSlimes(IReadOnlyList<Slime> slimes, in Frustum frustum)
    {
        if (_slimeMesh == null) return;
        foreach (var slime in slimes)
        {
            var model = SlimeTransform(slime);
            if (!frustum.MayDraw(model, _slimeMesh.BoundsMin, _slimeMesh.BoundsMax)) continue;
            Add(_slimeMesh, _slimeTexture, model, _owner.LightAt(slime.Position), LookOf(slime));
        }
    }

    // The model's base sits on y = 0 while Position is the body center, so the feet offset lifts
    // it onto the ground; scaling about the origin then squashes it from its base, not its middle.
    // The size scale rides the same scale, so a large slime grows from its feet like its body box.
    internal static Matrix4x4 SlimeTransform(Slime slime) =>
        Matrix4x4.CreateScale(slime.HorizontalScale * slime.DrawScale, slime.VerticalScale * slime.DrawScale,
            slime.HorizontalScale * slime.DrawScale)
        * Matrix4x4.CreateRotationY(slime.Facing)
        * Matrix4x4.CreateTranslation(
            slime.Position.X, slime.Position.Y - slime.BodyHalfHeight, slime.Position.Z);

    // The live goblins part by part, each part posed by the goblin's own EntityAnimator down the rig's parent chain,
    // plus the flint held in the right hand while it still has stones to throw and a lit torch in the off hand
    private void GatherGoblins(IReadOnlyList<Goblin> goblins, in Frustum frustum)
    {
        foreach (var goblin in goblins)
        {
            if (RigOf(goblin.Type) is not { } rig) continue;
            if (!InView(goblin, rig, frustum)) continue;
            var parts = goblin.PoseFor(rig.Skeleton, Frame);
            var light = _owner.LightAt(goblin.Position);
            var effect = goblin.BodyEffect(goblin.Feet);
            var look = LookOf(goblin);
            GatherRigParts(goblin, rig, parts, frustum, light, effect, look);

            if (goblin.Ammo > 0 && _owner.ItemMeshes.TryGet(_flintId, out var stone, out var stoneTexture))
            {
                var held = HeldStone(rig, parts) * effect;
                if (frustum.MayDraw(held, stone.BoundsMin, stone.BoundsMax))
                    Add(stone, stoneTexture, held, light, look);
            }

            // A lit torch rides the off hand, where the flint rides the right; the world's fire
            // gathering reads the same point (Goblin.TorchFlamePoint). It has always drawn on the goblin's skin.
            if (!goblin.TorchLit || _torchId == 0 || _owner.BlockCubes.Get(_torchId) is not { } torchCube) continue;
            var off = Matrix4x4.CreateScale(Goblin.HeldTorchScale)
                      * rig.Skeleton.HandAnchor(Goblin.OffHandPart, parts) * effect;
            if (frustum.MayDraw(off, torchCube.BoundsMin, torchCube.BoundsMax))
                Add(torchCube, rig.Texture, off, light, look);
        }
    }

    // One realm's live mobs (hell's, the sky's, the wildlife...) part by part, each kind with its own rig and skin,
    // posed by the mob's own animator and body effect
    private void GatherRealmMobs(IReadOnlyList<RiggedMob> mobs, in Frustum frustum)
    {
        if (mobs.Count == 0 || _rigs.Count == 0) return;
        foreach (var mob in mobs)
        {
            if (RigOf(mob.Type) is not { } rig) continue;
            if (mob is AntleredOne { Afterlife: { } after }) GatherAfterlife(mob, after, rig, frustum);
            if (!InView(mob, rig, frustum)) continue;
            var effect = RigMeshes.Detached(mob, _owner.LightSource) ? Matrix4x4.Identity : mob.BodyEffect(mob.Feet);
            GatherRigParts(mob, rig, mob.PoseFor(rig.Skeleton, Frame), frustum, _owner.LightAt(mob.Position), effect,
                LookOf(mob));
        }
    }

    // What comes out of a dead Antlered One: the plants on its body, and its spirit, the stag's own rig once more in flakes
    // of light
    private void GatherAfterlife(RiggedMob stag, StagAfterlife after, RigMeshes rig, in Frustum frustum)
    {
        foreach (var (mesh, model, decay) in SprigsOn(stag, after))
        {
            if (!frustum.MayDraw(model, mesh.BoundsMin, mesh.BoundsMax)) continue;
            var plant = new EntityInstance();
            plant.Rot(decay, mesh);
            Add(mesh, _owner.AtlasTexture, model, _owner.LightAt(stag.Position), plant);
        }

        if (!after.SpiritShows) return;
        var spirit = after.SpiritDecay;
        var parts = after.PoseSpirit(rig.Skeleton);
        for (var i = 0; i < rig.Meshes.Length; i++)
        {
            var mesh = rig.Meshes[i];
            if (!GardenProps.IsOfTheBody(rig.PartNames[i]) || !frustum.MayDraw(parts[i], mesh.BoundsMin, mesh.BoundsMax)) continue;
            var look = new EntityInstance
            {
                StatusTint = new Vector4(GardenDeathConfig.SpiritLinear, GardenDeathConfig.SpiritTint),
                ChampionAura = new Vector4(GardenDeathConfig.SpiritLinear, GardenDeathConfig.SpiritAura * after.Presence),
            };
            look.Rot(spirit, mesh);
            Add(mesh, rig.Texture, parts[i], EntityLightSample.Default, look);
        }
    }

    /// <summary>The plants grown so far on a dead Antlered One, for the entity and shadow passes: each one's mesh, on the
    /// atlas, where it stands and how far it has come apart. The list is reused by the next call.</summary>
    internal List<(Mesh Mesh, Matrix4x4 Model, BodyDecay Decay)> SprigsOn(RiggedMob stag, StagAfterlife after)
    {
        _sprigs.Clear();
        var decay = StagDecay.Gone(stag.DeathAge, stag.Feet.Y);
        foreach (var sprig in after.Sprigs)
        {
            var size = sprig.SizeAt(stag.DeathAge);
            if (size <= 0.01f || _owner.BlockCubes.Get(sprig.BlockId) is not { } mesh) continue;
            // A block's mesh is centered on its cell; its foot goes a little into the moss
            _sprigs.Add((mesh, Matrix4x4.CreateTranslation(0f, -mesh.BoundsMin.Y - 0.06f, 0f) * Matrix4x4.CreateScale(size)
                               * Matrix4x4.CreateRotationY(sprig.Turn) * Matrix4x4.CreateTranslation(sprig.Root), decay));
        }
        return _sprigs;
    }

    // The sandworms: every visible chain segment with its part of the model (the head with its petals and inner tooth ring, a body ring
    // with its plates, the tail), each lit where it stands
    private void GatherSandworms(IReadOnlyList<Sandworm> worms, in Frustum frustum)
    {
        if (_sandworm == null) return;
        foreach (var worm in worms)
        {
            var look = LookOf(worm);
            foreach (var (model, mesh, lightAt) in GatherSandwormParts(worm))
            {
                var part = _sandworm.Meshes[mesh];
                if (!frustum.MayDraw(model, part.BoundsMin, part.BoundsMax)) continue;
                Add(part, _sandworm.Texture, model, _owner.LightAt(lightAt), look);
            }
        }
    }

    /// <summary>The sandworm rig (the shadow pass's lookup), or null when its content is not registered.</summary>
    internal RigMeshes? SandwormRig => _sandworm;

    /// <summary>The parts of <paramref name="worm"/> to draw this frame: the model matrix, the mesh index into
    /// <see cref="SandwormRig"/> and where to sample its light. The list is reused by the next call.</summary>
    internal List<(Matrix4x4 Model, int Mesh, Vector3 LightAt)> GatherSandwormParts(Sandworm worm)
    {
        _wormParts.Clear();
        for (var i = 0; i < worm.Chain.Count; i++)
        {
            if (!worm.IsVisible(i)) continue;
            // The waves that run down it; a dying one falls in on itself and into the sand, from the tail on
            var girth = worm.Pulse.Girth(i, worm.StruckSegment, worm.SinceStruck);
            var fallen = worm.IsDying ? SandwormPulse.Collapse(i, worm.DeathProgress) : 0f;
            var model = SandwormPose.Segment(worm.Chain, i, SandwormPulse.Slump(fallen) * new Vector3(girth, girth, 1f),
                fallen * SandwormConfig.CollapseSinkBlocks, worm.Facing);
            var lightAt = worm.Chain[i] + new Vector3(0f, Sandworm.SegmentHalfExtent(i) + 0.5f, 0f);
            var mesh = SandwormChain.KindOf(i) switch
            {
                SandwormSegmentKind.Head => _wormHead,
                SandwormSegmentKind.Tail => _wormTail,
                _ => _wormBody,
            };
            _wormParts.Add((model, mesh, lightAt));
            if (mesh == _wormBody)
                foreach (var (plate, pivot) in _wormPlates)
                    _wormParts.Add((SandwormPose.Plate(model, pivot, worm.Pulse.Plates), plate, lightAt));
            if (i > 0) continue;
            _wormParts.Add((SandwormPose.Mouth(model, worm.Pulse.Mouth), _wormMouth, lightAt));
            foreach (var (petal, pivot) in _wormPetals)
                _wormParts.Add((SandwormPose.Petal(model, pivot, worm.Pulse.Petals), petal, lightAt));
        }
        return _wormParts;
    }

    /// <summary>The rig of a mob kind, or null when its content is not registered (the shadow
    /// pass's lookup).</summary>
    internal RigMeshes? RigOf(EntityType type) => _rigs.GetValueOrDefault(type);

    /// <summary>The number of the frame being drawn, which a mob's pose is kept for
    /// (<see cref="RiggedMob.PoseFor"/>).</summary>
    internal long Frame { get; private set; }

    /// <summary>A new frame: every mob is posed afresh. Once a frame, before any pass draws a mob.</summary>
    internal void BeginFrame() => Frame++;

    // Whether anything of the mob may reach a pixel of the frustum, before it is posed. A mob falling apart always may:
    // its pieces leave the box, and each is tested on its own
    private bool InView(RiggedMob mob, RigMeshes rig, in Frustum frustum)
    {
        if (RigMeshes.Detached(mob, _owner.LightSource)) return true;
        DrawBox(mob, rig, out var min, out var max);
        return frustum.MayDrawBox(min, max);
    }

    /// <summary>A box holding everything a pass draws of the mob, whatever its pose, until it falls apart
    /// (<see cref="RigMeshes.Detached"/>).</summary>
    internal void DrawBox(RiggedMob mob, RigMeshes rig, out Vector3 min, out Vector3 max)
    {
        var radius = new Vector3(mob.DrawRadius(ReachOf(mob.Type, rig)) + Frustum.DrawSlackBlocks);
        min = mob.Position - radius;
        max = mob.Position + radius;
    }

    // The kind's reach with its armor and all it can hold; kept once every held mesh it needs is there
    private float ReachOf(EntityType type, RigMeshes rig) => float.IsNaN(rig.Reach) ? MeasureReach(type, rig) : rig.Reach;

    // Apart from ReachOf because its closure is allocated on entry, for every mob a pass looks at
    private float MeasureReach(EntityType type, RigMeshes rig)
    {
        var held = new float[rig.PartNames.Length];
        var complete = true;
        void Hold(string part, Mesh? mesh, Matrix4x4 transform)
        {
            if (mesh == null)
            {
                complete = false;
                return;
            }

            if (rig.Skeleton.IndexOf(part) is not (>= 0 and var i)) return;
            // From the part's pivot to the bottom of its hand, then the mesh as it is held there
            Frustum.WorldBox(transform, mesh.BoundsMin, mesh.BoundsMax, out var min, out var max);
            held[i] = MathF.Max(held[i], -RigSkeleton.HandDepth(rig.Rig.Parts[part])
                                         + Vector3.Max(Vector3.Abs(min), Vector3.Abs(max)).Length());
        }

        foreach (var item in type.Held)
            Hold(item.Part, _owner.ItemMeshes.TryGetShape(item.ItemId, out var mesh, out _) ? mesh : null, item.Transform);
        if (type.Name is "goblin" or Goblin.ChieftainEntityName)
        {
            Hold(Goblin.HandPart, _owner.ItemMeshes.TryGet(_flintId, out var stone, out _) ? stone : null,
                Matrix4x4.CreateScale(Goblin.HeldStoneScale));
            Hold(Goblin.OffHandPart, _owner.BlockCubes.Get(_torchId), Matrix4x4.CreateScale(Goblin.HeldTorchScale));
        }

        for (var i = 0; i < held.Length; i++)
            held[i] = MathF.Max(held[i], Vector3.Max(Vector3.Abs(rig.Meshes[i].BoundsMin),
                Vector3.Abs(rig.Meshes[i].BoundsMax)).Length());
        // Reach is shared by all spawns of the kind, including mixed outfits.
        if (type.Name is Skeleton.EntityName or Skeleton.WarriorEntityName)
            foreach (var material in Enum.GetValues<SkeletonArmor>())
            {
                if (material == SkeletonArmor.None || Outfit(type, material) is not { } outfit) continue;
                foreach (var (part, mesh) in outfit.Parts)
                {
                    var index = rig.Skeleton.IndexOf(part);
                    if (index >= 0)
                        held[index] = MathF.Max(held[index], Vector3.Max(Vector3.Abs(mesh.BoundsMin),
                            Vector3.Abs(mesh.BoundsMax)).Length());
                }
            }
        var reach = rig.Skeleton.Reach(type.Model.Animations, i => held[i]);
        if (complete) rig.Reach = reach;
        return reach;
    }

    /// <summary>The flint in a posed goblin's hand, before its body effect.</summary>
    internal static Matrix4x4 HeldStone(RigMeshes rig, ReadOnlySpan<Matrix4x4> parts) =>
        Matrix4x4.CreateScale(Goblin.HeldStoneScale) * rig.Skeleton.HandAnchor(Goblin.HandPart, parts);

    // Every part of one rigged mob that may reach a pixel of the frustum, with its armor, then the items its
    // kind holds
    private void GatherRigParts(RiggedMob mob, RigMeshes rig, ReadOnlySpan<Matrix4x4> parts, in Frustum frustum,
        EntityLightSample light, in Matrix4x4 effect, in EntityInstance look)
    {
        var foliage = mob.Type.Foliage;
        var leaves = foliage == null ? look : InLocalFoliage(mob, foliage, look);
        for (var i = 0; i < rig.Meshes.Length; i++)
        {
            if (!mob.ShowsPart(rig.PartNames[i])) continue;
            var model = rig.PartMatrix(mob, parts, i, _owner.LightSource) * effect;
            var mesh = rig.Meshes[i];
            var decay = mob.DecayOf(rig.PartNames[i]);
            if (ArmorOn(mob, rig.PartNames[i]) is { } armor && frustum.MayDraw(model, armor.Mesh.BoundsMin, armor.Mesh.BoundsMax))
                Add(armor.Mesh, armor.Texture, model, light, Decayed(look, decay, armor.Mesh));
            if (frustum.MayDraw(model, mesh.BoundsMin, mesh.BoundsMax))
                Add(mesh, rig.SkinOf(mob), model, light,
                    Decayed(foliage?.Parts.Contains(rig.PartNames[i]) == true ? leaves : look, decay, mesh));
        }
        GatherHeldItems(mob, rig, parts, frustum, light, effect, look);
    }

    // The mob's look on its leaves, which take the foliage tint of the column it stands in (as painted until a client
    // has that column)
    private EntityInstance InLocalFoliage(RiggedMob mob, FoliagePaint foliage, EntityInstance look)
    {
        var (x, _, z) = mob.Position.BlockCell();
        if (_owner.LightSource is not { } chunks
            || !BiomeTint.TryCellTint(chunks.ColumnSource, BiomeTintPalette.Foliage, x, z, out var tint)) return look;
        var shift = foliage.FactorFor(tint) - Vector3.One;
        look.Paint = new Vector4(shift, 0f);
        return look;
    }

    // The items the kind holds (its entity file's held and offhand: the skeleton warrior's dagger, the chieftain's
    // shield) at their hands, swinging with those limbs, each on its own sprite texture with the mob's look
    private void GatherHeldItems(RiggedMob mob, RigMeshes rig, ReadOnlySpan<Matrix4x4> parts, in Frustum frustum,
        EntityLightSample light, in Matrix4x4 effect, in EntityInstance look)
    {
        foreach (var item in mob.Type.Held)
        {
            if (!_owner.ItemMeshes.TryGetShape(item.ItemId, out var mesh, out var texture)) continue;
            var model = rig.HeldMatrix(mob, item, parts, mesh, _owner.LightSource) * effect;
            if (!frustum.MayDraw(model, mesh.BoundsMin, mesh.BoundsMax)) continue;
            Add(mesh, texture, model, light, Decayed(look, mob.DecayOf(item.Part), mesh));
        }
    }

    // The look of a part that has decayed; a whole one keeps its record as it is
    private static EntityInstance Decayed(EntityInstance look, in BodyDecay decay, Mesh mesh)
    {
        if (decay != default) look.Rot(decay, mesh);
        return look;
    }

    // One draw into the batch: look's record with the draw's matrices and light filled in
    private void Add(Mesh mesh, uint texture, in Matrix4x4 model, EntityLightSample light, EntityInstance look)
    {
        look.Model = model;
        look.Mvp = model * _viewProj;
        look.LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, 1f);
        _batch.Add(mesh, texture, light.Glows, look);
    }

    /// <summary>The same fitted piece follows the bone in the color, reflection and shadow passes.</summary>
    internal (Mesh Mesh, uint Texture)? ArmorOn(RiggedMob mob, string part)
    {
        if (mob is not Skeleton skeleton) return null;
        var material = skeleton.Outfit.At(SkeletonOutfit.SlotOf(part));
        if (material == SkeletonArmor.None || Outfit(mob.Type, material) is not { } outfit) return null;
        return (outfit.Parts[part], outfit.Texture);
    }

    private ArmorMeshes? Outfit(EntityType type, SkeletonArmor material)
    {
        if (!_outfits.TryGetValue((type, material), out var model))
            _outfits[(type, material)] = model = ArmorMeshes.Load(_gl, ArmorModels.OutfitPath(type.Name, material),
                ArmorModels.OutfitParts);
        return model;
    }

    // One mob's look (its hit flash, its status tint and a champion's aura) as the record its draws start from
    private static EntityInstance LookOf(Mob mob) => new()
    {
        StatusTint = StatusTintOf(mob),
        ChampionAura = ChampionAuraOf(mob),
        Look = new Vector4(mob.HitFlash, 0f, 0f, 0f),
    };

    // The uStatusTint value of one mob: its own body tint when it shows one (Mob.BodyTint), else its first tinted
    // active effect's linear color at the configured mix weight, or zero (no tint) when none of its effects carries a tint.
    private static Vector4 StatusTintOf(Mob mob)
    {
        var body = mob.BodyTint;
        if (body.W > 0f) return body;
        return mob.Effects.TintLook();
    }

    // The uChampionAura value of one mob: zero for an ordinary mob; a champion glows in its trait's color (iron for
    // armored, pale for swift, green for venomous, a charred red for fireproof, orange for searing, ice blue for
    // chilling), or gold with none
    private static Vector4 ChampionAuraOf(Mob mob)
    {
        if (!mob.IsChampion) return Vector4.Zero;
        var color = mob.Trait switch
        {
            ChampionTrait.Armored => StatusEffectConfig.ChampionArmoredTint,
            ChampionTrait.Swift => StatusEffectConfig.ChampionSwiftTint,
            ChampionTrait.Venomous => StatusEffectConfig.ChampionVenomousTint,
            ChampionTrait.Fireproof => StatusEffectConfig.ChampionFireproofTint,
            ChampionTrait.Searing => StatusEffectConfig.ChampionSearingTint,
            ChampionTrait.Chilling => StatusEffectConfig.ChampionChillingTint,
            _ => StatusEffectConfig.ChampionPlainTint,
        };
        return new Vector4(color, StatusEffectConfig.ChampionAuraStrength);
    }

    /// <summary>Frees the slime mesh and skin, then every rig's part meshes and skin.</summary>
    public void Dispose()
    {
        _slimeMesh?.Dispose();
        if (_slimeTexture != 0)
            _gl.DeleteTexture(_slimeTexture);
        _sandworm?.Dispose();
        _sandworm = null;
        foreach (var rig in _rigs.Values)
            rig.Dispose();
        _rigs.Clear();
        foreach (var outfit in _outfits.Values) outfit?.Dispose();
        _outfits.Clear();
    }
}
