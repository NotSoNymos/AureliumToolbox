#if FERRITE_BROWSER
using System;
using Robust.Shared.Graphics;
using Robust.Shared.Maths;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    // The stock canvas shader multiplies alpha by LIGHT.a. Reuse only the
    // transformed mesh, never last frame's potentially illuminated pixels.
    private BrowserProducer? _stencilKey;
    private Vertex2D[]? _stencilVertices;
    private const int StencilQuads = 2048;

    private bool TryRestoreStencil(ReadOnlySpan<WorldRect> rects, Box2 uv)
    {
        var key = _stencilKey ??= new BrowserProducer(96 * 1024);
        key.Begin(_gameTiming.CurFrame);
        key.Value(_currentMatrixModel);
        key.Value(_currentMatrixModelTransformType);
        key.Value(_currentMatrixModelTranslation);
        key.Value(uv);
        key.Block<WorldRect>(rects);
        var hit = key.Finish();
        BrowserPhase?.Invoke(hit ? "meshHit" : "meshMiss", rects.Length);
        if (!hit || (BrowserStaticPasses & 8) != 0) return false;

        _stencilVertices.AsSpan(0, rects.Length * 4).CopyTo(BatchVertexData.AsSpan(BatchVertexIndex));
        for (var i = 0; i < rects.Length; i++)
        {
            QuadBatchIndexWrite(BatchIndexData, ref BatchIndexIndex, (ushort) BatchVertexIndex);
            BatchVertexIndex += 4;
        }
        return true;
    }

    private void SaveStencil(int count)
    {
        if (_stencilKey == null) return;
        if ((BrowserStaticPasses & 8) != 0 && _stencilKey.CanResume(0) && _stencilVertices != null)
        {
            var actual = System.Runtime.InteropServices.MemoryMarshal.AsBytes(BatchVertexData.AsSpan(BatchVertexIndex - count * 4, count * 4));
            var expected = System.Runtime.InteropServices.MemoryMarshal.AsBytes(_stencilVertices.AsSpan(0, count * 4));
            if (!actual.SequenceEqual(expected)) throw new InvalidOperationException("Grid stencil cache mismatch");
            BrowserPhase?.Invoke("meshVerified", count);
        }
        _stencilVertices ??= new Vertex2D[4 * StencilQuads];
        BatchVertexData.AsSpan(BatchVertexIndex - count * 4, count * 4).CopyTo(_stencilVertices);
        _stencilKey.SavePrefix(0);
    }
}
#endif
