using System.Text.Json;

namespace VpnOnFocus;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains(WindowsStartup.UninstallArgument, StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = WindowsStartup.RemoveInstalledRegistration() ? 0 : 1;
            return;
        }

        var startInTray = args.Contains(WindowsStartup.Argument, StringComparer.OrdinalIgnoreCase);
        using var instance = new Mutex(true, @"Local\VpnOnFocus", out var firstInstance);
        ApplicationConfiguration.Initialize();

        if (!firstInstance)
        {
            if (!startInTray)
            {
                MessageBox.Show("VpnOnFocus уже работает. Настройки можно открыть из системного трея.",
                    "VpnOnFocus", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            return;
        }

        Settings? settings = null;
        string? loadError = null;
        try
        {
            settings = SettingsFile.Load();
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            loadError = $"Не удалось загрузить настройки. {error.Message}";
        }

        if (startInTray && settings is { StartWithWindows: false })
            return;

        using var application = new TrayApplication(startInTray, settings, loadError);
        Application.Run(application);
    }
}
