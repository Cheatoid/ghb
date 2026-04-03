using System;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace ghb;

public class ConfigurationManager
{
  private static readonly Lock _lock = new();
  private static ConfigurationManager? _instance;
  private static readonly string _configPath;
  private AppConfiguration _config;

  static ConfigurationManager()
  {
    _configPath = Path.Combine(
      Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
      "ghb",
      "config.json"
    );
  }

  private ConfigurationManager()
  {
    _config = LoadConfiguration();
  }

  public static ConfigurationManager Instance
  {
    get
    {
      if (_instance == null)
      {
        lock (_lock)
        {
          _instance ??= new ConfigurationManager();
        }
      }
      return _instance;
    }
  }

  public AppConfiguration Config => _config;

  public void SaveConfiguration()
  {
    try
    {
      lock (_lock)
      {
        var directory = Path.GetDirectoryName(_configPath);
        if (directory != null)
        {
          Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions
        {
          WriteIndented = true,
          PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        File.WriteAllText(_configPath, json);
        Logger.Debug("Configuration saved successfully");
      }
    }
    catch (Exception ex)
    {
      Logger.Error($"Failed to save configuration: {ex.Message}");
      throw;
    }
  }

  public void UpdateConfiguration(Action<AppConfiguration> updateAction)
  {
    lock (_lock)
    {
      updateAction(_config);
      SaveConfiguration();
    }
  }

  private AppConfiguration LoadConfiguration()
  {
    try
    {
      if (!File.Exists(_configPath))
      {
        Logger.Info("Configuration file not found, creating default configuration");
        var defaultConfig = CreateDefaultConfiguration();
        SaveConfiguration();
        return defaultConfig;
      }

      var json = File.ReadAllText(_configPath);
      var config = JsonSerializer.Deserialize<AppConfiguration>(json, new JsonSerializerOptions
      {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
      });

      if (config == null)
      {
        Logger.Warning("Failed to deserialize configuration, using defaults");
        return CreateDefaultConfiguration();
      }

      // Validate and migrate configuration if needed
      config = ValidateAndMigrateConfiguration(config);
      SaveConfiguration();

      Logger.Info("Configuration loaded successfully");
      return config;
    }
    catch (Exception ex)
    {
      Logger.Error($"Failed to load configuration: {ex.Message}");
      Logger.Info("Using default configuration");
      return CreateDefaultConfiguration();
    }
  }

  private AppConfiguration CreateDefaultConfiguration()
  {
    return new AppConfiguration
    {
      Version = "1.0.0",
      CreatedAt = DateTime.UtcNow,
      LastModified = DateTime.UtcNow,

      // Application Settings
      Application = new ApplicationSettings
      {
        AutoStart = false,
        MinimizeToTray = false,
        StartMinimized = false,
        CheckForUpdates = true,
        LogLevel = "Info",
        MaxLogFiles = 10,
        MaxLogSizeMB = 100
      },

      // Sync Settings
      Sync = new SyncSettings
      {
        AutoPush = true,
        AutoPull = false,
        DebounceMs = 500,
        MaxRetryAttempts = 3,
        RetryDelayMs = 1000,
        ConflictResolution = "Manual",
        IgnorePattern = "*.tmp,*.log,*.cache,node_modules,.git",
        LargeFileSizeMB = 100
      },

      // GitHub Settings
      GitHub = new GitHubSettings
      {
        DefaultPrivate = true,
        AutoInitialize = true,
        CreateReadme = true,
        DefaultBranch = "main",
        TimeoutSeconds = 30,
        UseGitHubCli = true
      },

      // UI Settings
      UI = new UISettings
      {
        Theme = "System",
        ShowNotifications = true,
        MinimizeOnClose = false,
        ShowHiddenFiles = false,
        CompactMode = false,
        Language = "en"
      },

      // Performance Settings
      Performance = new PerformanceSettings
      {
        MaxConcurrentOperations = 5,
        BufferSizeKB = 32,
        WatcherBufferSize = 32768,
        EnableParallelProcessing = true,
        MemoryLimitMB = 512
      },

      // Security Settings
      Security = new SecuritySettings
      {
        RequireAuthentication = false,
        EncryptConfig = false,
        LogLevel = "Info",
        AuditEnabled = false
      }
    };
  }

  private AppConfiguration ValidateAndMigrateConfiguration(AppConfiguration config)
  {
    var needsSave = false;
    var originalVersion = config.Version;

    // Ensure all required sections exist
    config.Application ??= new ApplicationSettings();
    config.Sync ??= new SyncSettings();
    config.GitHub ??= new GitHubSettings();
    config.UI ??= new UISettings();
    config.Performance ??= new PerformanceSettings();
    config.Security ??= new SecuritySettings();

    // Validate values and fix if needed
    if (config.Sync.DebounceMs < 100 || config.Sync.DebounceMs > 5000)
    {
      config.Sync.DebounceMs = 500;
      needsSave = true;
    }

    if (config.Performance.MaxConcurrentOperations < 1 || config.Performance.MaxConcurrentOperations > 20)
    {
      config.Performance.MaxConcurrentOperations = 5;
      needsSave = true;
    }

    if (config.Application.MaxLogFiles < 1 || config.Application.MaxLogFiles > 100)
    {
      config.Application.MaxLogFiles = 10;
      needsSave = true;
    }

    // Version migration logic
    if (string.IsNullOrEmpty(config.Version) || config.Version != "1.0.0")
    {
      config.Version = "1.0.0";
      config.LastModified = DateTime.UtcNow;
      needsSave = true;
      Logger.Info($"Configuration migrated from {originalVersion} to {config.Version}");
    }

    if (needsSave)
    {
      config.LastModified = DateTime.UtcNow;
    }

    return config;
  }

  public void ResetToDefaults()
  {
    lock (_lock)
    {
      _config = CreateDefaultConfiguration();
      SaveConfiguration();
      Logger.Info("Configuration reset to defaults");
    }
  }

  public void ExportConfiguration(string filePath)
  {
    try
    {
      lock (_lock)
      {
        var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions
        {
          WriteIndented = true,
          PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        File.WriteAllText(filePath, json);
        Logger.Info($"Configuration exported to {filePath}");
      }
    }
    catch (Exception ex)
    {
      Logger.Error($"Failed to export configuration: {ex.Message}");
      throw;
    }
  }

  public void ImportConfiguration(string filePath)
  {
    try
    {
      if (!File.Exists(filePath))
      {
        throw new FileNotFoundException($"Configuration file not found: {filePath}");
      }

      var json = File.ReadAllText(filePath);
      var importedConfig = JsonSerializer.Deserialize<AppConfiguration>(json, new JsonSerializerOptions
      {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
      });

      if (importedConfig == null)
      {
        throw new InvalidOperationException("Failed to deserialize imported configuration");
      }

      lock (_lock)
      {
        _config = ValidateAndMigrateConfiguration(importedConfig);
        SaveConfiguration();
        Logger.Info($"Configuration imported from {filePath}");
      }
    }
    catch (Exception ex)
    {
      Logger.Error($"Failed to import configuration: {ex.Message}");
      throw;
    }
  }
}

// Configuration classes
public class AppConfiguration
{
  public string Version { get; set; } = "1.0.0";
  public DateTime CreatedAt { get; set; }
  public DateTime LastModified { get; set; }

  public ApplicationSettings Application { get; set; } = new();
  public SyncSettings Sync { get; set; } = new();
  public GitHubSettings GitHub { get; set; } = new();
  public UISettings UI { get; set; } = new();
  public PerformanceSettings Performance { get; set; } = new();
  public SecuritySettings Security { get; set; } = new();
}

public class ApplicationSettings
{
  public bool AutoStart { get; set; }
  public bool MinimizeToTray { get; set; }
  public bool StartMinimized { get; set; }
  public bool CheckForUpdates { get; set; }
  public string LogLevel { get; set; } = "Info";
  public int MaxLogFiles { get; set; } = 10;
  public int MaxLogSizeMB { get; set; } = 100;
}

public class SyncSettings
{
  public bool AutoPush { get; set; } = true;
  public bool AutoPull { get; set; }
  public int DebounceMs { get; set; } = 500;
  public int MaxRetryAttempts { get; set; } = 3;
  public int RetryDelayMs { get; set; } = 1000;
  public string ConflictResolution { get; set; } = "Manual";
  public string IgnorePattern { get; set; } = "*.tmp,*.log,*.cache,node_modules,.git";
  public int LargeFileSizeMB { get; set; } = 100;

  // Compression Settings
  public bool EnableCompression { get; set; } = false;
  public string CompressionFormat { get; set; } = "7z"; // 7z, zip, gzip
  public int CompressionThresholdMB { get; set; } = 50; // Compress files larger than this
  public int CompressionLevel { get; set; } = 5; // 1-9, higher = more compression

  public string[] CompressibleExtensions { get; set; } =
  {
    ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
    ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tiff",
    ".mp4", ".avi", ".mov", ".wmv", ".flv",
    ".zip", ".rar", ".tar", ".gz", ".7z",
    ".exe", ".dll", ".so", ".dylib"
  };
}

public class GitHubSettings
{
  public bool DefaultPrivate { get; set; } = true;
  public bool AutoInitialize { get; set; } = true;
  public bool CreateReadme { get; set; } = true;
  public string DefaultBranch { get; set; } = "main";
  public int TimeoutSeconds { get; set; } = 30;
  public bool UseGitHubCli { get; set; } = true;
}

public class UISettings
{
  public string Theme { get; set; } = "System";
  public bool ShowNotifications { get; set; } = true;
  public bool MinimizeOnClose { get; set; }
  public bool ShowHiddenFiles { get; set; }
  public bool CompactMode { get; set; }
  public string Language { get; set; } = "en";
}

public class PerformanceSettings
{
  public int MaxConcurrentOperations { get; set; } = 5;
  public int BufferSizeKB { get; set; } = 32;
  public int WatcherBufferSize { get; set; } = 32768;
  public bool EnableParallelProcessing { get; set; } = true;
  public int MemoryLimitMB { get; set; } = 512;
}

public class SecuritySettings
{
  public bool RequireAuthentication { get; set; }
  public bool EncryptConfig { get; set; }
  public string LogLevel { get; set; } = "Info";
  public bool AuditEnabled { get; set; }
}
