using Silk.NET.OpenGL;
using VoxelEngine.Data;

namespace VoxelEngine.Graphics;

/// <summary>
/// The one vertex array every <see cref="Mesh"/> is drawn with, pointed at the mesh's buffers for each draw. With an array
/// per mesh, NVIDIA's driver held up about one bind in twenty for 2 ms and more while chunks streamed in: 10 ms a frame on
/// a T1000. Pointing a shared one costs a microsecond. Lives as long as the GL context; render thread only.
/// </summary>
internal static class MeshVertexArray
{
    private static uint _array;

    /// <summary>Binds the array over a mesh's <paramref name="vertices"/>, in the <see cref="Vertex"/> layout, and its
    /// <paramref name="indices"/>.</summary>
    internal static void Bind(GL gl, uint vertices, uint indices)
    {
        if (_array == 0) _array = Create(gl);
        gl.BindVertexArray(_array);
        gl.VertexArrayVertexBuffer(_array, 0, vertices, 0, Vertex.Size);
        gl.VertexArrayElementBuffer(_array, indices);
    }

    private static uint Create(GL gl)
    {
        var array = gl.CreateVertexArray();
        foreach (var attribute in Mesh.Attributes)
        {
            gl.EnableVertexArrayAttrib(array, attribute.Location);
            gl.VertexArrayAttribBinding(array, attribute.Location, 0);
            if (attribute.Integer)
                gl.VertexArrayAttribIFormat(array, attribute.Location, attribute.Size, (VertexAttribIType)attribute.Type, attribute.Offset);
            else
                gl.VertexArrayAttribFormat(array, attribute.Location, attribute.Size, (VertexAttribType)attribute.Type,
                    attribute.Type == VertexAttribPointerType.UnsignedByte, attribute.Offset);
        }
        return array;
    }
}
