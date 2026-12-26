#if FERRITE_BROWSER
using System.Numerics;
using Robust.Shared.Graphics;
using Robust.Shared.Maths;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    // With emulated sRGB, nearest RGBA8 reads return the display bytes. The
    // stock decode + encode cancels only with white lighting and modulation.
    // Keep blending, scissor, stencil, viewport transform and HUD order intact.
    private bool CanCopyBrowserViewport(in RenderCommandDrawBatch batch, LoadedTexture texture)
    {
        if (_hasGLSrgb || _lightingReady || !_currentBoundRenderTarget.IsWindow ||
            !_currentBoundRenderTarget.IsSrgb || !texture.IsSrgb || texture.TexturePixelType != TexturePixelType.RenderTarget ||
            batch.ShaderInstance != _defaultShader.Handle || batch.ModelMatrix != Matrix3x2.Identity ||
            !batch.Indexed || batch.Count != 6 || batch.PrimitiveType != BatchPrimitiveType.TriangleList)
            return false;

        foreach (var weak in _viewports.Values)
        {
            if (!weak.TryGetTarget(out var viewport) || viewport.RenderTarget.Texture.TextureId != batch.TextureId)
                continue;

            var target = RtToLoaded(viewport.RenderTarget);
            if ((target.SampleParameters ?? TextureSampleParameters.Default).Filter)
                return false;

            for (var i = 0; i < 6; i++)
            {
                var vertex = BatchVertexData[BatchIndexData[batch.StartIndex + i]];
                if (vertex.Modulate != Color.White)
                    return false;
            }
            return true;
        }
        return false;
    }
}
#endif
