#if FERRITE_BROWSER
using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    // These are CPU resource IDs. Their lifetime is exactly the lifetime of
    // the corresponding chunk buffers, including independently dirty borders.
    private int _nextGridMesh;

    private void PublishGridMesh(ref int key, ReadOnlySpan<Vertex2D> vertices)
    {
        if (vertices.IsEmpty)
        {
            ReleaseGridMesh(ref key);
            return;
        }
        if (key == 0) key = checked(++_nextGridMesh);
        SendPacket([5, key], MemoryMarshal.AsBytes(vertices));
    }

    private void ReleaseGridMesh(ref int key)
    {
        if (key == 0) return;
        SendPacket([6, key], default);
        key = 0;
    }

    private void DrawGridMesh(int key, Matrix3x2 model, Viewport viewport)
    {
        Span<int> words = stackalloc int[27];
        words[0] = 7;
        words[1] = key;
        Surface(words[2..], _currentBoundRenderTarget);
        words[6] = checked((int) ((ClydeTexture) _tileDefinitionManager.TileTextureAtlas).TextureId.Value);
        words[7] = _lightingReady ? checked((int) viewport.LightRenderTarget.Texture.TextureId.Value) : 0;
        words[8] = _submittedClip.HasValue ? 1 : 0;
        Put(words[9..], model);
        Put(words[15..], _submittedView);
        Put(words[21..], _submittedProjection);
        SendPacket(words, default);
    }
}
#endif
