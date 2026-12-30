using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using AFMReforge.Core;

namespace AFMReforge.App;

/// <summary>
/// The program window: what is switched on, and buttons to open the screen or switch things.
/// Plain Win32 calls, so the web project needs no desktop framework.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ControlWindow
{
    private const string ClassName = "AFMReforgeControl";
    private const int OpenButton = 100, CaptureButton = 101, AodpButton = 102, StartupButton = 103,
        AlertButton = 104, ExitButton = 105;

    private readonly SettingsStore _settings;
    private readonly RuntimeDiagnosticsState _diagnostics;
    private readonly AlertWatch _alerts;
    private readonly string _url;
    private readonly bool _minimized;
    private readonly Action _stop;
    private readonly WindowProc _procedure;
    private readonly Dictionary<IntPtr, string> _texts = new();
    private readonly ManualResetEventSlim _ready = new();

    private IntPtr _window;
    private IntPtr _captureText, _aodpText, _alertText, _startupText;
    private IntPtr _captureButton, _aodpButton, _startupButton;
    private IntPtr _font, _titleFont;
    private double _scale = 1;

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
            if (IsDialogMessageW(_window, ref message))
                continue;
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

        var instance = GetModuleHandleW(null);
        var definition = new WindowClass
        {
            Size = (uint)Marshal.SizeOf<WindowClass>(),
            Procedure = Marshal.GetFunctionPointerForDelegate(_procedure),
            Instance = instance,
            Cursor = LoadCursorW(IntPtr.Zero, 32512),
            Icon = LoadIconW(IntPtr.Zero, 32512),
            Background = 6, // white window colour
            ClassName = ClassName
        };
        if (RegisterClassExW(ref definition) == 0)
            return;

        const uint style = 0x00C00000 | 0x00080000 | 0x00020000; // caption, system menu, minimize
        var size = new Rect { Right = Px(520), Bottom = Px(330) };
        AdjustWindowRect(ref size, style, false);
        int width = size.Right - size.Left, height = size.Bottom - size.Top;
        _window = CreateWindowExW(0, ClassName, "AFM Reforge", style,
            Math.Max(0, (GetSystemMetrics(0) - width) / 2), Math.Max(0, (GetSystemMetrics(1) - height) / 2),
            width, height, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        if (_window == IntPtr.Zero)
            return;

        _font = CreateFontW(-Px(14), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Malgun Gothic");
        _titleFont = CreateFontW(-Px(22), 0, 0, 0, 700, 0, 0, 0, 1, 0, 0, 5, 0, "Malgun Gothic");

        Label("AFM Reforge", 20, 14, 300, 32, _titleFont);
        Label("실행 중 · " + _url, 20, 48, 480, 22, _font);

        IntPtr Row(string name, int y)
        {
            Label(name, 20, y + 5, 100, 22, _font);
            return Label("", 124, y + 5, 270, 22, _font);
        }

        _captureText = Row("게임 수집", 82);
        _captureButton = Button("", CaptureButton, 400, 82, 100, 30);
        _aodpText = Row("AODP 시세", 120);
        _aodpButton = Button("", AodpButton, 400, 120, 100, 30);
        _startupText = Row("자동 실행", 158);
        _startupButton = Button("", StartupButton, 400, 158, 100, 30);
        _alertText = Row("수익 알림", 196);
        Button("알림 설정", AlertButton, 400, 196, 100, 30);

        Button("화면 열기", OpenButton, 20, 244, 370, 44, true);
        Button("종료", ExitButton, 400, 244, 100, 44);
        Label("창을 닫으면 수집과 알림이 멈춥니다. 작게 두려면 최소화하세요.", 20, 300, 480, 22, _font);

        Refresh();
        SetTimer(_window, 1, 1000, IntPtr.Zero);
        ShowWindow(_window, _minimized ? 7 : 1);
        UpdateWindow(_window);
    }

    private IntPtr Child(string type, string text, uint style, int id, int x, int y, int width, int height, IntPtr font)
    {
        var child = CreateWindowExW(0, type, text, 0x50000000 | style, // child, visible
            Px(x), Px(y), Px(width), Px(height), _window, id, GetModuleHandleW(null), IntPtr.Zero);
        SendMessageW(child, 0x30, font, 1);
        return child;
    }

    private IntPtr Label(string text, int x, int y, int width, int height, IntPtr font)
        => Child("STATIC", text, 0x4000 /* end ellipsis */, 0, x, y, width, height, font);

    private IntPtr Button(string text, int id, int x, int y, int width, int height, bool primary = false)
        => Child("BUTTON", text, 0x00010000u | (primary ? 1u : 0u), id, x, y, width, height, _font);

    private void Set(IntPtr control, string text)
    {
        // Rewriting unchanged text every second would make it flicker.
        if (_texts.TryGetValue(control, out var before) && before == text)
            return;
        _texts[control] = text;
        SetWindowTextW(control, text);
        InvalidateRect(_window, IntPtr.Zero, true);
    }

    private void Refresh()
    {
        var now = DateTimeOffset.UtcNow;
        var current = _settings.Current;
        var startup = StartupRegistration.IsEnabled();

        Set(_captureText, ControlPanelStatus.Capture(current.CaptureEnabled, _diagnostics.Snapshot(), now));
        Set(_captureButton, current.CaptureEnabled ? "끄기" : "켜기");
        Set(_aodpText, current.Aodp.Enabled ? $"켜짐 · {current.Aodp.IntervalMinutes}분마다" : "꺼짐");
        Set(_aodpButton, current.Aodp.Enabled ? "끄기" : "켜기");
        Set(_startupText, !StartupRegistration.Supported ? "사용할 수 없음"
            : startup ? "켜짐 · Windows를 켤 때 함께 실행" : "꺼짐");
        Set(_startupButton, startup ? "끄기" : "켜기");
        EnableWindow(_startupButton, StartupRegistration.Supported);
        Set(_alertText, ControlPanelStatus.Alerts(_alerts.Last, now));
    }

    private void Click(int id)
    {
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
            case 2: // Esc
                if (id == ExitButton)
                    Ask();
                return;
            default:
                return;
        }
        Refresh();
    }

    private void Ask()
    {
        if (MessageBoxW(_window, "종료할까요? 게임 수집과 알림이 멈춥니다.", "AFM Reforge", 0x24) == 6)
            DestroyWindow(_window);
    }

    private IntPtr Handle(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            switch (message)
            {
                case 0x0111: // command
                    Click((int)(wParam.ToInt64() & 0xFFFF));
                    return IntPtr.Zero;
                case 0x0113: // timer
                    Refresh();
                    return IntPtr.Zero;
                case 0x0138: // static colour: white background behind the text
                    SetBkMode(wParam, 1);
                    return GetStockObject(0);
                case 0x0010: // close
                    Ask();
                    return IntPtr.Zero;
                case WmStop:
                    DestroyWindow(window);
                    return IntPtr.Zero;
                case 0x0002: // destroyed
                    _window = IntPtr.Zero;
                    PostQuitMessage(0);
                    _stop();
                    return IntPtr.Zero;
            }
        }
        catch (Exception exception)
        {
            // An exception must not leave a window procedure.
            _diagnostics.MarkError(exception);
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
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool IsDialogMessageW(IntPtr window, ref Message message);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetWindowTextW(IntPtr window, string text);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(IntPtr window, string text, string caption, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadCursorW(IntPtr instance, IntPtr name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadIconW(IntPtr instance, IntPtr name);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr window, bool enable);
    [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr window, IntPtr rect, bool erase);
    [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr window, IntPtr id, uint milliseconds, IntPtr callback);
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr context);
    [DllImport("user32.dll")] private static extern bool AdjustWindowRect(ref Rect rect, uint style, bool menu);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr context, int index);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr context, int mode);
    [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int index);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut, uint charSet, uint precision, uint clipping, uint quality, uint pitch, string face);
}
