#if FERRITE_BROWSER
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Robust.Shared.Graphics;
using Robust.Shared.Maths;
using SixLabors.ImageSharp.PixelFormats;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    // Synchronous borrowing only. The host must consume all three ranges before
    // returning. Never export GL names, CLR references, or unused array tails.
    internal Action<nint, int, nint, int, nint, int>? BrowserPackets = null;
    // True only while a CPU presenter is accepting this render's command list.
    internal Func<bool>? BrowserOwnsBatches = null;
    private int[] _packetWords = Array.Empty<int>();
    private Matrix3x2 _submittedProjection;
    private Matrix3x2 _submittedView;
    private UIBox2i? _submittedClip;
    private int _entityDepth;

    private unsafe void SendPacket(ReadOnlySpan<int> words, ReadOnlySpan<byte> data, ReadOnlySpan<ushort> indices = default)
    {
        fixed (int* header = words)
        fixed (byte* bytes = data)
        fixed (ushort* elements = indices)
            BrowserPackets!((nint) header, words.Length, (nint) bytes, data.Length, (nint) elements, indices.Length);
    }

    private void PublishTexture<T>(ClydeTexture texture, TextureLoadParameters options, ReadOnlySpan<T> data)
        where T : unmanaged
    {
        var sample = options.SampleParameters;
        if (typeof(T) != typeof(Rgba32)) return;
        SendPacket([1, checked((int) texture.TextureId.Value), texture.Size.X, texture.Size.Y,
            options.Srgb ? 1 : 0, sample.Filter ? 1 : 0, (int) sample.WrapMode], MemoryMarshal.AsBytes(data));
    }

    private static void Put<T>(Span<int> words, T value) where T : unmanaged =>
        MemoryMarshal.Write(MemoryMarshal.AsBytes(words), in value);

    private static void Surface(Span<int> words, LoadedRenderTarget target)
    {
        words[0] = checked((int) target.TextureHandle.Value);
        words[1] = target.Size.X;
        words[2] = target.Size.Y;
        words[3] = (target.FlipY ? 1 : 0) | (target.IsSrgb ? 2 : 0) | (target.IsWindow ? 4 : 0);
    }

    private void PublishBatch()
    {
        // Queue-time matrices already describe the END of this flush. Start
        // with submitted state and carry the ordered changes in the stream.
        const int stride = 24;
        var count = _queuedRenderCommands.Count;
        if (count == 0) return;
        if (Unsafe.SizeOf<Vertex2D>() != 40) throw new InvalidOperationException("Unsupported CPU vertex format");
        var length = checked((count + 1) * stride);
        if (_packetWords.Length < length) Array.Resize(ref _packetWords, length * 2);
        var words = _packetWords.AsSpan(0, length);
        words.Clear();
        // Both targets are rendered inside DrawEntities, but neither is a
        // sprite span. The AO mesh is sent at blur time with its filter radius.
        words[0] = _currentBoundRenderTarget.Name switch
        {
            "non-space-grid-stencil" => 17,
            "GasTileVacuumOverlay-blur" => 19,
            "ambient-occlusion-target" => 18,
            _ => 4,
        };
        Surface(words[1..], _currentBoundRenderTarget);
        words[5] = _entityDepth > 0 && _currentViewport is { } vp ? checked((int) vp.RenderTarget.Texture.TextureId.Value) : 0;
        Put(words[6..], _submittedProjection);
        Put(words[12..], _submittedView);
        if (_submittedClip is { } clip)
        {
            words[18] = 1;
            Put(words[19..], clip);
        }
        words[23] = _lightingReady && _currentViewport != null ? checked((int) _currentViewport.LightRenderTarget.Texture.TextureId.Value) : 0;
        for (var i = 0; i < count; i++)
        {
            ref var command = ref _queuedRenderCommands[i];
            var record = words.Slice((i + 1) * stride, stride);
            switch (command.Type)
            {
                case RenderCommandType.DrawBatch:
                    WriteDraw(record, command.DrawBatch);
                    break;
                case RenderCommandType.ProjViewMatrix:
                    record[0] = 2;
                    Put(record[1..], command.ProjView.ProjMatrix);
                    Put(record[7..], command.ProjView.ViewMatrix);
                    break;
                case RenderCommandType.Viewport:
                    record[0] = 3;
                    Put(record[1..], command.Viewport.Viewport);
                    break;
                case RenderCommandType.Scissor:
                    record[0] = 4;
                    if (command.Scissor.EnableScissor)
                    {
                        record[1] = 1;
                        Put(record[2..], command.Scissor.Scissor);
                    }
                    break;
                case RenderCommandType.RenderTarget:
                    record[0] = 5;
                    Surface(record[1..], _renderTargets[command.RenderTarget.RenderTarget]);
                    break;
                case RenderCommandType.Clear:
                    record[0] = 6;
                    Put(record[1..], command.Clear.Color);
                    record[5] = command.Clear.Stencil;
                    record[6] = (int) command.Clear.Mask;
                    break;
                default:
                    throw new InvalidOperationException("Unsupported CPU command");
            }
        }
        SendPacket(words, MemoryMarshal.AsBytes(BatchVertexData.AsSpan(0, BatchVertexIndex)), BatchIndexData.AsSpan(0, BatchIndexIndex));
    }

    private void WriteDraw(Span<int> words, in RenderCommandDrawBatch draw)
    {
        var instance = _shaderInstances[draw.ShaderInstance];
        words[0] = 1;
        words[1] = checked((int) draw.TextureId.Value);
        words[2] = draw.StartIndex;
        words[3] = draw.Count;
        words[4] = checked((int) draw.ShaderInstance.Value);
        words[5] = (int) instance.BlendMode;
        words[6] = (int) draw.PrimitiveType | (draw.Indexed ? 256 : 0) | (instance.Stencil.Enabled ? 512 : 0) |
            (instance.HasLighting ? 1024 : 0);
        Put(words[7..], draw.ModelMatrix);
        Put(words[13..], draw.ScreenUvRect);
        if (instance.ShaderHandle == _shaderInstances[_defaultShader.Handle].ShaderHandle && instance.Parameters.Count == 0)
        {
            words[17] = 1;
        }
        else if (_loadedShaders[instance.ShaderHandle].Name == "/Textures/Shaders/displacement.swsl" &&
                 // Duplicated stock instances carry the prototype's explicit scale.
                 // The CPU sampler only implements the 127-texel displacement range.
                 instance.Parameters.Count == 3 &&
                 instance.Parameters.TryGetValue("displacementSize", out var scale) && scale is 127f &&
                 instance.Parameters.TryGetValue("displacementMap", out var map) && map is ClydeTexture texture &&
                 instance.Parameters.TryGetValue("displacementUV", out var uv) && uv is Vector4 rect)
        {
            words[17] = 2;
            words[18] = checked((int) texture.TextureId.Value);
            Put(words[19..], rect);
        }
        else if (draw.TextureId == _stockTextureWhite.TextureId && !instance.Stencil.Enabled &&
                 _loadedShaders[instance.ShaderHandle].Name == "/Textures/Shaders/cooldown.swsl" &&
                 instance.Parameters.Count == 1 && instance.Parameters.TryGetValue("progress", out var value) &&
                 value is float progress and >= -1f and <= 1f)
        {
            words[17] = 6;
            words[18] = BitConverter.SingleToInt32Bits(progress);
        }
        else if (!instance.Stencil.Enabled && ScreenBufferTexture != null &&
                 _loadedShaders[instance.ShaderHandle].Name == "/Textures/Shaders/vacuum_desaturation.swsl" &&
                 instance.Parameters.Count == 2 &&
                 instance.Parameters.TryGetValue("SCREEN_TEXTURE", out var screen) && ReferenceEquals(screen, ScreenBufferTexture) &&
                 instance.Parameters.TryGetValue("intensity", out var amount) && amount is float intensity and >= 0f and <= 1f)
        {
            words[17] = 7;
            words[18] = BitConverter.SingleToInt32Bits(intensity);
        }
        else if (instance.BlendMode == ShaderBlendMode.Premultiplied && !instance.Stencil.Enabled &&
                 _loadedShaders[instance.ShaderHandle].Name == "/Textures/Shaders/outline.swsl" &&
                 IsBrowserSelectionOutline(instance))
        {
            words[17] = 5;
        }
        if (draw.TextureId == _stockTextureWhite.TextureId)
            words[23] = 1;
        var stencil = instance.Stencil;
        if (stencil is { Enabled: true, Ref: 1, WriteMask: -1, ReadMask: -1 } && instance.Parameters.Count == 0)
        {
            if (stencil is { Func: StencilFunc.Always, Op: StencilOp.Replace } &&
                _loadedShaders[instance.ShaderHandle].Name == "/Textures/Shaders/stencil_mask.swsl")
                words[17] = 3;
            else if (words[17] == 1 && stencil is { Func: StencilFunc.Equal, Op: StencilOp.Keep })
                words[17] = 4;
        }
        // Material zero always ends the supported span.
    }

    // Only the captured, light-dependent SelectionOutline variant. A custom
    // color, zoom, fullbright or in-range shader requires another material.
    private static bool IsBrowserSelectionOutline(LoadedShaderInstance instance)
    {
        var p = instance.Parameters;
        return p.Count == 5 &&
               p.TryGetValue("outline_color", out var tint) && tint is Color { R: 1f, G: 0f, B: 0f, A: 1f / 3f } &&
               p.TryGetValue("outline_width", out var width) && width is 2f &&
               p.TryGetValue("light_gamma", out var gamma) && gamma is 1.5f &&
               p.TryGetValue("light_boost", out var boost) && boost is 2f &&
               p.TryGetValue("light_whitepoint", out var white) && white is 48f;
    }
}
#endif
