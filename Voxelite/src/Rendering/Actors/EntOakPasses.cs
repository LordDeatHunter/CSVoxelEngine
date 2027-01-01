using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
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
/// camera, the near shadow map and the water mirror. While an ent wakes or settles its trunk is the rig's and the crown comes off
/// or closes block by block (<see cref="ForestEnt.ShedStage"/>), and a planted one grows up through younger oaks
/// (<see cref="ForestEnt.Grown"/>): nothing of it is ever scaled (<see cref="EntOakStages"/>). An oak is meshed on a worker and
/// again when the leaf style or what stands in its crown changes; until its first mesh is in, it is not drawn. Render thread
/// only.
/// </summary>
internal sealed class EntOakPasses(GL gl, RenderManager owner) : IDisposable
{
    // How often an oak looks at the world round its crown
    private const long CheckMilliseconds = 1000;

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
        internal EntOakMeshes? Whole { get; private set; }
        internal EntOakStages? Stages { get; private set; }

        internal void Take(GL gl, EntOakMesh mesh)
        {
            Whole?.Dispose();
            Whole = new EntOakMeshes(gl, mesh);
        }

        internal void Pass(EntOakStages? stages)
        {
            Stages?.Dispose();
            Stages = stages;
        }

        public void Dispose()
        {
            Whole?.Dispose();
            Whole = null;
            Pass(null);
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
            {
                Tend(ent, chunks);
                RunStages(ent, _oaks[ent], chunks);
            }
            else if (_oaks.TryGetValue(ent, out var bare)) bare.Pass(null);
    }

    // Starts, takes in and drops the stages of what the oak is going through
    private void RunStages(ForestEnt ent, Oak oak, ChunkManager chunks)
    {
        var change = ent.Sprouting ? EntOakChange.Growing
            : ent.StandsAsOak ? EntOakChange.None
            : ent.Move == EntMove.Settle ? EntOakChange.Closing
            : EntOakChange.Shedding;
        if (change == (oak.Stages?.Change ?? EntOakChange.None))
        {
            oak.Stages?.Take(gl);
            return;
        }
        var columns = chunks.ColumnSource;
        if (change != EntOakChange.None && !EntOak.HasColumns(oak.Grown, columns)) return;
        var (origin, foot, crown) = (oak.Origin, oak.Foot, ent.Crown);
        oak.Pass(change switch
        {
            EntOakChange.None => null,
            EntOakChange.Growing => new EntOakStages(change, ForestEntConfig.SproutStages, stage => EntOakMesh.Build(
                EntOak.Standing(EntOak.Aged(foot.X, foot.Y, foot.Z,
                    MathF.Pow(stage / (float)ForestEntConfig.SproutStages, ForestEntConfig.SproutPace)), chunks), origin, columns)),
            _ => new EntOakStages(change, ForestEntConfig.ShedStages, stage => EntOakMesh.Build(
                EntOak.Standing([.. crown.Skip(EntOak.ShedBy(stage, crown.Count))], chunks), origin, columns)),
        });
    }

    private void Tend(ForestEnt ent, ChunkManager chunks)
    {
        var foot = ent.OakFoot;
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
            if (ent.CrownShare <= 0f) continue;
            // Lit where the rig is, so what gives it away does not stand out of the bark
            var litAt = ent.Position;
            var stand = Matrix4x4.CreateTranslation(oak.Origin);
            var stage = ent.Sprouting ? (int)(ent.Grown * ForestEntConfig.SproutStages) : ent.ShedStage;
            var staged = oak.Stages?.At(stage);
            // Until the first stage is in a waking one keeps its leaves, and one that just begins to grow or to settle has none
            if ((staged ?? (ent.StandsAsOak && !ent.Sprouting || ent.Move == EntMove.Rise ? oak.Whole : null)) is not { } shown) continue;
            if (staged != null || ent.StandsAsOak) Add(shown.Wood, stand, litAt, frustum);
            Add(shown.Leaves, stand, litAt, frustum);
            if (FringeDistance.ShowsFins(oak.Origin - new Vector3(Chunk.Size * 0.5f, 0f, Chunk.Size * 0.5f), eye, reach))
                Add(shown.Fins, stand, litAt, frustum);
        }
        return _pieces;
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
