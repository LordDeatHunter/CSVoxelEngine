using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;
using VoxelEngine.Content;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Networking.Client;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI;
using VoxelEngine.Whips;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The player draws: the local player's body (first person, shoulder-surf and the glide
/// between them, or the whole body for the water mirror), the item in its right hand and every
/// remote player. Owns the player rig, built from its Blockbench project at load, and the
/// characters drawn with it; the world program and the item and block caches
/// stay owned by <see cref="RenderManager"/>. Render thread only.
/// </summary>
internal sealed class PlayerPasses : IDisposable
{
    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly int _locAlphaCutoff;

    private uint _whiteTex;

    // Rods of a bow string, a fishing line or a hook: one unit cube per color, stretched per segment (BowString.Segment)
    private readonly Dictionary<Rgba, Mesh> _stringRods = new();

    // The cast lure's bobber model and skin, loaded on the first lure drawn
    private const string BobberModelPath = "assets/models/item/fishing_bobber.bbmodel";
    private Mesh? _bobberMesh;
    private uint _bobberTexture;

    private readonly Dictionary<ushort, ArmorMeshes?> _armor = [];

    /// <summary>The armor the local player wears, set once a frame by the world renderer; the mirror pass reads it too.</summary>
    internal ArmorLook LocalArmor { get; set; } = ArmorLook.None;

    /// <summary>What a player's held fishing rod shows (where its line ends, its bait), by player id and the bait on the
    /// held rod's hook, set by the world renderer; the local player's own is <see cref="LocalAnglerId"/>'s.</summary>
    internal Func<int, ushort, AnglerLook>? AnglerOf { get; set; }

    /// <summary>The local player's id among the anglers (0 in singleplayer, the session's own id when connected).</summary>
    internal int LocalAnglerId { get; set; }

    /// <summary>The bait on the local player's held rod, set once a frame by the world renderer.</summary>
    internal ushort LocalBait { get; set; }

    /// <summary>The molten metal in the local player's held crucible and how full of it the crucible is (0..1), set
    /// once a frame by the world renderer (a remote's comes on its broadcast).</summary>
    internal (byte Material, float Fill01) LocalCrucible { get; set; }

    /// <summary>As <see cref="LocalCrucible"/> for the vessel in the local player's offhand, which a tap fills.</summary>
    internal (byte Material, float Fill01) LocalOffhandCrucible { get; set; }

    /// <summary>The casts the world (or a client's mirror) holds, set by the world renderer: a pour's stream takes the
    /// metal of the mold it runs into.</summary>
    internal CastingManager? Casting { get; set; }

    // The hook's rods: a dull iron
    private static readonly Rgba HookColor = new(96, 100, 108);

    /// <summary>Blockbench project behind the player's body.</summary>
    internal const string PlayerModelPath = "assets/models/player/player.bbmodel";

    /// <summary>The player's body.</summary>
    internal PlayerRig PlayerRig { get; }

    /// <summary>The characters being drawn, one per player.</summary>
    internal PlayerFigures Figures { get; }

    /// <summary>The local player's character.</summary>
    internal PlayerFigure LocalFigure => Figures.Of(PlayerFigures.Local, GameSettings.Look, LocalArmor.Eyewear);

    private TextureUnits Units => _owner.Units;

    /// <summary>What happens on the pages of every held Codex Arcana.</summary>
    internal BookPagePass BookPages { get; }

    /// <summary>Every grappling hook that is out, with its rope.</summary>
    internal GrapplePass Grapples { get; }

    /// <summary>Every glider held open.</summary>
    internal GliderPass Gliders { get; }

    /// <summary>The lash of every whip in hand.</summary>
    internal WhipPass Whips { get; }

    /// <summary>The local player's lash, for its shadow, or null with no whip in hand.</summary>
    internal WhipLash? LocalLash { get; set; }

    // What the hooks, their ropes, the gliders and the lashes are drawn with
    private readonly ModelMeshes _gearModels;

