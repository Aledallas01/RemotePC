using System.Text.Json;
using System.Text.Json.Serialization;

namespace RemotePC;

/// <summary>Configurazione salvata in %AppData%\RemotePC\config.json</summary>
public sealed class Config
{
    // Base del relay, es: "wss://remotepc-relay.tuonome.workers.dev"
    public string RelayWsBase { get; set; } = "";

    // Identificativo del PC (deve combaciare con quello impostato nell'app).
    public string PcId { get; set; } = "";

    // Token segreto (uguale al secret RELAY_TOKEN del Worker e a quello dell'app).
    public string Token { get; set; } = "";

    [JsonIgnore]
    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(RelayWsBase) &&
        !string.IsNullOrWhiteSpace(PcId) &&
        !string.IsNullOrWhiteSpace(Token);

    [JsonIgnore]
    public Uri AgentUri
    {
        get
        {
            var b = RelayWsBase.TrimEnd('/');
            return new Uri($"{b}/ws?pc={Uri.EscapeDataString(PcId)}&role=agent&token={Uri.EscapeDataString(Token)}");
        }
    }

    // --- Persistenza ---

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static string Dir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RemotePC");

    public static string FilePath => Path.Combine(Dir, "config.json");

    public static Config Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var cfg = JsonSerializer.Deserialize<Config>(json);
                if (cfg != null) return cfg;
            }
        }
        catch { /* file corrotto o illeggibile: riparti da zero */ }
        return new Config();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOpts));
    }
}
