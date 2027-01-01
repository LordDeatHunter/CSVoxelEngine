using System;
using System.Collections.Generic;
using System.IO;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics;
using VoxelEngine.Player;

namespace VoxelEngine.Rendering.Actors;

/// <summary>One wearable project's skin and bone-local meshes. Owned by the pass that first requests it.</summary>
internal sealed class ArmorMeshes : IDisposable
{
    private readonly GL _gl;
    internal readonly Dictionary<string, Mesh> Parts;
    internal readonly uint Texture;

    private ArmorMeshes(GL gl, PlayerRig rig)
    {
        _gl = gl;
        Parts = PlayerRig.BuildMeshes(gl, rig);
        Texture = TextureLoader.Upload(gl, rig.TexturePixels, rig.TextureWidth, rig.TextureHeight, srgb: true);
    }

    internal static ArmorMeshes? Load(GL gl, string path, string[] parts)
    {
        try
        {
            return new ArmorMeshes(gl, ArmorModels.Load(path, parts));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log.WriteLine($"Skipping armor '{path}' ({e.Message}).");
            return null;
        }
    }

    public void Dispose()
    {
        foreach (var mesh in Parts.Values) mesh.Dispose();
        _gl.DeleteTexture(Texture);
    }
}
