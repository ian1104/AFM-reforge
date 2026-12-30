using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using AFMReforge.Core;

namespace AFMReforge.App;

/// <summary>
/// The program window: what is switched on, and buttons to open the screen or switch things.
/// Drawn with plain Win32 and GDI+ calls in the colours of the web screen, so the web project
/// needs no desktop framework.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ControlWindow
{
    private const string ClassName = "AFMReforgeControl";
    private const int OpenButton = 100, CaptureButton = 101, AodpButton = 102, StartupButton = 103,
        AlertButton = 104, ExitButton = 105;

    private const int Width = 460, Height = 476;
    // The colours of the web screen (index.html), as 0xRRGGBB.
    private const int Background = 0x0B0D12, Panel = 0x12161E, PanelHover = 0x181D27, Line = 0x28303D,
        TextColor = 0xE7EBF2, Muted = 0x8993A3, Accent = 0x8AA7FF, AccentHover = 0xA3BAFF,
        Good = 0x72D6A1, Warn = 0xE2B96F, Danger = 0xE27B88;
    private static readonly int[] Order =
        { CaptureButton, AodpButton, StartupButton, AlertButton, OpenButton, ExitButton };

    private readonly SettingsStore _settings;
    private readonly RuntimeDiagnosticsState _diagnostics;
    private readonly AlertWatch _alerts;
    private readonly string _url;
    private readonly bool _minimized;
    private readonly Action _stop;
    private readonly WindowProc _procedure;
    private readonly ManualResetEventSlim _ready = new();

    private IntPtr _window;
    private IntPtr _titleFont, _nameFont, _textFont, _smallFont, _buttonFont, _hand, _arrow, _gdiplus;
    private double _scale = 1;
    private View _view = new("", false, "", false, "", false, false, "");
    private int _hover, _focus;

    /// <summary>Everything the window shows; it is redrawn only when this changes.</summary>
    private sealed record View(
        string Capture, bool CaptureOn, string Aodp, bool AodpOn,
        string Startup, bool StartupOn, bool StartupSupported, string Alerts);

    public ControlWindow(
        SettingsStore settings, RuntimeDiagnosticsState diagnostics, AlertWatch alerts,
        string url, bool minimized, Action stop)
    {
        _settings = settings;
        _diagnostics = diagnostics;
        _alerts = alerts;
        _url = url.Split(';')[0];
        _minimized = minimized;
        _stop = stop;
        _procedure = Handle;
    }

    public void Show()
    {
        var thread = new Thread(Run) { IsBackground = true, Name = "control window" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Closes without asking, when the program is stopping anyway.</summary>
    public void Close()
    {
        if (_ready.Wait(TimeSpan.FromSeconds(1)) && _window != IntPtr.Zero)
            PostMessageW(_window, WmStop, IntPtr.Zero, IntPtr.Zero);
    }

    public static void Error(string message) => MessageBoxW(IntPtr.Zero, message, "AFM Reforge", 0x10);

    private void Run()
    {
        try
        {
            Create();
        }
        catch (Exception exception)
        {
            // Without its window the program still works from the browser.
            _diagnostics.MarkError(exception);
            _window = IntPtr.Zero;
        }
        finally
        {
            _ready.Set();
        }
        if (_window == IntPtr.Zero)
        {
            Error("프로그램 창을 만들지 못했습니다. 브라우저에서 " + _url + " 을 여세요.");
            return;
        }

        while (GetMessageW(out var message, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessageW(ref message);
        }
    }

    private int Px(int value) => (int)Math.Round(value * _scale);

    private void Create()
    {
        SetProcessDPIAware();
        var screen = GetDC(IntPtr.Zero);
        _scale = GetDeviceCaps(screen, 88) / 96.0;
        ReleaseDC(IntPtr.Zero, screen);

        var input = new GdiplusInput { Version = 1 };
        GdiplusStartup(out _gdiplus, ref input, IntPtr.Zero);
        _arrow = LoadCursorW(IntPtr.Zero, 32512);
        _hand = LoadCursorW(IntPtr.Zero, 32649);

        var instance = GetModuleHandleW(null);
        var definition = new WindowClass
        {
            Size = (uint)Marshal.SizeOf<WindowClass>(),
            Procedure = Marshal.GetFunctionPointerForDelegate(_procedure),
            Instance = instance,
            Cursor = _arrow,
            Icon = LoadIconW(IntPtr.Zero, 32512),
            Background = CreateSolidBrush(ColorRef(Background)),
            ClassName = ClassName
        };
        if (RegisterClassExW(ref definition) == 0)
            return;

        const uint style = 0x00C00000 | 0x00080000 | 0x00020000; // caption, system menu, minimize
        var size = new Rect { Right = Px(Width), Bottom = Px(Height) };
        AdjustWindowRect(ref size, style, false);
        int width = size.Right - size.Left, height = size.Bottom - size.Top;
        _window = CreateWindowExW(0, ClassName, "AFM Reforge", style,
            Math.Max(0, (GetSystemMetrics(0) - width) / 2), Math.Max(0, (GetSystemMetrics(1) - height) / 2),
            width, height, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        if (_window == IntPtr.Zero)
            return;

        // A dark title bar where Windows supports it; older versions ignore the request.
        var dark = 1;
        DwmSetWindowAttribute(_window, 20, ref dark, sizeof(int));

        IntPtr Font(int pixels, int weight)
            => CreateFontW(-Px(pixels), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, "Malgun Gothic");

        _titleFont = Font(21, 700);
        _nameFont = Font(14, 700);
        _textFont = Font(12, 400);
        _smallFont = Font(11, 400);
        _buttonFont = Font(15, 700);

        Refresh();
        SetTimer(_window, 1, 1000, IntPtr.Zero);
        ShowWindow(_window, _minimized ? 7 : 1);
        UpdateWindow(_window);
    }

    /// <summary>Where each clickable thing is, before scaling.</summary>
    private static (int X, int Y, int Width, int Height) Area(int id) => id switch
    {
        CaptureButton => (374, 105, 44, 24),
        AodpButton => (374, 175, 44, 24),
        StartupButton => (374, 245, 44, 24),
        AlertButton => (362, 312, 56, 30),
        OpenButton => (24, 378, 300, 48),
        ExitButton => (336, 378, 100, 48),
        _ => default
    };

    private bool Enabled(int id) => id != StartupButton || _view.StartupSupported;

    private int HitTest(IntPtr lParam)
    {
        var x = (short)(lParam.ToInt64() & 0xFFFF) / _scale;
        var y = (short)((lParam.ToInt64() >> 16) & 0xFFFF) / _scale;
        return Order.FirstOrDefault(id =>
        {
            var area = Area(id);
            return Enabled(id) && x >= area.X && x < area.X + area.Width && y >= area.Y && y < area.Y + area.Height;
        });
    }

    private void Redraw() => InvalidateRect(_window, IntPtr.Zero, false);

    private void Refresh()
    {
        var now = DateTimeOffset.UtcNow;
        var current = _settings.Current;
        var startup = StartupRegistration.IsEnabled();
        var view = new View(
            ControlPanelStatus.Capture(current.CaptureEnabled, _diagnostics.Snapshot(), now),
            current.CaptureEnabled,
            current.Aodp.Enabled ? $"켜짐 · {current.Aodp.IntervalMinutes}분마다 받아옵니다" : "꺼짐",
            current.Aodp.Enabled,
            !StartupRegistration.Supported ? "설치한 프로그램에서만 사용할 수 있습니다"
                : startup ? "켜짐 · Windows를 켤 때 함께 실행" : "꺼짐",
            startup,
            StartupRegistration.Supported,
            ControlPanelStatus.Alerts(_alerts.Last, now));
        if (view == _view)
            return;
        _view = view;
        Redraw();
    }

    private static int ColorRef(int rgb) => ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | (rgb >> 16);

    private static int Tone(string status)
        => status.StartsWith("오류", StringComparison.Ordinal) ? Danger
            : status.StartsWith("꺼짐", StringComparison.Ordinal) || status.StartsWith("설치", StringComparison.Ordinal) ? Line
            : status.Contains("대기", StringComparison.Ordinal) ? Warn
            : Good;

    private void Paint(IntPtr window)
    {
        var screen = BeginPaint(window, out var paint);
        GetClientRect(window, out var client);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, client.Right, client.Bottom);
        var before = SelectObject(memory, bitmap);
        try
        {
            var brush = CreateSolidBrush(ColorRef(Background));
            FillRect(memory, ref client, brush);
            DeleteObject(brush);
            // Shapes first with GDI+ (smooth edges), then text with GDI (sharp letters).
            PaintShapes(memory);
            PaintText(memory);
            BitBlt(screen, 0, 0, client.Right, client.Bottom, memory, 0, 0, 0x00CC0020);
        }
        finally
        {
            SelectObject(memory, before);
            DeleteObject(bitmap);
            DeleteDC(memory);
            EndPaint(window, ref paint);
        }
    }

    private void PaintShapes(IntPtr context)
    {
        if (GdipCreateFromHDC(context, out var graphics) != 0)
            return;
        GdipSetSmoothingMode(graphics, 4);

        static uint Argb(int rgb) => 0xFF000000u | (uint)rgb;

        void Box(int x, int y, int width, int height, int radius, int fill, int? border = null)
        {
            int left = Px(x), top = Px(y), w = Px(width), h = Px(height), d = Math.Min(Px(radius * 2), h);
            GdipCreatePath(0, out var path);
            GdipAddPathArcI(path, left, top, d, d, 180, 90);
            GdipAddPathArcI(path, left + w - d, top, d, d, 270, 90);
            GdipAddPathArcI(path, left + w - d, top + h - d, d, d, 0, 90);
            GdipAddPathArcI(path, left, top + h - d, d, d, 90, 90);
            GdipClosePathFigure(path);
            GdipCreateSolidFill(Argb(fill), out var solid);
            GdipFillPath(graphics, solid, path);
            GdipDeleteBrush(solid);
            if (border is { } colour)
            {
                GdipCreatePen1(Argb(colour), (float)_scale, 2, out var pen);
                GdipDrawPath(graphics, pen, path);
                GdipDeletePen(pen);
            }
            GdipDeletePath(path);
        }

        void Circle(int x, int y, int size, int fill)
        {
            GdipCreateSolidFill(Argb(fill), out var solid);
            GdipFillEllipseI(graphics, solid, Px(x), Px(y), Px(size), Px(size));
            GdipDeleteBrush(solid);
        }

        // Logo mark.
        Box(24, 22, 42, 42, 11, Accent);

        var rows = new[] { _view.Capture, _view.Aodp, _view.Startup, _view.Alerts };
        for (var i = 0; i < rows.Length; i++)
        {
            var y = 86 + i * 70;
            Box(24, y, 412, 62, 12, Panel, Line);
            Circle(42, y + 17, 9, Tone(rows[i]));
        }

        foreach (var (id, on) in new[]
        {
            (CaptureButton, _view.CaptureOn), (AodpButton, _view.AodpOn), (StartupButton, _view.StartupOn)
        })
        {
            var area = Area(id);
            var fill = !Enabled(id) ? PanelHover : on ? (_hover == id ? AccentHover : Accent) : Line;
            Box(area.X, area.Y, area.Width, area.Height, 12, fill);
            Circle(on ? area.X + 23 : area.X + 3, area.Y + 3, 18, !Enabled(id) ? Line : on ? Background : TextColor);
        }

        var alert = Area(AlertButton);
        Box(alert.X, alert.Y, alert.Width, alert.Height, 8, _hover == AlertButton ? Line : PanelHover, Line);
        var open = Area(OpenButton);
        Box(open.X, open.Y, open.Width, open.Height, 11, _hover == OpenButton ? AccentHover : Accent);
        var exit = Area(ExitButton);
        Box(exit.X, exit.Y, exit.Width, exit.Height, 11, _hover == ExitButton ? PanelHover : Panel, Line);

        // Keyboard focus ring.
        if (_focus != 0)
        {
            var area = Area(_focus);
            GdipCreatePen1(Argb(TextColor), (float)(1.5 * _scale), 2, out var pen);
            GdipDrawRectangleI(graphics, pen, Px(area.X - 3), Px(area.Y - 3), Px(area.Width + 6), Px(area.Height + 6));
            GdipDeletePen(pen);
        }

        GdipDeleteGraphics(graphics);
    }

    private void PaintText(IntPtr context)
    {
        SetBkMode(context, 1);

        void Text(string text, int x, int y, int width, int height, IntPtr font, int colour, bool centre = false)
        {
            SelectObject(context, font);
            SetTextColor(context, ColorRef(colour));
            var area = new Rect { Left = Px(x), Top = Px(y), Right = Px(x + width), Bottom = Px(y + height) };
            // single line, vertically centred, no "&" shortcuts, "…" when too long
            DrawTextW(context, text, -1, ref area, 0x8824u | (centre ? 1u : 0u));
        }

        Text("A", 24, 22, 42, 42, _titleFont, Background, true);
        Text("AFM Reforge", 78, 18, 250, 30, _titleFont, TextColor);
        Text("알비온 온라인 시장 분석기 · " + new Uri(_url).Authority, 78, 46, 360, 20, _textFont, Muted);

        var rows = new[]
        {
            ("게임 시장 수집", _view.Capture), ("AODP 외부 시세", _view.Aodp),
            ("Windows 시작 시 실행", _view.Startup), ("수익 알림", _view.Alerts)
        };
        for (var i = 0; i < rows.Length; i++)
        {
            var y = 86 + i * 70;
            Text(rows[i].Item1, 62, y + 11, 280, 22, _nameFont, TextColor);
            Text(rows[i].Item2, 62, y + 34, 292, 18, _textFont, Muted);
        }

        var alert = Area(AlertButton);
        Text("설정", alert.X, alert.Y, alert.Width, alert.Height, _textFont, TextColor, true);
        var open = Area(OpenButton);
        Text("화면 열기", open.X, open.Y, open.Width, open.Height, _buttonFont, Background, true);
        var exit = Area(ExitButton);
        Text("종료", exit.X, exit.Y, exit.Width, exit.Height, _buttonFont, TextColor, true);
        Text("창을 닫으면 수집과 알림이 멈춥니다. 작게 두려면 최소화하세요.", 24, 440, 412, 20, _smallFont, Muted, true);
    }

    private void Click(int id)
    {
        if (id == 0 || !Enabled(id))
            return;
        var current = _settings.Current;
        switch (id)
        {
            case OpenButton:
                Browser.Open(_url);
                break;
            case AlertButton:
                Browser.Open(_url + "/index.html#settings");
                break;
            case CaptureButton:
                _settings.Save(current with { CaptureEnabled = !current.CaptureEnabled });
                break;
            case AodpButton:
                _settings.Save(current with { Aodp = current.Aodp with { Enabled = !current.Aodp.Enabled } });
                break;
            case StartupButton:
                StartupRegistration.Set(!StartupRegistration.IsEnabled());
                break;
            case ExitButton:
                Ask();
                return;
        }
        Refresh();
    }

    private void Ask()
    {
        if (MessageBoxW(_window, "종료할까요? 게임 수집과 알림이 멈춥니다.", "AFM Reforge", 0x24) == 6)
            DestroyWindow(_window);
    }

    private void Key(int key)
    {
        if (key == 9) // Tab, backwards with Shift
        {
            var step = GetKeyState(0x10) < 0 ? -1 : 1;
            var index = Array.IndexOf(Order, _focus);
            do index = (index + step + Order.Length) % Order.Length;
            while (!Enabled(Order[index]));
            _focus = Order[index];
            Redraw();
        }
        else if (key is 13 or 32) // Enter, Space
        {
            Click(_focus);
        }
    }

    private void Hover(int id)
    {
        if (id == _hover)
            return;
        _hover = id;
        Redraw();
    }

    private IntPtr Handle(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            switch (message)
            {
                case 0x000F: // paint
                    Paint(window);
                    return IntPtr.Zero;
                case 0x0014: // erase background: the whole window is painted at once
                    return 1;
                case 0x0113: // timer
                    Refresh();
                    return IntPtr.Zero;
                case 0x0200: // mouse move
                    var leave = new MouseTracking
                    {
                        Size = (uint)Marshal.SizeOf<MouseTracking>(), Flags = 2, Window = window
                    };
                    TrackMouseEvent(ref leave);
                    Hover(HitTest(lParam));
                    SetCursor(_hover != 0 ? _hand : _arrow);
                    return IntPtr.Zero;
                case 0x02A3: // mouse left the window
                    Hover(0);
                    return IntPtr.Zero;
                case 0x0020 when (lParam.ToInt64() & 0xFFFF) == 1: // cursor over the client area
                    SetCursor(_hover != 0 ? _hand : _arrow);
                    return 1;
                case 0x0202: // left button released
                    _focus = 0;
                    Redraw();
                    Click(HitTest(lParam));
                    return IntPtr.Zero;
                case 0x0100: // key down
                    Key((int)wParam);
                    return IntPtr.Zero;
                case 0x0010: // close
                    Ask();
                    return IntPtr.Zero;
                case WmStop:
                    DestroyWindow(window);
                    return IntPtr.Zero;
                case 0x0002: // destroyed
                    _window = IntPtr.Zero;
                    GdiplusShutdown(_gdiplus);
                    PostQuitMessage(0);
                    _stop();
                    return IntPtr.Zero;
            }
        }
        catch (Exception exception)
        {
            // An exception must not leave a window procedure.
            _diagnostics.MarkError(exception);
            if (message != 0x000F)
                Error("처리하지 못했습니다.\n" + exception.Message);
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    private const uint WmStop = 0x8001;

    private delegate IntPtr WindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Size;
        public uint Style;
        public IntPtr Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        [MarshalAs(UnmanagedType.LPWStr)] public string? MenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string ClassName;
        public IntPtr SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Window;
        public uint Id;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassExW(ref WindowClass definition);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowExW(uint exStyle, string className, string name, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMessageW(out Message message, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref Message message);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DispatchMessageW(ref Message message);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(IntPtr window, string text, string caption, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadCursorW(IntPtr instance, IntPtr name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadIconW(IntPtr instance, IntPtr name);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr window, IntPtr rect, bool erase);
    [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr window, IntPtr id, uint milliseconds, IntPtr callback);
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr context);
    [DllImport("user32.dll")] private static extern bool AdjustWindowRect(ref Rect rect, uint style, bool menu);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr context, int index);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr context, int mode);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut, uint charSet, uint precision, uint clipping, uint quality, uint pitch, string face);

    [StructLayout(LayoutKind.Sequential)]
    private struct PaintInfo
    {
        public IntPtr Context;
        public int Erase;
        public Rect Area;
        public int Restore;
        public int Update;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseTracking
    {
        public uint Size;
        public uint Flags;
        public IntPtr Window;
        public uint HoverTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GdiplusInput
    {
        public uint Version;
        public IntPtr DebugCallback;
        public int SuppressBackgroundThread;
        public int SuppressExternalCodecs;
    }

    [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr window, out PaintInfo paint);
    [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr window, ref PaintInfo paint);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern int FillRect(IntPtr context, ref Rect rect, IntPtr brush);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int DrawTextW(IntPtr context, string text, int count, ref Rect rect, uint format);
    [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref MouseTracking tracking);
    [DllImport("user32.dll")] private static extern IntPtr SetCursor(IntPtr cursor);
    [DllImport("user32.dll")] private static extern short GetKeyState(int key);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr context);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr context, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr context, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr context);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(int colour);
    [DllImport("gdi32.dll")] private static extern int SetTextColor(IntPtr context, int colour);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("gdiplus.dll")] private static extern int GdiplusStartup(out IntPtr token, ref GdiplusInput input, IntPtr output);
    [DllImport("gdiplus.dll")] private static extern void GdiplusShutdown(IntPtr token);
    [DllImport("gdiplus.dll")] private static extern int GdipCreateFromHDC(IntPtr context, out IntPtr graphics);
    [DllImport("gdiplus.dll")] private static extern int GdipDeleteGraphics(IntPtr graphics);
    [DllImport("gdiplus.dll")] private static extern int GdipSetSmoothingMode(IntPtr graphics, int mode);
    [DllImport("gdiplus.dll")] private static extern int GdipCreatePath(int fillMode, out IntPtr path);
    [DllImport("gdiplus.dll")] private static extern int GdipAddPathArcI(IntPtr path, int x, int y, int width, int height, float start, float sweep);
    [DllImport("gdiplus.dll")] private static extern int GdipClosePathFigure(IntPtr path);
    [DllImport("gdiplus.dll")] private static extern int GdipDeletePath(IntPtr path);
    [DllImport("gdiplus.dll")] private static extern int GdipCreateSolidFill(uint colour, out IntPtr brush);
    [DllImport("gdiplus.dll")] private static extern int GdipDeleteBrush(IntPtr brush);
    [DllImport("gdiplus.dll")] private static extern int GdipCreatePen1(uint colour, float width, int unit, out IntPtr pen);
    [DllImport("gdiplus.dll")] private static extern int GdipDeletePen(IntPtr pen);
    [DllImport("gdiplus.dll")] private static extern int GdipFillPath(IntPtr graphics, IntPtr brush, IntPtr path);
    [DllImport("gdiplus.dll")] private static extern int GdipDrawPath(IntPtr graphics, IntPtr pen, IntPtr path);
    [DllImport("gdiplus.dll")] private static extern int GdipDrawRectangleI(IntPtr graphics, IntPtr pen, int x, int y, int width, int height);
    [DllImport("gdiplus.dll")] private static extern int GdipFillEllipseI(IntPtr graphics, IntPtr brush, int x, int y, int size, int height);

}