    internal PlayerPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _locAlphaCutoff = owner.WorldShader.GetUniformLocation("uAlphaCutoff");
        BookPages = new BookPagePass(gl, owner);
        _gearModels = new ModelMeshes(gl, owner);
        Grapples = new GrapplePass(_gearModels, owner);
        Gliders = new GliderPass(_gearModels, owner);
        Whips = new WhipPass(_gearModels, owner);
        PlayerRig = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerModelPath));
        Figures = new PlayerFigures(gl, PlayerRig)
        {
            GlStateChanged = () =>
            {
                Units.InvalidateTextureUnits();
                owner.ForgetEmissiveMask();
            },
        };
        _whiteTex = TextureLoader.Upload(gl, [255, 255, 255, 255], 1, 1, srgb: true);
    }

    // Whether the world program blends all of a character's texels but the holes (a lens), or cuts out as everywhere else
    private void BlendCharacters(bool on) =>
        _owner.WorldShader.SetUniform(_locAlphaCutoff, on ? PlayerFigure.HoleAlpha : LightingConfig.AlphaCutoff);

    /// <summary>Draws <paramref name="part"/> of a character: the body, its hair and clothes, the armor over them and last the
    /// eyewear, which may be see-through, all with the part's current matrix. The figure's skin must be bound, and is bound
    /// again on the way out. <paramref name="lit"/> is whether the world program draws it, where a piece may glow, and not the
    /// shadow pass's.</summary>
    internal void DrawPart(string part, ArmorLook armor, PlayerFigure figure, bool lit = true)
    {
        Figures.BodyOf(figure, part, armor)?.Render();
        foreach (var layer in figure.Layers)
            if (layer.Slot != LookSlot.Eyewear) DrawLayer(layer, part, armor, figure, lit);
        if (!armor.IsNone) DrawArmor(part, armor, figure);
        foreach (var layer in figure.Layers)
            if (layer.Slot == LookSlot.Eyewear) DrawLayer(layer, part, armor, figure, lit);
    }

    private void DrawLayer(in PlayerFigure.Layer layer, string part, ArmorLook armor, PlayerFigure figure, bool lit)
    {
        if (PlayerFigure.Shown(layer, part, armor) is not { } mesh) return;
        var glows = lit && layer.GlowMask != 0;
        Units.BindUnit(0, TextureTarget.Texture2DArray, layer.Texture);
        if (glows) _owner.SetDrawEmissive(false);
        mesh.Render();
        Units.BindUnit(0, TextureTarget.Texture2DArray, figure.Skin);
        if (glows) _owner.SetDrawEmissive(false);
    }

    private void DrawArmor(string part, ArmorLook armor, PlayerFigure figure)
    {
        for (var slot = 0; slot < GearConfig.ArmorSlotCount; slot++)
        {
            var piece = armor.PieceAt(slot);
            if (piece == 0 || Array.IndexOf(ArmorLook.PartsOf(slot), part) < 0) continue;
            if (!_armor.TryGetValue(piece, out var model))
            {
                if (ItemRegistry.TryGet(piece) is not GearItem gear) continue;
                model = _armor[piece] = ArmorMeshes.Load(_gl, ArmorModels.PathOf(gear), ArmorLook.PartsOf(slot));
                // The upload took the skin off its unit
                Units.InvalidateTextureUnits();
                Units.BindUnit(0, TextureTarget.Texture2DArray, figure.Skin);
            }
            if (model == null || !model.Parts.TryGetValue(part, out var mesh)) continue;
            Units.BindUnit(0, TextureTarget.Texture2DArray, model.Texture);
            mesh.Render();
            Units.BindUnit(0, TextureTarget.Texture2DArray, figure.Skin);
        }
    }

    /// <summary>
    /// Draws every remote player as the player body posed at their broadcast eye, using the client's
    /// own player rig, each in its own look (<see cref="RemotePlayer.Look"/>). A remote's held item is not on the
    /// wire, so while one swings a blade the client draws the first item with that attack pattern
    /// (<see cref="SliceTrailSystem.AssumedBlade"/>) in its hand: the same blade its slice trail is
    /// built from. Restores the world textures on the way out, like <see cref="MobPasses.RenderMobs"/>.
    /// </summary>
    internal void RenderRemotePlayers(Camera camera, IReadOnlyList<RemotePlayer> players)
    {
        Figures.Prune(players);
        if (camera == null || players.Count == 0) return;

        _owner.WorldShader.Use();
        _owner.BindEntityTextures(false);
        BlendCharacters(true);
        var viewProj = camera.GetViewProjection();
        foreach (var remote in players)
        {
            // Bound per remote: the previous held item left its texture on unit 0
            var figure = Figures.Of(remote.Id, remote.Look, remote.Armor.Eyewear);
            figure.Drape(remote.Model, remote.Pitch, remote.Armor);
            Units.BindUnit(0, TextureTarget.Texture2DArray, figure.Skin);
            var light = _owner.LightAt(remote.Eye);
            // An affected player is tinted like an affected mob
            _owner.SetDrawLook(0f, remote.Effects.TintLook(), Vector4.Zero);
            foreach (var part in PlayerModel.BodyParts)
            {
                var model = remote.Model.GetPartMatrix(part, remote.Eye, remote.Yaw, remote.Pitch);
                _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                DrawPart(part, remote.Armor, figure);
            }

            foreach (var part in figure.HeadParts)
            {
                var model = remote.Model.GetPartMatrix(part, remote.Eye, remote.Yaw, remote.Pitch);
                _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                DrawPart(part, remote.Armor, figure);
            }

            DrawWrapStrip(remote.Model, remote.Armor, remote.Eye, remote.Yaw, remote.Pitch, 0f, viewProj, light);
            DrawRemoteHeldItem(remote, remote.HeldId, offhand: false, viewProj, light);
            DrawRemoteHeldItem(remote, remote.OffhandId, offhand: true, viewProj, light);
        }

        BlendCharacters(false);
        _owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);
        _owner.BindEntityTextures(false);
    }

    /// <summary>
    /// Draws the authoritative remote held item with the local grip and lantern pose,
    /// then restores the textures used by remote bodies.
    /// </summary>
    private void DrawRemoteHeldItem(RemotePlayer remote, ushort heldId, bool offhand, in Matrix4x4 viewProj,
        EntityLightSample light)
    {
        // An empty left hand shows nothing (an empty right hand still shows the assumed blade for the swing pose), and
        // both hands on a ledge or a glider hold nothing else
        if (offhand && heldId == 0 || remote.Model.HidesHeld) return;
        if (heldId != 0 && BlockType.ById[heldId] is { } block)
        {
            var cube = _owner.BlockCubes.Get(heldId);
            if (cube == null) return;
            _owner.BindWorldTextures();
            var hand = offhand
                ? remote.Model.GetOffhandAnchorMatrix(remote.Eye, remote.Yaw, 0f, remote.Pitch)
                : remote.Model.GetHandAnchorMatrix(remote.Eye, remote.Yaw, 0f, remote.Pitch);
            var matrix = HeldItemPose.BlockMatrix(hand, block, remote.Yaw, offhand);
            _owner.SetDrawUniforms(matrix, matrix * viewProj, 1f, light);
            cube.Render();
            _owner.BindEntityTextures(false);
            return;
        }
        var item = ItemRegistry.TryGet(heldId) ?? (offhand ? null : SliceTrailSystem.AssumedBlade(remote.Model));
        if (item == null) return;

        var model = HeldItemPose.SpriteMatrix(remote.Model, item, remote.Eye, remote.Yaw, remote.Pitch, 0f, offhand);
        var crucible = !offhand && item is CrucibleItem;
        var lip = Vector3.Zero;
        if (crucible) model = PourPose.Tipped(model, remote.Model.PourTarget, remote.Model.Pour.Tip(), out lip, item.HangsInHand);
        // A clock or compass in another player's hand shows its own moment too
        var frame = item.FluidLayer != null
            ? LookOf(item, offhand ? (remote.OffhandMolten, remote.OffhandFill) : (remote.HeldMolten, remote.HeldFill))
            : item.FrameAt(_owner.Lighting.Time, Compass.HeadingFromYaw(remote.Yaw));
        if (DrawItemSprite(item, frame, model, viewProj, light, inHand: true, remote.Model.BlossomOpen)
            && item.Bow is { } bow)
            DrawBowString(remote.Model, bow, model, remote.Eye, remote.Yaw, remote.Pitch, 0f, viewProj, light);
        if (crucible)
            DrawCrucibleContents(remote.Model, item, model, lip, (remote.HeldMolten, remote.HeldFill), viewProj);
        if (!offhand && item.Rod is { } rod)
            DrawRodLine(rod, model, 0f, AnglerOf?.Invoke(remote.Id, remote.HeldBait) ?? default, Vector3Utils.FromYawPitch(remote.Yaw, 0f),
                viewProj, light);
        _owner.BindEntityTextures(false);
    }

    /// <summary>
    /// Draws the player body at the camera's feet, facing with the camera yaw. First person
    /// draws everything but the head (or only the arms, <see cref="GameSettings.HideBodyInFirstPerson"/>), shifted
    /// slightly back so the eye sits forward of the chest, the torso and the legs as far as it takes to keep the neck out
    /// of the frame (<see cref="NeckClearance"/>); shoulder-surf draws the full body (head included) unshifted at the true feet.
    /// The F5 glide uses one opaque shell sliding between those offsets while the head fades
    /// in on top, so no two shells ever coexist to z-fight. The shadow pass always draws the
    /// same body unshifted, head included.
    /// </summary>
    internal void RenderPlayer(Camera camera, PlayerModel player)
    {
        if (camera == null || player == null) return;
        DrawPlayer(camera, player, camera.GetViewProjection(), fullBody: false, mirror: false);
    }

    /// <summary>
    /// The body of <see cref="RenderPlayer"/> through an explicit <paramref name="viewProj"/>.
    /// <paramref name="fullBody"/> forces the shoulder-surf path (every part plus the head, opaque,
    /// unshifted) whatever the shoulder blend: the first-person head skip and back shift only
    /// protect the real eye, so a view from anywhere else (the water mirror) wants the whole body.
    /// </summary>
    internal void DrawPlayer(Camera camera, PlayerModel player, in Matrix4x4 viewProj, bool fullBody, bool mirror)
    {
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror);
        BlendCharacters(true);

        var figure = LocalFigure;
        figure.Drape(player, camera.Pitch, LocalArmor);
        Units.BindUnit(0, TextureTarget.Texture2DArray, figure.Skin);

        var armor = LocalArmor;
        var blend = fullBody ? 1f : camera.ShoulderBlend;
        var bodyYaw = camera.PlayerYaw;
        // Seen from outside (the shoulder view, a mirror), the body is tinted by its effects as a remote one is; the
        // first-person arms stay as they are
        _owner.SetDrawLook(0f, blend > 0f && camera.Effects is { } effects ? effects.TintLook() : Vector4.Zero, Vector4.Zero);
        // One sample for the whole body: every part is lit alike, so no seam opens between them
        var light = _owner.LightAt(camera.Position);
        if (blend <= 0f)
        {
            var clearance = NeckClearance.Shift(player, viewProj, camera.Position, bodyYaw, camera.Pitch, player.FirstPersonBack);
            foreach (var part in PlayerModel.FirstPersonPartsShown(GameSettings.HideBodyInFirstPerson))
            {
                var model = NeckClearance.Apply(part, player.GetPartMatrix(part, camera.Position, bodyYaw, camera.Pitch,
                    player.FirstPersonBack), clearance);
                _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                DrawPart(part, armor, figure);
            }
        }
        else if (blend >= 1f)
        {
            foreach (var part in PlayerModel.AllParts)
            {
                var model = player.GetPartMatrix(part, camera.Position, bodyYaw, camera.Pitch);
                _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                DrawPart(part, armor, figure);
            }
        }
        else
        {
            var back = player.FirstPersonBack * (1f - blend);
            var clearance = NeckClearance.Shift(player, viewProj, camera.Position, bodyYaw, camera.Pitch, back) * (1f - blend);
            foreach (var part in PlayerModel.BodyParts)
            {
                var model = NeckClearance.Apply(part,
                    player.GetPartMatrix(part, camera.Position, bodyYaw, camera.Pitch, back), clearance);
                _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                DrawPart(part, armor, figure);
            }
            _gl.DepthMask(false);
            foreach (var part in figure.HeadParts)
            {
                var model = player.GetPartMatrix(part, camera.Position, bodyYaw, camera.Pitch);
                _owner.SetDrawUniforms(model, model * viewProj, blend, light);
                DrawPart(part, armor, figure);
            }
            _gl.DepthMask(true);
        }

        BlendCharacters(false);
        _owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);
        DrawWrapStrip(player, armor, camera.Position, bodyYaw, camera.Pitch,
            player.FirstPersonBack * (1f - MathUtils.Clamp01(blend)), viewProj, light);
        _owner.BindEntityTextures(mirror);
    }

    /// <summary>
    /// Draws the strip a wound bandage leaves on <paramref name="player"/>'s forearm and its loose end
    /// (<see cref="WrapStrip"/>), in the shades of the item wound (<see cref="WrapPalette"/>), with the pose arguments
    /// the body was drawn with. Leaves the white texture on unit 0 when it drew anything.
    /// </summary>
    private void DrawWrapStrip(PlayerModel player, ArmorLook armor, Vector3 eye, float yaw, float pitch,
        float backOffset, in Matrix4x4 viewProj, EntityLightSample light)
    {
        Span<WrapStrip.Plate> pieces = stackalloc WrapStrip.Plate[WrapStrip.MaxPieces];
        var count = WrapStrip.Pieces(player, armor.Covers("ForearmL"), eye, yaw, pitch, backOffset, pieces);
        if (count == 0) return;
        var shades = WrapPalette.Of(player.Wrap.ItemId);
        Units.BindUnit(0, TextureTarget.Texture2DArray, _whiteTex);
        // A healed strip fades out over the arm it lies on, so it is blended without writing depth
        var opacity = player.Wrap.Opacity;
        if (opacity < 1f) _gl.DepthMask(false);
        for (var i = 0; i < count; i++)
        {
            _owner.SetDrawUniforms(pieces[i].Model, pieces[i].Model * viewProj, opacity, light);
            RodOf(shades[pieces[i].Shade]).Render();
        }
        if (opacity < 1f) _gl.DepthMask(true);
        _owner.SetDrawAlpha(1f);
    }

    /// <summary>
    /// Draws the selected hotbar slot in the right hand (the offhand slot in the left when <paramref name="offhand"/>): a block as its 3D cube, a pure
    /// item as its sprite posed by the item's display transform (canted tools by default,
    /// the compass facing back up at the holder). Positioned at the fist through the hand
    /// anchor, so it rides the carrying pose, the walk swing and the punch. The sizing and the
    /// sprite's matrix are <see cref="HeldItemPose"/>'s, shared with the slice trail and DevStudio
    ///.
    /// </summary>
    internal void RenderHeldItem(Camera camera, PlayerModel player, ushort selectedId, bool hasHeld,
        float timeSeconds, float headingDegrees, bool offhand = false)
    {
        // Both hands on a ledge or a glider hold nothing else
        if (camera == null || player == null || selectedId == 0 || !hasHeld || player.HidesHeld) return;

        var backOffset = player.FirstPersonBack * (1f - camera.ShoulderBlend);
        var viewProj = camera.GetViewProjection();
        // Lit like the body holding it (RenderPlayer samples the same point)
        var light = _owner.LightAt(camera.Position);

        _owner.WorldShader.Use();

        if (ItemRegistry.IsItem(selectedId))
        {
            if (ItemRegistry.TryGet(selectedId) is not { } type) return;
            var frame = type.FluidLayer != null
                ? LookOf(type, offhand ? LocalOffhandCrucible : LocalCrucible)
                : Math.Clamp(type.FrameAt(timeSeconds, headingDegrees), 0, Math.Max(0, type.FrameCount - 1));
            var model = HeldItemPose.SpriteMatrix(player, type, camera.Position, camera.PlayerYaw,
                camera.Pitch, backOffset, offhand);
            var crucible = !offhand && type is CrucibleItem;
            var lip = Vector3.Zero;
            if (crucible) model = PourPose.Tipped(model, player.PourTarget, player.Pour.Tip(), out lip, type.HangsInHand);
            if (!DrawItemSprite(type, frame, model, viewProj, light, inHand: true, player.BlossomOpen)) return;
            if (crucible) DrawCrucibleContents(player, type, model, lip, LocalCrucible, viewProj);
            // An offhand vessel stands upright, its pool rising as a tap fills it
            if (offhand && type is CrucibleItem && ShowsPool(type))
                DrawPool(type, model, LocalOffhandCrucible, 1f, viewProj);
            if (type.Bow is { } bow)
                DrawBowString(player, bow, model, camera.Position, camera.PlayerYaw, camera.Pitch, backOffset, viewProj,
                    light);
            if (!offhand && type.Rod is { } rod)
                DrawRodLine(rod, model, backOffset / PlayerModel.FirstPersonBodyBack,
                    AnglerOf?.Invoke(LocalAnglerId, LocalBait) ?? default, Vector3Utils.FromYawPitch(camera.PlayerYaw, 0f), viewProj,
                    light);
            _owner.BindWorldTextures();
            return;
        }

        _owner.BindWorldTextures();
        var cube = _owner.BlockCubes.Get(selectedId);
        if (cube == null) return;
        var hand = offhand
            ? player.GetOffhandAnchorMatrix(camera.Position, camera.PlayerYaw, backOffset, camera.Pitch)
            : player.GetHandAnchorMatrix(camera.Position, camera.PlayerYaw, backOffset, camera.Pitch);
        if (BlockType.ById[selectedId] is not { } block) return;
        var blockModel = HeldItemPose.BlockMatrix(hand, block, camera.PlayerYaw, offhand);
        _owner.SetDrawUniforms(blockModel, blockModel * viewProj, 1f, light);
        cube.Render();
    }

    /// <summary>
    /// What a crucible in <paramref name="player"/>'s hand holds and pours: the molten pool in its bowl (drawn with the
    /// bowl's matrix <paramref name="bowl"/>, fading as the bowl tips past <see cref="PoolFadeTip"/>, since the metal
    /// runs out over the lip) and, while the pour runs, the stream from its <paramref name="lip"/> into the mold
    /// (<see cref="PourPose"/>), in the metal of the mold it runs into. Leaves the world atlas bound.
    /// </summary>
    private void DrawCrucibleContents(PlayerModel player, Item vessel, in Matrix4x4 bowl, Vector3 lip,
        (byte Material, float Fill01) contents, in Matrix4x4 viewProj)
    {
        _owner.BindWorldTextures();
        if (ShowsPool(vessel))
            DrawPool(vessel, bowl, contents, 1f - MathUtils.SmoothStep(0f, PoolFadeTip, player.Pour.Tip()), viewProj);
        var share = player.Pour.Stream();
        if (share <= 0f) return;
        var target = player.PourTarget;
        var mold = Casting?.StateAt((int)MathF.Floor(target.X), (int)MathF.Floor(target.Y), (int)MathF.Floor(target.Z));
        _owner.Stations.DrawPourStream(lip, target, share, player.Pouring,
            mold?.Recipe.MaterialId ?? contents.Material, player.PoseTime, viewProj);
        _owner.SetDrawAlpha(1f);
    }

    // A vessel carried as its model shows what it holds as a pool, one carried as a sprite in its fluid layer
    private static bool ShowsPool(Item vessel) => vessel.HandModel != null || vessel.FluidLayer == null;

    // The sprite of a bucket holding those contents; one full of a world fluid has a single look
    private static int LookOf(Item bucket, (byte Material, float Fill01) contents) =>
        bucket.CrucibleCapacityMl > 0 ? FluidLayer.FrameOf(contents.Material, contents.Fill01) : 0;

    // The pool in a held bowl whose model matrix is bowl: its floor center half a block under the model's center
    // (Primitives.CreateBlockModel centers the cell)
    private void DrawPool(Item vessel, in Matrix4x4 bowl, (byte Material, float Fill01) contents, float alpha, in Matrix4x4 viewProj)
    {
        _owner.BindWorldTextures();
        var floor = Matrix4x4.CreateTranslation(0f, -0.5f, 0f) * bowl;
        _owner.Stations.DrawCruciblePool(floor, contents.Fill01, contents.Material, alpha, viewProj,
            vessel.HangsInHand ? PoolBowl.Bucket : PoolBowl.Crucible);
        _owner.SetDrawAlpha(1f);
    }

    /// <summary>The tip (0..1, <see cref="PourPose.Tip"/>) by which a held crucible's pool has run out of sight.</summary>
    private const float PoolFadeTip = 0.4f;

    /// <summary>
    /// Draws an item's world shape (its held model, or one frame of its extruded sprite) with <paramref name="model"/> through the bound
    /// world program: the world textures, the draw uniforms, the frame's texture on unit 0, the mesh.
    /// Leaves the item texture on unit 0; restoring the caller's textures is the caller's job. False
    /// when the item has no such frame, before anything is bound but the world textures. <paramref name="inHand"/> is
    /// the copy carried in the hand, which some 3D items keep as their sprite, and <paramref name="blossom"/> how far
    /// (0..1) that copy's petals are open.
    /// </summary>
    private bool DrawItemSprite(Item type, int frame, Matrix4x4 model, Matrix4x4 viewProj, EntityLightSample light,
        bool inHand = false, float blossom = 0f)
    {
        _owner.BindWorldTextures();
        if (!_owner.ItemMeshes.TryGetShape(type.Id, out var mesh, out var texture, frame, inHand)) return false;

        // Bound first: SetDrawUniforms reads the unit-0 texture to decide whether the draw glows
        Units.BindUnit(0, TextureTarget.Texture2DArray, texture);
        if (blossom > 0.01f && type.HeldModel is { Petals.Count: > 0 } flower)
        {
            DrawBlossom(type.Id, flower, blossom, model, viewProj, light);
            return true;
        }
        _owner.HotDraw = HotMetals.IsHot(type.Id);
        _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
        _owner.HotDraw = false;
        mesh.Render();
        return true;
    }

    // A held model with its petals turned out about their hinges, its texture bound
    private void DrawBlossom(ushort itemId, HeldModel flower, float open, in Matrix4x4 model, in Matrix4x4 viewProj,
        EntityLightSample light)
    {
        var (stem, petals) = _owner.ItemMeshes.Blossom(itemId, flower);
        _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
        stem.Render();
        for (var i = 0; i < petals.Length; i++)
        {
            var petal = flower.Petals[i].Opened(open) * model;
            _owner.SetDrawUniforms(petal, petal * viewProj, 1f, light);
            petals[i].Render();
        }
    }

    /// <summary>
    /// Draws a held bow's string (<see cref="BowString"/>) as two lit rods from the limb tips to the nock, which follows
    /// the right hand's palm (the string hand's) by the draw's weight, and while it is drawn the nocked arrow (each of a
    /// volley's, side by side) from that nock across the bow hand. <paramref name="sprite"/> is the bow's drawn matrix; the pose arguments are the ones it was drawn with.
    /// Leaves the white texture (or the arrow's) on unit 0.
    /// </summary>
    private void DrawBowString(PlayerModel player, BowProfile bow, in Matrix4x4 sprite, Vector3 eye, float yaw,
        float pitch, float backOffset, in Matrix4x4 viewProj, EntityLightSample light)
    {
        var drawHand = player.GetHandAnchorMatrix(eye, yaw, backOffset, pitch);
        var aim = Vector3Utils.FromYawPitch(yaw, pitch);
        var arrowRest = BowString.ArrowRest(bow, sprite);
        var (top, nock, bottom) = BowString.Points(bow, sprite, drawHand.Translation, player.Bow.DrawWeight());
        var thickness = BowString.Thickness(bow, sprite, backOffset / PlayerModel.FirstPersonBodyBack);

        var rod = RodOf(bow.StringColor);
        Units.BindUnit(0, TextureTarget.Texture2DArray, _whiteTex);
        foreach (var (from, to) in (ReadOnlySpan<(Vector3, Vector3)>)[(top, nock), (nock, bottom)])
            DrawRod(rod, BowString.Segment(from, to, thickness), viewProj, light);

        var ammoId = player.NockedAmmoId != 0 ? player.NockedAmmoId : bow.AmmoId;
        if (!player.BowCharge.HasValue || ItemRegistry.TryGet(ammoId) is not { } ammo) return;
        for (var i = 0; i < bow.Arrows; i++)
        {
            var beside = BowString.NockedOffset(bow, i, aim);
            DrawItemSprite(ammo, 0, BowString.NockedArrow(nock + beside, arrowRest + beside, aim, ammo.Id, seated: bow.Fork),
                viewProj, light);
        }
    }

    /// <summary>
    /// Draws a held fishing rod's line (<see cref="FishingLine"/>) from its tip to the hook: to the cast lure when
    /// <paramref name="angler"/> has one out, else dangling under the tip with the hook and its bait. <paramref name="sprite"/>
    /// is the rod's drawn matrix, <paramref name="facing"/> the holder's horizontal look. Leaves the white texture (or the
    /// bait's) on unit 0.
    /// </summary>
    private void DrawRodLine(RodProfile rod, in Matrix4x4 sprite, float firstPerson, AnglerLook angler, Vector3 facing,
        in Matrix4x4 viewProj, EntityLightSample light)
    {
        var tip = FishingLine.Tip(rod, sprite);
        var end = angler.Lure ?? FishingLine.Dangle(tip);
        Span<Vector3> points = stackalloc Vector3[FishingLine.Segments + 1];
        FishingLine.Points(tip, end, FishingLine.Sag(tip, end, angler.Taut), points);
        var thickness = FishingLine.Thickness(rod, sprite, firstPerson);
        Units.BindUnit(0, TextureTarget.Texture2DArray, _whiteTex);
        var line = RodOf(rod.LineColor);
        for (var i = 0; i < FishingLine.Segments; i++)
            DrawRod(line, BowString.Segment(points[i], points[i + 1], thickness), viewProj, light);
        // A cast lure carries the hook and the bait under the water (LurePasses); a dangling one shows them here
        if (angler.Lure != null) return;
        var hook = RodOf(HookColor);
        var (shank, bend) = FishingLine.Hook(end, facing);
        DrawRod(hook, shank, viewProj, light);
        DrawRod(hook, bend, viewProj, light);
        if (angler.Bait != 0 && ItemRegistry.TryGet(angler.Bait) is { } bait)
            DrawItemSprite(bait, 0, FishingLine.Bait(end, facing), viewProj, light);
    }

    /// <summary>
    /// Draws every cast lure (<see cref="FishingLure"/>): the bobber riding the water with its water line at the surface
    /// (<see cref="FishingLine.Bobber"/>, so a bitten lure's dip pulls it under), and below it the short leader to the hook
    /// and the bait it carries. Leaves the white texture (or the bait's) on unit 0.
    /// </summary>
    internal void RenderLures(Camera camera, IReadOnlyList<FishingLure> lures)
    {
        if (camera == null || lures.Count == 0) return;
        _owner.WorldShader.Use();
        _owner.BindWorldTextures();
        var viewProj = camera.GetViewProjection();
        var facing = Vector3Utils.FromYawPitch(camera.Yaw, 0f);
        foreach (var lure in lures)
        {
            var light = _owner.LightAt(lure.Position);
            DrawBobber(lure.Position, viewProj, light);
            Units.BindUnit(0, TextureTarget.Texture2DArray, _whiteTex);
            var end = FishingLine.Leader(lure.Position);
            DrawRod(RodOf(LeaderColor), BowString.Segment(lure.Position, end, LeaderThickness), viewProj, light);
            var hook = RodOf(HookColor);
            var (shank, bend) = FishingLine.Hook(end, facing);
            DrawRod(hook, shank, viewProj, light);
            DrawRod(hook, bend, viewProj, light);
            if (lure.BaitId != 0 && ItemRegistry.TryGet(lure.BaitId) is { } bait)
                DrawItemSprite(bait, 0, FishingLine.Bait(end, facing), viewProj, light);
        }
    }

    // The leader under a bobber: a thin pale line
    private static readonly Rgba LeaderColor = new(220, 220, 210);
    private const float LeaderThickness = 0.012f;

    private void DrawBobber(Vector3 lure, in Matrix4x4 viewProj, EntityLightSample light)
    {
        if (_bobberMesh == null)
        {
            var model = HeldModel.Load(BobberModelPath);
            _bobberMesh = PlayerRig.BuildTransformedMesh(_gl, model.Part, Matrix4x4.Identity);
            _bobberTexture = TextureLoader.Upload(_gl, model.TexturePixels, model.TextureWidth, model.TextureHeight,
                srgb: true);
        }
        Units.BindUnit(0, TextureTarget.Texture2DArray, _bobberTexture);
        var at = Matrix4x4.CreateTranslation(FishingLine.Bobber(lure));
        _owner.SetDrawUniforms(at, at * viewProj, 1f, light);
        _bobberMesh.Render();
    }

    // One cached unit cube per rod color (a bow string, a fishing line, a hook)
    private Mesh RodOf(Rgba color)
    {
        if (_stringRods.TryGetValue(color, out var rod)) return rod;
        rod = Primitives.CreateCube(_gl, 1f, color);
        _stringRods[color] = rod;
        return rod;
    }

    private void DrawRod(Mesh rod, in Matrix4x4 model, in Matrix4x4 viewProj, EntityLightSample light)
    {
        _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
        rod.Render();
    }

    /// <summary>Frees the characters and the gear drawn on them, in the order the renderer always
    /// freed them.</summary>
    public void Dispose()
    {
        BookPages.Dispose();
        _gearModels.Dispose();
        foreach (var rod in _stringRods.Values)
            rod.Dispose();
        _stringRods.Clear();
        _bobberMesh?.Dispose();
        _bobberMesh = null;
        if (_bobberTexture != 0) _gl.DeleteTexture(_bobberTexture);
        _bobberTexture = 0;
        Figures.Dispose();
        foreach (var model in _armor.Values) model?.Dispose();
        _armor.Clear();
        _gl.DeleteTexture(_whiteTex);
    }
}
