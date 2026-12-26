#if FERRITE_BROWSER
using System;
using Robust.Shared.Graphics;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    private BrowserProducer? _shadowRows;
    private GLShaderProgram? _shadowProgram;

    private int[] _depthPacket = Array.Empty<int>();

    // Always publish the current eye and row assignments, including frames
    // where the GL backend can reuse a previous atlas. Never borrow GL depth.
    private void PublishDepthRows(IEye eye, int count)
    {
        var shadowCount = _lightManager.DrawLighting && _lightManager.DrawShadows ? count : 0;
        var size = checked(6 + shadowCount * 3);
        if (_depthPacket.Length < size)
            Array.Resize(ref _depthPacket, size);
        var words = _depthPacket.AsSpan();
        words[0] = 9;
        words[1] = eye.DrawFov ? 1 : 0;
        words[2] = BitConverter.SingleToInt32Bits(eye.Position.Position.X);
        words[3] = BitConverter.SingleToInt32Bits(eye.Position.Position.Y);
        words[4] = _fovRenderTarget.Size.X;
        words[5] = _hasGLFloatFramebuffers && _currentScissorState == null ? ShadowMapSize : 0;
        var n = 6;
        for (var i = 0; i < shadowCount; i++)
        {
            ref var row = ref _lightsToRenderList[i];
            if (row.ShadowMapIndex < 0) continue;
            words[n++] = row.ShadowMapIndex;
            words[n++] = BitConverter.SingleToInt32Bits(row.Position.X);
            words[n++] = BitConverter.SingleToInt32Bits(row.Position.Y);
        }
        SendPacket(words[..n], default);
    }

    // Both overlap draws share the same eye-dependent depth geometry. Any
    // vertex upload rejects the entire atlas, even if all lights stood still.
    // DrawFov always runs independently, including its front-facing row.
    private bool KeepShadowAtlas(int count)
    {
        if ((BrowserStaticPasses & 32) == 0 || _currentScissorState != null || IsStencilling)
        {
            _shadowRows?.Reject();
            return false;
        }
        var key = _shadowRows ??= new BrowserProducer(16 * 1024);
        if (_shadowProgram != _fovCalculationProgram)
        {
            key.Reject();
            _shadowProgram = _fovCalculationProgram;
        }
        var target = RtToLoaded(_shadowRenderTarget);
        key.Begin(_gameTiming.CurFrame);
        key.Value(target.TextureHandle);
        key.Value(target.Size);
        key.Value(_hasGLFloatFramebuffers);
        key.Value(_lightManager.DrawShadows);
        for (var i = 0; i < count; i++)
        {
            ref var row = ref _lightsToRenderList[i];
            if (row.ShadowMapIndex < 0) continue;
            key.Value(row.ShadowMapIndex);
            key.Value(row.Position);
            key.Value(row.Light.Radius);
        }
        var hit = key.Finish() && key.CanResume(target.BrowserBinding);
        BrowserPhase?.Invoke(hit ? "shadowReuse" : "shadowDraw", count);
        return hit;
    }
}
#endif
