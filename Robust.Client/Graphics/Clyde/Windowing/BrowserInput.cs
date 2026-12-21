using System;
using System.Numerics;
using Robust.Client.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    // Feed the same dispatch queue as SDL. Called on the browser thread before ProcessInput.
    internal void BrowserEvent(string kind, string value, int flags, float x, float y)
    {
        if (_windowing is not BrowserWindow browser || _mainWindow is not { } window)
            throw new InvalidOperationException();
        switch (kind)
        {
            case "layout":
                // Like SDL, notify listeners via the queue after the map has been replaced.
                browser.KeyNames.Clear();
                SendInputModeChanged();
                break;
            case "label":
                if (Enum.TryParse<Keyboard.Key>(value, out var code) && Enum.IsDefined(code) &&
                    code != Keyboard.Key.Unknown && System.Text.Rune.TryCreate(flags, out var rune) &&
                    !System.Text.Rune.IsControl(rune))
                    browser.KeyNames[code] = rune.ToString();
                break;
            case "size":
                var old = window.FramebufferSize;
                var size = new Vector2i((int)x, (int)y);
                if (x > 0 && y > 0 && size != old)
                {
                    window.WindowSize = window.FramebufferSize = size;
                    SendWindowResized(window, old);
                }
                break;
            case "focus":
                window.IsFocused = flags != 0;
                SendWindowFocus(new WindowFocusedEventArgs(window.IsFocused, window.Handle));
                break;
            case "move":
                var pos = new Vector2(x, y);
                var delta = pos - window.LastMousePos;
                window.LastMousePos = pos;
                SendMouseMove(new MouseMoveEventArgs(delta, new ScreenCoordinates(pos, window.Id)));
                break;
            case "wheel":
                SendScroll(new MouseWheelEventArgs(new Vector2(x, y), new ScreenCoordinates(window.LastMousePos, window.Id)));
                break;
            case "text":
                SendText(new TextEnteredEventArgs(value));
                break;
            case "down":
            case "up":
                if (!Enum.TryParse<Keyboard.Key>(value, out var key) || key == Keyboard.Key.Unknown || !Enum.IsDefined(key))
                    return;
                var ev = new KeyEventArgs(key, (flags & 16) != 0, (flags & 1) != 0, (flags & 2) != 0,
                    (flags & 4) != 0, (flags & 8) != 0, 0, 0, (flags & 32) != 0);
                if (kind == "down") SendKeyDown(ev);
                else SendKeyUp(ev);
                break;
        }
    }
}
