using System.IO;
using System.Text.Json;
using FoldTab.Models;

namespace FoldTab.Services;

public sealed class StorageService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly object _sync = new();
    public string ConfigPath { get; }

    public StorageService()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FoldTab",
            "config.json"))
    {
    }

    public StorageService(string customPath)
    {
        ConfigPath = customPath;
    }

    public FoldTabConfig Load()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(ConfigPath))
                    return CreateDefaultConfig();

                string json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<FoldTabConfig>(json, JsonOptions);
                if (cfg is null)
                    return CreateDefaultConfig();

                cfg.Language = LocalizationService.NormalizeLanguageCode(cfg.Language);
                cfg.Appearance ??= new AppearanceSettings();
                cfg.Folders ??= [];
                cfg.CustomOrder ??= [];
                cfg.HiddenAppKeys ??= [];
                foreach (var folder in cfg.Folders)
                    folder.Rules ??= [];

                return cfg;
            }
            catch
            {
                return CreateDefaultConfig();
            }
        }
    }

    public void Save(FoldTabConfig config)
    {
        lock (_sync)
        {
            string? dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tempPath = ConfigPath + ".tmp";
            string json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, ConfigPath, overwrite: true);
        }
    }

    private static FoldTabConfig CreateDefaultConfig() => new()
    {
        Language = "en",
        HookEnabled = true,
        LivePreviewsEnabled = true,
        Folders = [],
        CustomOrder = [],
        HiddenAppKeys = []
    };
}
