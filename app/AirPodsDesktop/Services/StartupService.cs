using Microsoft.Win32;

namespace AirPodsDesktop.Services;

/// <summary>Opt-in startup for this unpackaged desktop application.</summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AirPodsDesktop";

    private static string Executable => Path.Combine(AppContext.BaseDirectory, "AirPodsDesktop.exe");
    private static bool Ours(string? value) =>
        string.Equals(value, $"\"{Executable}\"", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, $"\"{Executable}\" --login", StringComparison.OrdinalIgnoreCase);

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return Ours(key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string);
        }
        catch (Exception error) when (error is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled) => Change(enabled);

    // Return an exact rollback of our change, never of a concurrent installation.
    internal static Action Change(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        var previous = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (previous != null && (!Ours(previous as string) || key.GetValueKind(ValueName) != RegistryValueKind.String))
            throw new IOException("另一份安装正在使用登录启动项，请先在该版本关闭登录启动。");
        if (enabled && !File.Exists(Executable)) throw new IOException("找不到启动程序。");
        string? next = enabled ? $"\"{Executable}\" --login" : null;
        Set(key, next);
        return () =>
        {
            using var current = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (!Equals(current.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames), next))
                throw new IOException("登录启动项已在其他位置更改。");
            Set(current, previous as string);
        };
    }

    private static void Set(RegistryKey key, string? value)
    {
        if (value == null) key.DeleteValue(ValueName, throwOnMissingValue: false);
        else key.SetValue(ValueName, value, RegistryValueKind.String);
    }
}
