namespace VpnOnFocus;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\VpnOnFocus", out var firstInstance);
        ApplicationConfiguration.Initialize();

        if (!firstInstance)
        {
            MessageBox.Show("VpnOnFocus уже работает. Настройки можно открыть из системного трея.",
                "VpnOnFocus", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var application = new TrayApplication();
        Application.Run(application);
    }
}
