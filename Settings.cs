using System.Text.Json;
using System.Text.Json.Serialization;

namespace VpnOnFocus;

internal enum VpnKind { Happ, Windows }

internal enum MatchKind { ExecutableName, ExecutablePath, PackageFamily }

internal sealed record AppRule(string Name, MatchKind Kind, string Value)
{
    public bool Matches(WindowApp app) => StringComparer.OrdinalIgnoreCase.Equals(Value, Kind switch
    {
        MatchKind.ExecutableName => Path.GetFileName(app.ExecutablePath),
        MatchKind.ExecutablePath => app.ExecutablePath,
        MatchKind.PackageFamily => app.PackageFamily,
        _ => null
    });

    public bool SameIdentity(AppRule other) => Kind == other.Kind &&
        StringComparer.OrdinalIgnoreCase.Equals(Value, other.Value);
}

internal sealed record VpnProfile(string Name, string Phonebook)
{
    public override string ToString() => Name;
}

internal sealed record Settings(VpnKind Vpn, VpnProfile? WindowsProfile, AppRule[] Applications)
{
    public bool StartWithWindows { get; init; } = true;
    public AppRule[] DisconnectApplications { get; init; } = [];
    public string[] ConnectDomains { get; init; } = [];
    public string[] DisconnectDomains { get; init; } = [];

    [JsonIgnore]
    public bool HasRules => Applications.Length > 0 || DisconnectApplications.Length > 0 || HasSiteRules;

    [JsonIgnore]
    public bool HasSiteRules => ConnectDomains.Length > 0 || DisconnectDomains.Length > 0;

    public static readonly AppRule[] DefaultApplications =
    [
        new("ChatGPT", MatchKind.ExecutableName, "ChatGPT.exe"),
        new("Happ", MatchKind.ExecutableName, "Happ.exe")
    ];

    public static Settings Default { get; } = new(VpnKind.Happ, null, DefaultApplications);
}

internal static class SettingsFile
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VpnOnFocus");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static Settings? Load()
    {
        try
        {
            using var stream = File.OpenRead(FilePath);
            var settings = JsonSerializer.Deserialize<Settings>(stream, JsonOptions);
            if (settings is null || HasInvalidRules(settings.Applications) || HasInvalidRules(settings.DisconnectApplications) ||
                (settings.Vpn == VpnKind.Windows && (settings.WindowsProfile is not { } profile ||
                    string.IsNullOrWhiteSpace(profile.Name) || string.IsNullOrWhiteSpace(profile.Phonebook))))
            {
                throw new JsonException("В файле настроек отсутствуют обязательные поля.");
            }

            return settings with
            {
                ConnectDomains = LoadDomains(settings.ConnectDomains),
                DisconnectDomains = LoadDomains(settings.DisconnectDomains)
            };
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static bool HasInvalidRules(AppRule[]? rules) => rules is null ||
        rules.Any(rule => rule is null || string.IsNullOrWhiteSpace(rule.Name) || string.IsNullOrWhiteSpace(rule.Value));

    private static string[] LoadDomains(string[]? domains)
    {
        if (domains is null)
            throw new JsonException("В файле настроек отсутствует список сайтов.");

        return domains.Select(address => SiteRules.ReadDomain(address)
            ?? throw new JsonException($"Некорректный адрес сайта: {address}"))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static void Save(Settings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temporaryPath = Path.Combine(DirectoryPath, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, settings, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
