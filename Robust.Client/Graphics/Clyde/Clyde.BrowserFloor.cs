#if FERRITE_BROWSER
using System;
using Robust.Client.Map;
using Robust.Client.Utility;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using SixLabors.ImageSharp.PixelFormats;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    private int _floorBytes;

    private void ReleaseFloor(MapChunkData data)
    {
        if (data.Floor is not { } floor) return;
        _floorBytes -= floor.Width * floor.Height * 4;
        floor.Dispose();
        data.Floor = null;
        data.Atlas = null;
    }

    // Preserve atlas bytes before sRGB decoding. The normal shader samples the live
    // light texture, and edge meshes stay interleaved with their original chunk.
    private bool TryBakeFloor(MapChunkData data, MapChunk chunk, Span<Vertex2D> vertices)
    {
        const int tile = EyeManager.PixelsPerMeter;
        var n = chunk.ChunkSize;
        var size = n * tile;
        if (n is 0 or > 32 || _floorBytes + size * size * 4 > 24 * 1024 * 1024 ||
            _tileDefinitionManager is not ClydeTileDefinitionManager { BrowserTiles: { } atlas })
            return false;

        var source = atlas.GetPixelSpan();
        using var image = new SixLabors.ImageSharp.Image<Rgba32>(size, size);
        var pixels = image.GetPixelSpan();
        for (var x = 0; x < n; x++)
        for (var y = 0; y < n; y++)
        {
            var index = (x * n + y) * 4;
            var uv = vertices[index].TextureCoordinates;
            var end = vertices[index + 2].TextureCoordinates;
            if (vertices[index + 1].TextureCoordinates.Y != uv.Y || end.X <= uv.X || end.Y <= uv.Y)
                return false;
            var left = (int) MathF.Round(uv.X * atlas.Width);
            var top = (int) MathF.Round((1 - end.Y) * atlas.Height);
            if (left < 0 || top < 0 || left + tile > atlas.Width || top + tile > atlas.Height)
                return false;
            for (var row = 0; row < tile; row++)
            {
                var line = source.Slice((top + row) * atlas.Width + left, tile);
                foreach (var pixel in line)
                    if (pixel.A != 255) return false;
                line.CopyTo(pixels.Slice(((n - 1 - y) * tile + row) * size + x * tile, tile));
            }
        }

        data.Floor = LoadTextureFromImage(image, "Browser floor");
        data.Atlas = _tileDefinitionManager.TileTextureAtlas;
        _floorBytes += size * size * 4;
        var origin = chunk.Indices * n;
        vertices[0] = new Vertex2D(origin.X, origin.Y, 0, 0, Color.White);
        vertices[1] = new Vertex2D(origin.X + n, origin.Y, 1, 0, Color.White);
        vertices[2] = new Vertex2D(origin.X + n, origin.Y + n, 1, 1, Color.White);
        vertices[3] = new Vertex2D(origin.X, origin.Y + n, 0, 1, Color.White);
        return true;
    }
}
#endif
