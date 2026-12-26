#if FERRITE_BROWSER
namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    private BrowserProducer? _shadowRows;
    private GLShaderProgram? _shadowProgram;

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
