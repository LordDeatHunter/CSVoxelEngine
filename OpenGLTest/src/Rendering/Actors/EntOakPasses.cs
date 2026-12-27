using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.UI;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The oaks the sleeping forest ents pass for (<see cref="EntOak"/>), drawn with the block atlas like a felled tree, for the
/// camera, the near shadow map and the water mirror. While an ent wakes or settles only the leaves are drawn, shrunk into
/// the crown of its rig (<see cref="ForestEnt.CrownShare"/>); a planted one grows from its foot (<see cref="ForestEnt.Grown"/>). An oak is meshed on a worker and again when the leaf style or
/// what stands in its crown changes; until its first mesh is in, it is not drawn. Render thread only.
/// </summary>
internal sealed class EntOakPasses(GL gl, RenderManager owner) : IDisposable
{
    // How often an oak looks at the world round its crown
    private const long CheckMilliseconds = 1000;

    // The point the leaves shrink into, over the foot: the middle of the crown it has awake
    private static readonly Vector3 CrownMiddle = new(0f, 6.5f, 0f);

    // How far the wind moves a leaf out of its mesh's box, at most
    private static readonly Vector3 SwaySlack = new(0.5f);

    private readonly Dictionary<ForestEnt, Oak> _oaks = [];
    private readonly List<Piece> _pieces = [];

    /// <summary>One mesh to draw, with the point it is lit at.</summary>
    internal readonly record struct Piece(Mesh Mesh, Matrix4x4 Model, Vector3 LitAt);

    // The oak of one ent: what grew on its cell, what of it the meshes hold and the build on its way
    private sealed class Oak((int X, int Y, int Z) foot) : IDisposable
    {
        internal (int X, int Y, int Z) Foot { get; } = foot;
        internal Vector3 Origin { get; } = new(foot.X + 0.5f, foot.Y, foot.Z + 0.5f);
        internal List<TreeCell> Grown { get; } = EntOak.Grow(foot.X, foot.Y, foot.Z);
        internal List<TreeCell>? Standing { get; set; }
        internal int Style { get; set; }
        internal long CheckAt { get; set; }
        internal Task<EntOakMesh>? Pending { get; set; }
        internal Mesh? Wood { get; private set; }
        internal Mesh? Leaves { get; private set; }
        internal Mesh? Fins { get; private set; }

        internal void Take(GL gl, EntOakMesh mesh)
        {
            Dispose();
            Wood = Upload(gl, mesh.Wood);
            Leaves = Upload(gl, mesh.Leaves);
            Fins = Upload(gl, mesh.Fins);
        }

        private static Mesh? Upload(GL gl, EntOakMesh.Part part) => part.Indices.Count == 0
            ? null
            : new Mesh(gl, CollectionsMarshal.AsSpan(part.Vertices), CollectionsMarshal.AsSpan(part.Indices));

        public void Dispose()
        {
            Wood?.Dispose();
            Leaves?.Dispose();
            Fins?.Dispose();
            Wood = Leaves = Fins = null;
        }
    }

    /// <summary>Keeps an oak for every ent that shows one, before the frame's passes draw them.</summary>
    internal void Update(IReadOnlyList<ForestEnt> ents, ChunkManager chunks)
    {
        // A dictionary may lose entries while it is walked
        foreach (var (ent, oak) in _oaks)
        {
            if (ents.Contains(ent)) continue;
            oak.Dispose();
            _oaks.Remove(ent);
        }
        foreach (var ent in ents)
            if (ent.CrownShare > 0f)
                Tend(ent, chunks);
    }

    private void Tend(ForestEnt ent, ChunkManager chunks)
    {
        var feet = ent.Feet;
        var foot = ((int)MathF.Floor(feet.X), (int)MathF.Round(feet.Y), (int)MathF.Floor(feet.Z));
        if (!_oaks.TryGetValue(ent, out var oak) || oak.Foot != foot)
        {
            oak?.Dispose();
            _oaks[ent] = oak = new Oak(foot);
        }

        if (oak.Pending is { } pending)
        {
            if (!pending.IsCompleted) return;
            oak.Pending = null;
            if (pending.IsCompletedSuccessfully) oak.Take(gl, pending.Result);
            else Log.WriteLine($"[ent] the mesh of a sleeping ent's oak failed: {pending.Exception?.GetBaseException()}");
        }

        var now = Environment.TickCount64;
        if (now < oak.CheckAt) return;
        oak.CheckAt = now + CheckMilliseconds;
        var columns = chunks.ColumnSource;
        if (!EntOak.HasColumns(oak.Grown, columns)) return;
        var standing = EntOak.Standing(oak.Grown, chunks);
        var style = LeafStyle.Current;
        if (oak.Standing != null && oak.Style == style && standing.SequenceEqual(oak.Standing)) return;
        oak.Standing = standing;
        oak.Style = style;
        var origin = oak.Origin;
        oak.Pending = Task.Run(() => EntOakMesh.Build(standing, origin, columns));
    }

