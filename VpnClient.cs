using System.Diagnostics;
using System.Text;

namespace VpnOnFocus;

internal enum VpnAction { Connect, Disconnect }

internal static class VpnClient
{
    public static async Task<string> ApplyAsync(Settings settings, VpnAction action, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var disconnect = action == VpnAction.Disconnect;
        if (settings.Vpn == VpnKind.Happ)
        {
            var link = disconnect ? "happ://disconnect" : "happ://connect";
            using var request = Process.Start(new ProcessStartInfo(link)
            {
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            return disconnect ? "Команда отключения отправлена в Happ" : "Команда подключения отправлена в Happ";
        }

        var profile = settings.WindowsProfile!;
        var executable = disconnect ? "rasphone.exe" : "rasdial.exe";
        var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, executable))
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        if (disconnect)
        {
            startInfo.ArgumentList.Add("-f");
            startInfo.ArgumentList.Add(profile.Phonebook);
            startInfo.ArgumentList.Add("-h");
            startInfo.ArgumentList.Add(profile.Name);
        }
        else
        {
            startInfo.ArgumentList.Add(profile.Name);
            startInfo.ArgumentList.Add($"/phonebook:{profile.Phonebook}");
        }

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Не удалось запустить {executable}.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }

            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException("VPN Windows не ответил за две минуты.");
        }

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"VPN Windows вернул код {process.ExitCode}.");

        return disconnect
            ? $"Команда отключения VPN Windows выполнена ({profile.Name})"
            : $"VPN Windows подключён ({profile.Name})";
    }

    public static IReadOnlyList<VpnProfile> ReadWindowsProfiles()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var profiles = new List<VpnProfile>();
        foreach (var folder in new[] { Environment.SpecialFolder.ApplicationData,
                     Environment.SpecialFolder.CommonApplicationData })
        {
            var phonebook = Path.Combine(Environment.GetFolderPath(folder), @"Microsoft\Network\Connections\Pbk\rasphone.pbk");
            if (!File.Exists(phonebook))
                continue;

            using var reader = new StreamReader(phonebook, Encoding.GetEncoding(0), detectEncodingFromByteOrderMarks: true);
            ReadProfiles(reader, phonebook, profiles);
        }

        return profiles.OrderBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static void ReadProfiles(StreamReader reader, string phonebook, List<VpnProfile> profiles)
    {
        string? name = null;
        while (reader.ReadLine() is { } rawLine)
        {
            var line = rawLine.Trim();
            if (line.Length > 2 && line[0] == '[' && line[^1] == ']')
                name = line[1..^1];
            else if (name is not null && line == "Type=2")
            {
                profiles.Add(new VpnProfile(name, phonebook));
                name = null;
            }
        }
    }
}
