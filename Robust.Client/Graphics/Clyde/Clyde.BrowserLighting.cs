#if FERRITE_BROWSER
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Robust.Shared.Maths;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    // One typed submission per light list. Use the actual cached uniform values
    // (CloseToPercent may have kept a previous value), not raw component fields.
    private const int PointWords = 21;
    private float[] _browserPoints = Array.Empty<float>();
    private bool _browserPointsSupported;

    private void BeginBrowserLights(int count)
    {
        _browserPointsSupported = _enableSoftShadows && count is >= 0 and <= 128 && _currentScissorState == null;
        if (_browserPointsSupported && _browserPoints.Length < count * PointWords)
            Array.Resize(ref _browserPoints, count * PointWords);
    }

    private void RecordBrowserLight(int index, bool masked, Vector2 center, Vector2 extent, float range,
        float energy, Color color, float softness, float falloff, float curve, int shadow)
    {
        if (masked || curve != 0)
            _browserPointsSupported = false;
        if (!_browserPointsSupported)
            return;

        var p = _browserPoints.AsSpan(index * PointWords, PointWords);
        p.Clear();
        p[0] = center.X;
        p[1] = center.Y;
        p[2] = range;
        p[3] = energy;
        var linear = Color.FromSrgb(color);
        MemoryMarshal.Write(MemoryMarshal.AsBytes(p[4..8]), in linear);
        p[8] = softness;
        p[9] = falloff;
        p[10] = curve;
        p[11] = shadow < 0 ? -1 : (shadow + 0.5f) / ShadowTexture.Height;
        // DrawQuadWithVao scales the unit rectangle before translation.
        p[12] = extent.X * 2;
        p[16] = extent.Y * 2;
        p[18] = center.X - extent.X;
        p[19] = center.Y - extent.Y;
        p[20] = 1;
    }

    private void PublishBrowserLights(int count)
    {
        Span<int> packet = stackalloc int[34];
        packet.Clear();
        packet[0] = 11;
        Surface(packet[1..], _currentBoundRenderTarget);
        packet[5] = _browserPointsSupported ? count : -1;
        Put(packet[6..], new ProjViewMatrices(_submittedProjection, _submittedView));
        SendPacket(packet, _browserPointsSupported
            ? MemoryMarshal.AsBytes(_browserPoints.AsSpan(0, count * PointWords)) : default);
    }

    private void PublishBrowserWalls(ReadOnlySpan<Vector2> vertices, ReadOnlySpan<ushort> indices)
    {
        SendPacket([12], MemoryMarshal.AsBytes(vertices), indices);
    }

    private void PublishBrowserBlur(IClydeViewport viewport, RenderTexture target, float factor, BrowserProducer? prefix)
    {
        if (ReferenceEquals(target, viewport.LightRenderTarget))
        {
            SendPacket([14, checked((int) target.Texture.TextureId.Value), BitConverter.SingleToInt32Bits(factor)], default);
            return;
        }
        var source = RtToLoaded(target);
        var ao = source.Name == "ambient-occlusion-target";
        if ((!ao && source.Name != "enlarged-light-copy") || prefix == null || prefix.Vertices.IsEmpty)
            return;
        Span<int> packet = stackalloc int[9];
        packet[0] = ao ? 16 : 13;
        packet[1] = source.Size.X;
        packet[2] = source.Size.Y;
        packet[3] = BitConverter.SingleToInt32Bits(factor);
        prefix.ClearColor.CopyTo(MemoryMarshal.AsBytes(packet[4..8]));
        packet[8] = checked((int) source.TextureHandle.Value);
        SendPacket(packet[..(ao ? 9 : 8)], prefix.Vertices, MemoryMarshal.Cast<byte, ushort>(prefix.Indices));
    }
}
#endif
