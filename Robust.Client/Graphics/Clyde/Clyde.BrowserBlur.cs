#if FERRITE_BROWSER
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Robust.Shared.Maths;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    [DllImport("clyde")]
    private static extern int clyde_mask_filter(int width, int height, float factor, int background);

    private bool TryBrowserMask(RenderTexture source, RenderTexture scratch, float factor)
    {
        if ((BrowserStaticPasses & (128 | 256)) == 0 || _currentScissorState != null || _hasGLSrgb)
            return false;

        var target = RtToLoaded(source);
        var buffer = RtToLoaded(scratch);
        var background = target.Name == "enlarged-light-copy" && buffer.Name == "enlarged-light-blur";
        var ao = target.Name == "ambient-occlusion-target" && buffer.Name == "ambient-occlusion-blur-target";
        if ((!background && !ao) || (BrowserStaticPasses & (background ? 256 : 128)) == 0 ||
            target.Size != buffer.Size || target.ColorFormat != RenderTargetColorFormat.Rgba8Srgb ||
            buffer.ColorFormat != target.ColorFormat || target.SampleParameters != null ||
            buffer.SampleParameters != null || target.DepthStencilHandle != default || buffer.DepthStencilHandle != default)
            return false;

        // The helper sees the same texture on unit zero and as the read attachment.
        // It writes only after checking the input channels and tap coordinates.
        BindRenderTargetImmediate(target);
        var result = clyde_mask_filter(target.Size.X, target.Size.Y, factor, background ? 1 : 0);
        if (result < 0)
            throw new InvalidOperationException("WebGL mask transfer failed");
        if (BrowserPhase != null)
        {
            var kind = background ? "cpuBackground" : "cpuAo";
            BrowserPhase(result == 1 ? kind : kind + "Fallback", target.Size.X * target.Size.Y);
        }
        return result == 1;
    }

    private BrowserProducer? BrowserBlurPrefix(RenderTexture source, RenderTexture scratch,
        Vector2i viewport, float factor, Matrix3x2 projection, Matrix3x2 view, out bool resume)
    {
        resume = false;
        var producer = _browserProducers.Find(source.Handle.Value);
        if (producer == null) return null;
        var target = RtToLoaded(source);
        var buffer = RtToLoaded(scratch);
        var flag = (target.Name, buffer.Name) switch
        {
            ("ambient-occlusion-target", "ambient-occlusion-blur-target") => 2,
            ("enlarged-light-copy", "enlarged-light-blur") => 4,
            _ => 0,
        };
        // BeforeLighting inherits STENCIL_TEST from the viewport, but these
        // color-only FBOs have zero stencil bits: no test or write is possible.
        if (flag == 0 || ReferenceEquals(buffer, _currentBoundRenderTarget) ||
            !producer.Recording || producer.Frame != _gameTiming.CurFrame ||
            target.BrowserBinding != producer.SourceBinding || _currentScissorState != null ||
            target.Size != buffer.Size || target.ColorFormat != buffer.ColorFormat ||
            target.IsSrgb != buffer.IsSrgb || !float.IsFinite(factor) ||
            target.DepthStencilHandle != default || buffer.DepthStencilHandle != default)
        {
            producer.Reject();
            return null;
        }
        producer.Value(scratch.Handle);
        producer.Value(buffer.TextureHandle);
        producer.Value(viewport);
        producer.Value(factor);
        producer.Value(projection);
        producer.Value(view);
        producer.Value(_glCaps);
        var same = producer.Finish() && producer.CanResume(buffer.BrowserBinding);
        if (BrowserPhase != null)
        {
            var kind = flag == 2 ? "ao" : "background";
            BrowserPhase(kind + (same ? "Repeat" : "Changed"), producer.Revision);
        }
        resume = same && (BrowserStaticPasses & flag) != 0 && (BrowserStaticPasses & 8) == 0;
        if (resume) BrowserPhase?.Invoke("passesSaved", 5);
        return producer;
    }
}
#endif
