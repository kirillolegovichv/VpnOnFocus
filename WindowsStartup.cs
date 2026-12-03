using System.Security;
using Microsoft.Win32;

namespace VpnOnFocus;

internal static class WindowsStartup
{
    public const string Argument = "--startup";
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

            var executable = Environment.ProcessPath
                ?? throw new IOException("Не удалось определить путь к приложению.");
            var command = $"\"{executable}\" {Argument}";
            if (string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
                command = $"\"{executable}\" \"{typeof(WindowsStartup).Assembly.Location}\" {Argument}";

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
}