    /// <summary>Draws the oaks the camera sees into the entity pass.</summary>
    internal void Render(Camera camera)
    {
        if (_oaks.Count == 0) return;
        // As the chunks are drawn: a fancy crown keeps both faces between two leaves, on one plane
        gl.Enable(EnableCap.CullFace);
        gl.CullFace(TriangleFace.Back);
        Draw(camera.GetViewProjection(), camera.RenderEye, mirror: false);
        gl.Disable(EnableCap.CullFace);
    }

    /// <summary>Draws them into the water mirror, which culls no faces; <paramref name="eye"/> is the camera's own.</summary>
    internal void DrawMirror(in Matrix4x4 viewProj, Vector3 eye) => Draw(viewProj, eye, mirror: true);

    private void Draw(in Matrix4x4 viewProj, Vector3 eye, bool mirror)
    {
        var pieces = Gather(new Frustum(viewProj), eye);
        if (pieces.Count == 0) return;
        owner.WorldShader.Use();
        owner.BindEntityTextures(mirror);
        foreach (var piece in pieces)
        {
            owner.SetDrawUniforms(piece.Model, piece.Model * viewProj, 1f, owner.LightAt(piece.LitAt));
            piece.Mesh.Render();
        }
    }

    /// <summary>Every mesh of the oaks inside <paramref name="frustum"/>, with the fringe where a chunk would show it to
    /// <paramref name="eye"/>. The list is the pass's own, good until the next call.</summary>
    internal IReadOnlyList<Piece> Gather(in Frustum frustum, Vector3 eye)
    {
        _pieces.Clear();
        var reach = FringeDistance.BlocksOf(GameSettings.FringeDistance);
        foreach (var (ent, oak) in _oaks)
        {
            var share = ent.CrownShare;
            if (share <= 0f) continue;
            // Lit where the rig is, so what gives it away does not stand out of the bark
            var litAt = ent.Position;
            var stand = GrowthOf(ent) * Matrix4x4.CreateTranslation(oak.Origin);
            if (ent.StandsAsOak) Add(oak.Wood, stand, litAt, frustum);
            var crown = Matrix4x4.CreateScale(share, CrownMiddle) * stand;
            Add(oak.Leaves, crown, litAt, frustum);
            if (FringeDistance.ShowsFins(oak.Origin - new Vector3(Chunk.Size * 0.5f, 0f, Chunk.Size * 0.5f), eye, reach))
                Add(oak.Fins, crown, litAt, frustum);
        }
        return _pieces;
    }

    // A planted one shoots up from its foot, thin at first, and springs a little past its height before it settles
    private static Matrix4x4 GrowthOf(ForestEnt ent)
    {
        if (!ent.Sprouting) return Matrix4x4.Identity;
        var tall = MathF.Max(0.02f, MathUtils.EaseOutBack(ent.Grown, 0.7f));
        return Matrix4x4.CreateScale(tall * MathUtils.Lerp(0.45f, 1f, MathUtils.SmoothStep(ent.Grown)), tall,
            tall * MathUtils.Lerp(0.45f, 1f, MathUtils.SmoothStep(ent.Grown)));
    }

    private void Add(Mesh? mesh, in Matrix4x4 model, Vector3 litAt, in Frustum frustum)
    {
        if (mesh != null && frustum.MayDraw(model, mesh.BoundsMin - SwaySlack, mesh.BoundsMax + SwaySlack))
            _pieces.Add(new Piece(mesh, model, litAt));
    }

    /// <summary>Drops the oaks of a world that is torn down.</summary>
    internal void ForgetWorld()
    {
        foreach (var oak in _oaks.Values) oak.Dispose();
        _oaks.Clear();
    }

    /// <summary>Frees the meshes.</summary>
    public void Dispose() => ForgetWorld();
}
