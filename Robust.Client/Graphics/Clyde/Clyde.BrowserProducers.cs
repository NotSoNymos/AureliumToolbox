#if FERRITE_BROWSER
using System;
using Robust.Shared.Graphics;
using Robust.Shared.Maths;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    internal int BrowserStaticPasses = 0;
    private readonly BrowserProducerPool _browserProducers = new();
    private BrowserProducer? _browserWriting;
    private IEye? _browserEye;
    private long _browserViewport = -1;
    private Robust.Shared.Map.MapId _browserMap;

    private void ResetBrowserProducers()
    {
        _browserWriting?.Reject();
        _browserWriting = null;
        _browserProducers.Clear();
        _stencilKey?.Reject();
        _browserEye = null;
        _browserViewport = -1;
    }

    private void BeginBrowserProducer(RenderTargetBase target, Color? clear)
    {
        if (_browserWriting != null)
        {
            _browserWriting.Reject();
            _browserWriting = null;
            return;
        }
        if (BrowserPhase == null && (BrowserStaticPasses & 6) == 0 || _currentViewport is not { Eye: { } eye } viewport) return;
        var surface = RtToLoaded(target);
        if (surface.Name is not ("ambient-occlusion-target" or "enlarged-light-copy" or "non-space-grid-stencil")) return;
        if (BrowserPhase == null && (BrowserStaticPasses & (surface.Name switch
            {
                "ambient-occlusion-target" => 2,
                "enlarged-light-copy" => 4,
                _ => 0,
            })) == 0) return;
        if (_browserViewport != viewport.Id || !ReferenceEquals(_browserEye, eye) || _browserMap != eye.Position.MapId)
        {
            ResetBrowserProducers();
            _browserViewport = viewport.Id;
            _browserEye = eye;
            _browserMap = eye.Position.MapId;
        }
        var producer = clear.HasValue
            ? _browserProducers.Rent(target.Handle.Value, _gameTiming.CurFrame)
            : _browserProducers.Find(target.Handle.Value);
        if (producer == null) return;
        if (clear.HasValue)
        {
            producer.Begin(_gameTiming.CurFrame);
            producer.Value(clear.Value);
        }
        else if (!producer.Recording || producer.Frame != _gameTiming.CurFrame ||
                 producer.SourceBinding + 1 != surface.BrowserBinding)
        {
            producer.Reject();
            return;
        }
        producer.SourceBinding = surface.BrowserBinding;
        producer.Value(target.Handle);
        producer.Value(surface.TextureHandle);
        producer.Value(surface.Size);
        producer.Value(surface.ColorFormat);
        producer.Value(surface.IsSrgb);
        producer.Value(surface.FlipY);
        producer.Value(_glCaps);
        producer.Value(_currentMatrixProj);
        producer.Value(_currentMatrixView);
        _browserWriting = producer;
    }

    private void RecordBrowserBatch(BrowserProducer producer)
    {
        // Only the stock white texture and time-independent canvas shader are
        // immutable. A lit or programmable material may change without a new ID.
        foreach (ref var command in _queuedRenderCommands)
        {
            if (command.Type != RenderCommandType.DrawBatch)
            {
                producer.Reject();
                return;
            }
            ref var batch = ref command.DrawBatch;
            var instance = _shaderInstances[batch.ShaderInstance];
            if (batch.TextureId != _stockTextureWhite.TextureId ||
                instance.ShaderHandle != _shaderInstances[_defaultShader.Handle].ShaderHandle ||
                instance.Parameters.Count != 0 || instance.Stencil.Enabled || instance.HasLighting && _lightingReady)
            {
                producer.Reject();
                return;
            }
        }
        producer.Value(_queuedRenderCommands.Count);
        foreach (ref var command in _queuedRenderCommands)
        {
            producer.Value(command.DrawBatch);
            producer.Value(_shaderInstances[command.DrawBatch.ShaderInstance].BlendMode);
        }
        producer.Block(BatchVertexData.AsSpan(0, BatchVertexIndex));
        producer.Block(BatchIndexData.AsSpan(0, BatchIndexIndex));
    }

    private void EndBrowserProducer(RenderTargetBase target)
    {
        var producer = _browserWriting;
        _browserWriting = null;
        if (producer == null) return;
        if (!producer.Recording)
        {
            BrowserPhase?.Invoke("producerRejected", target.Handle.Value);
            return;
        }
        if (RtToLoaded(target).Name == "non-space-grid-stencil")
            ObserveBrowserProducer(producer, "stencil");
    }

    private void ObserveBrowserProducer(BrowserProducer producer, string kind)
    {
        if (!producer.Recording || producer.Frame != _gameTiming.CurFrame) return;
        var hit = producer.Finish();
        BrowserPhase?.Invoke(kind + (hit ? "Repeat" : "Changed"), producer.Revision);
        producer.SavedRevision = producer.Revision;
    }
}
#endif
