using System.Text.Json;
using System.Text.Json.Serialization;

namespace ComTcpBridge;

/// <summary>One bridge: a virtual COM port connected to a TCP endpoint.</summary>
sealed class BridgeConfig
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ComPort { get; set; } = "";
    public string Host { get; set; } = "";
    public int TcpPort { get; set; } = 4532;
    public bool Enabled { get; set; } = true;

    /// <summary>Index of the com0com pair this app created for this bridge.</summary>
    public int? PairIndex { get; set; }

    [JsonIgnore]
    public string Label => $"{ComPort} ⇄ {Host}:{TcpPort}";

    public BridgeConfig Clone() => (BridgeConfig)MemberwiseClone();
}

sealed class AppConfig
{
    public List<BridgeConfig> Bridges { get; set; } = new();
    public string? Com0comDir { get; set; }

    // Legacy single-bridge layout; migrated to Bridges on load.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ComPort { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Host { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? TcpPort { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PairIndex { get; set; }

    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ComTcpBridge");

    static string FilePath => Path.Combine(DataDir, "config.json");

    public static AppConfig Load()
    {
        AppConfig cfg = new();
        try
        {
            if (File.Exists(FilePath))
                cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath)) ?? new AppConfig();
        }
        catch (Exception e) { Log.Write("Loading config failed: " + e.Message); }

        if (cfg.Bridges.Count == 0 && !string.IsNullOrWhiteSpace(cfg.Host) && !string.IsNullOrWhiteSpace(cfg.ComPort))
        {
            cfg.Bridges.Add(new BridgeConfig
            {
                ComPort = cfg.ComPort!,
                Host = cfg.Host!,
                TcpPort = cfg.TcpPort ?? 4532,
                PairIndex = cfg.PairIndex,
            });
        }
        cfg.ComPort = null; cfg.Host = null; cfg.TcpPort = null; cfg.PairIndex = null;
        return cfg;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { Log.Write("Saving config failed: " + e.Message); }
    }

    public AppConfig Clone()
    {
        var c = (AppConfig)MemberwiseClone();
        c.Bridges = Bridges.Select(b => b.Clone()).ToList();
        return c;
    }
}
