using System.Security;
using Microsoft.Win32;

namespace VpnOnFocus;

internal static class WindowsStartup
{
    public const string Argument = "--startup";
    public const string UninstallArgument = "--remove-installed-startup";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "VpnOnFocus";

    public static string? Apply(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                key?.DeleteValue(ValueName, throwOnMissingValue: false);
                return null;
            }

            var command = StartupCommand();
            if (command.Length > 260)
                return "Не удалось настроить автозапуск. Путь к приложению слишком длинный.";

            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (!string.Equals(run.GetValue(ValueName) as string, command, StringComparison.OrdinalIgnoreCase))
                run.SetValue(ValueName, command, RegistryValueKind.String);

            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            return $"Не удалось настроить автозапуск. {error.Message}";
        }
    }

    public static bool RemoveInstalledRegistration()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (string.Equals(run?.GetValue(ValueName) as string, StartupCommand(), StringComparison.OrdinalIgnoreCase))
                run?.DeleteValue(ValueName, throwOnMissingValue: false);

            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }

    private static string StartupCommand()
    {
        var executable = Environment.ProcessPath
            ?? throw new IOException("Не удалось определить путь к приложению.");
        return string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase)
            ? $"\"{executable}\" \"{typeof(WindowsStartup).Assembly.Location}\" {Argument}"
            : $"\"{executable}\" {Argument}";
    }
}
