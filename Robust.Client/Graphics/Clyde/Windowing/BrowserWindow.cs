using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Robust.Client.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Robust.Client.Graphics.Clyde;

internal partial class Clyde
{
    // One WebGL2 drawing surface. The browser owns presentation and the event loop.
    private sealed class BrowserWindow(Clyde clyde) : IWindowingImpl
    {
        [DllImport("clyde")] private static extern int clyde_open(out int width, out int height);
        [DllImport("clyde")] private static extern unsafe void* clyde_proc(string name);
        [DllImport("clyde")] private static extern void clyde_close();

        private sealed class CanvasReg : WindowReg;
        private sealed class Cursor : ICursor { public void Dispose() { } }
        private MonitorHandle _display = default!;
        private string _clipboard = "";

        public bool Init()
        {
            if (clyde_open(out var width, out var height) == 0)
                throw new InvalidOperationException("WebGL 2 is unavailable on the game canvas");
            _display = new MonitorHandle(1, "Browser", new(width, height), 60, []);
            clyde._monitorHandles.Add(1, _display);
            clyde._primaryMonitorId = 1;
            return true;
        }

        public (WindowReg?, string?) WindowCreate(GLContextSpec? spec, WindowCreateParameters parameters,
            WindowReg? share, WindowReg? owner)
        {
            if (!parameters.Main || spec?.OpenGLVersion != RendererOpenGLVersion.GLES3)
                return (null, "WebGL 2 requires a single GLES3 window");
            var reg = new CanvasReg
            {
                Id = WindowId.Main, WindowScale = Vector2.One, PixelRatio = Vector2.One,
                WindowSize = _display.Size, FramebufferSize = _display.Size, IsFocused = true
            };
            reg.Handle = new WindowHandle(clyde, reg);
            clyde._currentHoveredWindow = reg;
            return (reg, null);
        }

        public unsafe void* GLGetProcAddress(string procName) => clyde_proc(procName);
        public void Shutdown() => clyde_close();
        public void RunOnWindowThread(Action action) => action();
        public string GetDescription() => "Browser / WebGL 2";
        public IClydeMonitor WindowGetMonitor(WindowReg window) => _display;
        public void WindowSetTitle(WindowReg window, string title) => window.Title = title;
        public void WindowSetVisible(WindowReg window, bool visible) => window.IsVisible = visible;
        public Task<string> ClipboardGetText(WindowReg window) => Task.FromResult(_clipboard);
        public void ClipboardSetText(WindowReg window, string text) => _clipboard = text;
        public readonly Dictionary<Keyboard.Key, string> KeyNames = new();

        public string? KeyGetName(Keyboard.Key key)
        {
            if (KeyNames.TryGetValue(key, out var label))
                return label;

            return key switch
            {
                Keyboard.Key.Unknown => null,
                >= Keyboard.Key.Num0 and <= Keyboard.Key.Num9 => ((int) key - (int) Keyboard.Key.Num0).ToString(),
                _ => key.ToString()
            };
        }
        public ICursor CursorGetStandard(StandardCursorShape shape) => new Cursor();
        public ICursor CursorCreate(Image<Rgba32> image, Vector2i hotSpot) => new Cursor();
        public uint? WindowGetX11Id(WindowReg window) => null;
        public nint? WindowGetX11Display(WindowReg window) => null;
        public nint? WindowGetWin32Window(WindowReg window) => null;
        public void EnterWindowLoop() => throw new NotSupportedException();
        public void TerminateWindowLoop() { }
        public void PollEvents() { }
        public void ProcessEvents(bool single = false) { }
        public void FlushDispose() { }
        public void GLMakeContextCurrent(WindowReg? reg) { }
        public void GLSwapInterval(WindowReg reg, int interval) { }
        public void WindowSwapBuffers(WindowReg window) { }
        public void UpdateMainWindowMode() { }
        public void WindowDestroy(WindowReg reg) { }
        public void WindowMaximize(WindowReg window) { }
        public void WindowSetMonitor(WindowReg window, IClydeMonitor monitor) { }
        public void WindowSetSize(WindowReg window, Vector2i size) { }
        public void WindowSetRelativeMouseMode(WindowReg window, bool enabled) { }
        public void WindowRequestAttention(WindowReg window) { }
        public void WindowSetProgress(WindowReg reg, WindowProgressState state, float value) { }
        public void TextInputSetRect(WindowReg reg, UIBox2i rect, int cursor) { }
        public void TextInputStart(WindowReg reg) { }
        public void TextInputStop(WindowReg reg) { }
        public void CursorSet(WindowReg window, ICursor? cursor) { }
    }
}
