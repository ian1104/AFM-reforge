using Microsoft.Win32;

namespace AFMReforge.App;

/// <summary>"Start with Windows" for the current user only; no administrator rights are used.</summary>
public static class StartupRegistration
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "AFM Reforge";

    public static bool Supported => OperatingSystem.IsWindows()
        && Environment.ProcessPath?.EndsWith("AFMReforge.App.exe", StringComparison.OrdinalIgnoreCase) == true;

    public static bool IsEnabled()
    {
        if (!OperatingSystem.IsWindows()) return false;
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        return key?.GetValue(Name) is string value
            && (value.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("\"" + Environment.ProcessPath + "\"", StringComparison.OrdinalIgnoreCase));
    }

    public static void Set(bool enabled)
    {
        if (!OperatingSystem.IsWindows() || !Supported) return;
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (enabled)
            key.SetValue(Name, "\"" + Environment.ProcessPath + "\" --minimized");
        else
            key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
