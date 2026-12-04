using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content;
using VoxelEngine.Data;
using VoxelEngine.Entities;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;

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

    // The goblin rig, posed per frame by each goblin's EntityAnimator. Null only when no 'goblin'
    // entity kind is registered, in which case the passes are no-ops.
    private RigMeshes? _goblin;
    // The realm (hell, sky and tower) mobs' rigs by kind; a kind whose content is not registered has none and is not drawn.
    private readonly Dictionary<EntityType, RigMeshes> _realmRigs = [];
    // The sandworm rig (one mesh per part: Body, Head, Jaw, Tail) drawn once per chain segment; null when the
    // entity is not registered. The part indices are looked up once from its sorted names.
    private RigMeshes? _sandworm;
    private int _wormBody;
    private int _wormHead;
    private int _wormJaw;
    private int _wormTail;
    private readonly List<(Matrix4x4 Model, int Mesh, Vector3 LightAt)> _wormParts = [];
    // The pass's mob draws, gathered and then drawn instanced, and the view-projection they are gathered through
    private readonly EntityInstanceBatch _batch = new();
    private Matrix4x4 _viewProj;
    // The Chunk.CubeFaces index of the -Z face, the side a rig faces
    private const int FrontFace = 0;
    // Armor shells over realm mob parts (a tower skeleton's outfit), built on first use per (kind, part, tint item)
    private readonly Dictionary<(EntityType Type, int Part, ushort Piece), Mesh> _armorShells = [];
    // The flint item: the stone a goblin holds while it still has ammo.
    private ushort _flintId;
    private ushort _torchId;

    // Live views of the slime mesh and the goblin rig, for the shadow and mirror passes.
    internal Mesh? SlimeMesh => _slimeMesh;
    internal RigMeshes? GoblinRig => _goblin;
    internal ushort FlintId => _flintId;

    private TextureUnits Units => _owner.Units;

    // The realm mob kinds a rig is built for, when their content is registered: the hostile ones and every wild animal
    private static readonly string[] RealmRigNames =
        [Hellbrute.EntityName, Cinderwitch.EntityName, Galeraptor.EntityName, Cloudgolem.EntityName, Skeleton.EntityName,
            Skeleton.WarriorEntityName, SkeletonKing.EntityName, Shardling.EntityName, Sporeling.EntityName,
            Magmaborn.EntityName, Spider.EntityName, Spider.BroodmotherEntityName, Spider.SpiderlingEntityName,
            Scorpion.EntityName,
            CinderKnight.EntityName, Ashcaller.EntityName, MagmaElemental.EntityName,
            .. WildlifeSpecies.Names];

    internal MobPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        if (EntityRegistry.TryGet("slime") is { } slimeType)
        {
            var slimeModel = EntityModel.Load(slimeType.ModelPath);
            _slimeMesh = slimeModel.BuildMesh(gl);
            _slimeTexture = TextureLoader.Upload(gl, slimeModel.TexturePixels,
                slimeModel.TextureWidth, slimeModel.TextureHeight, srgb: true);
        }
        // The parse happened once at content load (EntityType.Model); only GL work is left.
        if (EntityRegistry.TryGet("goblin") is { } goblinType)
            _goblin = RigMeshes.Build(gl, goblinType);
        foreach (var name in RealmRigNames)
            if (EntityRegistry.TryGet(name) is { } realmType)
                _realmRigs[realmType] = RigMeshes.Build(gl, realmType);
        if (EntityRegistry.TryGet(Sandworm.EntityName) is { } wormType)
        {
            _sandworm = RigMeshes.Build(gl, wormType);
            _wormBody = Array.IndexOf(_sandworm.PartNames, "Body");
            _wormHead = Array.IndexOf(_sandworm.PartNames, "Head");
            _wormJaw = Array.IndexOf(_sandworm.PartNames, "Jaw");
            _wormTail = Array.IndexOf(_sandworm.PartNames, "Tail");
            if (_wormBody < 0 || _wormHead < 0 || _wormJaw < 0 || _wormTail < 0)
                throw new InvalidOperationException(
                    $"Entity model '{wormType.ModelPath}' needs the groups Body, Head, Jaw and Tail (tools/generate-sandworm-model.py).");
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
        GatherSlimes(slimes, frustum);
        GatherGoblins(goblins, frustum);
        foreach (var mobs in realmKinds)
            GatherRealmMobs(mobs, frustum);
        GatherSandworms(worms, frustum);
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
        if (_goblin is not { } rig) return;
        foreach (var goblin in goblins)
        {
            var feet = goblin.Feet;
            var light = _owner.LightAt(goblin.Position);
            var effect = goblin.BodyEffect(feet);
            var look = LookOf(goblin);
            GatherRigParts(goblin, rig, frustum, light, effect, look);

            if (goblin.Ammo > 0 && _owner.ItemMeshes.TryGet(_flintId, out var stone, out var stoneTexture))
            {
                var held = Matrix4x4.CreateScale(Goblin.HeldStoneScale)
                           * goblin.Animation.HandAnchor(Goblin.HandPart, rig.Rig, feet, goblin.Facing) * effect;
                if (frustum.MayDraw(held, stone.BoundsMin, stone.BoundsMax))
                    Add(stone, stoneTexture, held, light, look);
            }

            // A lit torch rides the off hand, where the flint rides the right; the world's fire
            // gathering reads the same point (Goblin.TorchFlamePoint). It has always drawn on the goblin's skin.
            if (!goblin.TorchLit || _torchId == 0 || _owner.BlockCubes.Get(_torchId) is not { } torchCube) continue;
            var off = Matrix4x4.CreateScale(Goblin.HeldTorchScale)
                      * goblin.Animation.HandAnchor(Goblin.OffHandPart, rig.Rig, feet, goblin.Facing) * effect;
            if (frustum.MayDraw(off, torchCube.BoundsMin, torchCube.BoundsMax))
                Add(torchCube, rig.Texture, off, light, look);
        }
    }

    // One realm's live mobs (hell's, the sky's, the wildlife...) part by part, each kind with its own rig and skin,
    // posed by the mob's own animator and body effect
    private void GatherRealmMobs(IReadOnlyList<RiggedMob> mobs, in Frustum frustum)
    {
        if (mobs.Count == 0 || _realmRigs.Count == 0) return;
        foreach (var mob in mobs)
        {
            if (!_realmRigs.TryGetValue(mob.Type, out var rig)) continue;
            GatherRigParts(mob, rig, frustum, _owner.LightAt(mob.Position), mob.BodyEffect(mob.Feet), LookOf(mob));
        }
    }

    // The sandworms: every visible chain segment with its part of the model (the head with its jaw, a body ring, the
    // tail), each lit where it stands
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
        // A dying worm shrinks a little and sinks into the sand
        var shrink = 1f - 0.4f * worm.DeathProgress;
        var sink = worm.DeathProgress * worm.DeathProgress * 4f;
        for (var i = 0; i < worm.Chain.Count; i++)
        {
            if (!worm.IsVisible(i)) continue;
            var model = SandwormPose.Segment(worm.Chain, i, shrink, sink);
            var lightAt = worm.Chain[i] + new Vector3(0f, Sandworm.SegmentHalfExtent(i) + 0.5f, 0f);
            var mesh = SandwormChain.KindOf(i) switch
            {
                SandwormSegmentKind.Head => _wormHead,
                SandwormSegmentKind.Tail => _wormTail,
                _ => _wormBody,
            };
            _wormParts.Add((model, mesh, lightAt));
            if (i == 0) _wormParts.Add((SandwormPose.Jaw(model, worm.JawOpen), _wormJaw, lightAt));
        }
        return _wormParts;
    }

    /// <summary>The rig of a realm mob kind, or null when its content is not registered (the shadow
    /// pass's lookup).</summary>
    internal RigMeshes? RealmRigOf(EntityType type) => _realmRigs.GetValueOrDefault(type);

    // Every part of one rigged mob that may reach a pixel of the frustum, with its armor shells, then the items its
    // kind holds
    private void GatherRigParts(RiggedMob mob, RigMeshes rig, in Frustum frustum, EntityLightSample light,
        in Matrix4x4 effect, in EntityInstance look)
    {
        for (var i = 0; i < rig.Meshes.Length; i++)
        {
            var model = rig.PartMatrix(mob, i) * effect;
            var mesh = rig.Meshes[i];
            var piece = mob.ArmorPieceOn(rig.PartNames[i]);
            var shell = piece != 0 ? ArmorShell(mob.Type, rig, i, piece) : null;
            // A shell is the part grown a little, so it may reach a pixel the part does not
            if (!frustum.MayDraw(model, mesh.BoundsMin, mesh.BoundsMax)
                && (shell == null || !frustum.MayDraw(model, shell.BoundsMin, shell.BoundsMax)))
                continue;
            Add(mesh, rig.Texture, model, light, look);
            // The shell is tinted by the piece's item color over the white texture
            if (shell != null) Add(shell, _owner.Players.WhiteTexture, model, light, look);
        }
        GatherHeldItems(mob, rig, frustum, light, effect, look);
    }

    // The items the kind holds (its entity file's held and offhand: the skeleton warrior's dagger, the chieftain's
    // shield) at their hands, swinging with those limbs, each on its own sprite texture with the mob's look
    private void GatherHeldItems(RiggedMob mob, RigMeshes rig, in Frustum frustum, EntityLightSample light,
        in Matrix4x4 effect, in EntityInstance look)
    {
        foreach (var item in mob.Type.Held)
        {
            if (!_owner.ItemMeshes.TryGetShape(item.ItemId, out var mesh, out var texture)) continue;
            var model = item.Matrix(mob.Animation, rig.Rig, mob.Feet, mob.Facing) * effect;
            if (!frustum.MayDraw(model, mesh.BoundsMin, mesh.BoundsMax)) continue;
            Add(mesh, texture, model, light, look);
        }
    }

    // One draw into the batch: look's record with the draw's matrices and light filled in
    private void Add(Mesh mesh, uint texture, in Matrix4x4 model, EntityLightSample light, EntityInstance look)
    {
        look.Model = model;
        look.Mvp = model * _viewProj;
        look.LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, 1f);
        _batch.Add(mesh, texture, light.Glows, look);
    }

    // The armor shell of one part: the part's cuboids grown a little and tinted by the piece's item color over the white
    // texture (the player's own shells, PlayerPasses.DrawPart), built on first use; null when the rig lacks the part
    private Mesh? ArmorShell(EntityType type, RigMeshes rig, int part, ushort piece)
    {
        if (_armorShells.TryGetValue((type, part, piece), out var shell)) return shell;
        if (!rig.Rig.Parts.TryGetValue(rig.PartNames[part], out var rigPart)) return null;
        // A helmet leaves the front (-Z, the model's facing) open, so the skull's face shows through it
        shell = PlayerRig.BuildArmorMesh(_gl, rigPart, PlayerPasses.ArmorInflate, ArmorLook.ColorOf(piece),
            rig.PartNames[part] == "Head" ? FrontFace : -1);
        _armorShells[(type, part, piece)] = shell;
        return shell;
    }

    // One mob's look (its hit flash, its status tint and a champion's aura) as the record its draws start from
    private static EntityInstance LookOf(Mob mob) => new()
    {
        StatusTint = StatusTintOf(mob),
        ChampionAura = ChampionAuraOf(mob),
        Look = new Vector4(mob.HitFlash, 0f, 0f, 0f),
    };

    // The uStatusTint value of one mob: its first tinted active effect's linear color at the
    // configured mix weight, or zero (no tint) when none of its effects carries a tint.
    private static Vector4 StatusTintOf(Mob mob) =>
        mob.Effects.TryGetTint(out var tint) ? new Vector4(tint, StatusEffectConfig.MobTintStrength) : Vector4.Zero;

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
        _goblin?.Dispose();
        _goblin = null;
        _sandworm?.Dispose();
        _sandworm = null;
        foreach (var rig in _realmRigs.Values)
            rig.Dispose();
        _realmRigs.Clear();
        foreach (var shell in _armorShells.Values)
            shell.Dispose();
        _armorShells.Clear();
    }
}
