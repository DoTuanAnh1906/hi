using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ExacodePowerToys.Services;

/// <summary>
/// App settings, persisted to %APPDATA%\ExacodePowerToys\config.json.
/// The API key can also come from the EXACODE_API_KEY env var (which wins).
/// </summary>
public class AppConfig
{
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "http://exacode-chat.lge.com/v1";
    public string Model { get; set; } = "Chat-EXACODE-A";
    public Dictionary<string, string> Headers { get; set; } = new()
    {
        ["X-Title"] = "EXACODE SWE(API)",
        ["X-Model"] = "Chat-EXACODE-A",
    };
    public string Hotkey { get; set; } = "ctrl+alt+c";
    public int MaxTokens { get; set; } = 600;
    public double Temperature { get; set; } = 0.2;
    public Dictionary<string, bool> Variants { get; set; } = new()
    {
        ["grammar"] = true,
        ["technical"] = true,
        ["natural"] = true,
    };
    public bool LaunchAtStartup { get; set; }
    public bool AutoCopyFirst { get; set; }
    public string Theme { get; set; } = "system";  // system | light | dark

    [JsonIgnore] public bool KeyFromEnv { get; private set; }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string ConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name);

    public static string ConfigPath => Path.Combine(ConfigDir, "config.json");

    // One-time carry-over from the app's former name so existing users keep their saved
    // key/settings after the rename. Safe to delete once no ExacodeQuickRevise installs remain.
    private const string LegacyName = "ExacodeQuickRevise";

    private static void MigrateLegacyConfig()
    {
        try
        {
            if (File.Exists(ConfigPath)) return;  // already have a config under the new name
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var legacy = Path.Combine(appData, LegacyName, "config.json");
            if (!File.Exists(legacy)) return;
            Directory.CreateDirectory(ConfigDir);
            File.Copy(legacy, ConfigPath);  // copy (not move): leave the old file untouched as a fallback
        }
        catch { /* best-effort; a failed migration just means first-run setup */ }
    }

    public static AppConfig Load()
    {
        MigrateLegacyConfig();

        AppConfig cfg;
        try
        {
            cfg = File.Exists(ConfigPath)
                ? JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigPath), JsonOpts) ?? new AppConfig()
                : new AppConfig();
        }
        catch
        {
            cfg = new AppConfig();
        }

        var envKey = Environment.GetEnvironmentVariable("EXACODE_API_KEY");
        if (!string.IsNullOrWhiteSpace(envKey))
        {
            cfg.ApiKey = envKey;
            cfg.KeyFromEnv = true;
        }
        return cfg;
    }

    public void Save()
    {
        Directory.CreateDirectory(ConfigDir);
        var toSave = KeyFromEnv ? Clone(clearKey: true) : this;
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(toSave, JsonOpts));
    }

    public bool NeedsSetup() => !KeyFromEnv && string.IsNullOrWhiteSpace(ApiKey);

    private AppConfig Clone(bool clearKey) => new()
    {
        ApiKey = clearKey ? "" : ApiKey,
        BaseUrl = BaseUrl, Model = Model, Headers = Headers, Hotkey = Hotkey,
        MaxTokens = MaxTokens, Temperature = Temperature, Variants = Variants,
        LaunchAtStartup = LaunchAtStartup, AutoCopyFirst = AutoCopyFirst, Theme = Theme,
    };
}
