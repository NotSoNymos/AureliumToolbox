#if FERRITE_BROWSER
using System;
using System.Collections.Generic;
using Robust.Client.Graphics;
using Robust.Client.Graphics.Clyde;
using Robust.Shared;
using Robust.Shared.Maths;
using SixLabors.ImageSharp.PixelFormats;

namespace Robust.Client.ResourceManagement;

internal sealed partial class ResourceCache
{
    // Browser loads RSIs on demand. Share pages without decoding every RSI at startup or moving
    // frames that already have live AtlasTexture references. Only the current page accepts writes.
    private readonly List<OwnedTexture> _browserPages = new();
    private int _pageX;
    private int _pageY;
    private int _rowHeight;

    internal bool TryPackBrowserRsi(ref RSIResource.LoadStepData data)
    {
        if (_clyde is ClydeHeadless || !ShouldMetaAtlas(data))
            return false;

        // WebGL 2 guarantees at least 2048. Larger, unusual sheets keep their own texture.
        var size = Math.Min(2048, _configurationManager.GetCVar(CVars.ResRSIAtlasSize));
        var sheet = data.AtlasSheet;
        if (sheet.Width > size || sheet.Height > size)
            return false;

        if (_pageX + sheet.Width > size)
        {
            _pageY += _rowHeight;
            _pageX = _rowHeight = 0;
        }
        if (_browserPages.Count == 0 || _browserPages[^1].Size.X != size || _pageY + sheet.Height > size)
        {
            _browserPages.Add(_clyde.CreateBlankTexture<Rgba32>(new Vector2i(size, size),
                $"Browser RSI page {_browserPages.Count}", data.LoadParameters));
            _pageX = _pageY = _rowHeight = 0;
        }

        var page = _browserPages[^1];
        data.AtlasOffset = new Vector2i(_pageX, _pageY);
        page.SetSubImage(data.AtlasOffset, sheet);
        data.AtlasTexture = page;
        _pageX += sheet.Width;
        _rowHeight = Math.Max(_rowHeight, sheet.Height);
        return true;
    }
}
#endif
