using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ghb;

public sealed class BoxAgent : IDisposable
{
  private readonly SimpleGitService _gitService;
  private readonly FileWatcherService? _fileWatcher;
  private readonly SymlinkService _symlinkService;
  private readonly CompressionService? _compressionService;
  private readonly string _watchPath;
  private readonly Lock _lock = new();
  private bool _autoPush;
  private volatile bool _isWatching;
  private volatile bool _disposed = false;
  private CancellationTokenSource? _cancellationTokenSource;

  public BoxAgent(string watchPath, bool autoPush = true)
  {
    // Validate watch path
    var pathValidation = PathValidator.ValidateRepositoryPath(watchPath, nameof(watchPath));
    if (!pathValidation.IsValid)
    {
      throw new ArgumentException(pathValidation.FullErrorMessage);
    }

    _watchPath = Path.GetFullPath(watchPath);
    _autoPush = autoPush;
    _gitService = new SimpleGitService(_watchPath);
    _symlinkService = new SymlinkService(_watchPath);

    // Initialize compression service if enabled
    var config = ConfigurationManager.Instance.Config.Sync;
    if (config.EnableCompression)
    {
      _compressionService = new CompressionService();
    }

    if (!_gitService.IsGitRepository())
    {
      Console.WriteLine("Initializing Git repository...");
      _gitService.InitializeRepository();
      Console.WriteLine("✅ Git repository initialized successfully");
    }
    else
    {
      Console.WriteLine("✅ Existing Git repository detected");

      // Check for existing changes and handle them
      var status = _gitService.GetStatus();
      Console.WriteLine($"🔍 Debug: Git status - Modified: {status.Modified.Any()}, Added: {status.Added.Any()}, Missing: {status.Missing.Any()}, Untracked: {status.Untracked.Any()}");

      if (status.Modified.Any() || status.Added.Any() || status.Missing.Any() || status.Untracked.Any())
      {
        Console.WriteLine("🔄 Detected existing changes, processing...");

        // Add all changes and commit
        _gitService.AddAndCommit();
        Console.WriteLine("✅ Existing changes committed");
      }
      else
      {
        Console.WriteLine("🔍 Debug: No changes detected (including untracked files)");
      }
    }

    _fileWatcher = new FileWatcherService(_watchPath, OnFileChanged);
  }

  public void StartWatching()
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(BoxAgent));

      if (_isWatching)
      {
        Console.WriteLine("Already watching for changes.");
        return;
      }

      _isWatching = true;
      _fileWatcher?.Start();
      Console.WriteLine($"📦 Box Agent started watching: {_watchPath}");
      Console.WriteLine($"🔄 Auto-push enabled: {_autoPush}");

      if (_compressionService != null)
      {
        var config = ConfigurationManager.Instance.Config.Sync;
        Console.WriteLine($"🗜️  Compression enabled: {config.CompressionFormat} (level: {config.CompressionLevel})");
      }

      Console.WriteLine("⏹️  Press Ctrl+C to stop...");

      // Keep the application running until disposed
      try
      {
        while (!_disposed)
        {
          Task.Delay(1000).Wait();
        }
      }
      catch (OperationCanceledException)
      {
        // Normal cancellation, exit gracefully
      }
    }
  }

  public void StopWatching()
  {
    lock (_lock)
    {
      if (_disposed || !_isWatching)
        return;

      _isWatching = false;
      _cancellationTokenSource?.Cancel();
      _fileWatcher?.Stop();
      Console.WriteLine("🛑 Box Agent stopped.");
    }
  }

  public void Sync()
  {
    try
    {
      Console.WriteLine("Syncing with remote repository...");

      // Check if we have changes and commit them
      var status = _gitService.GetStatus();
      if (status.IsDirty || status.Untracked.Any())
      {
        Console.WriteLine("Local changes detected, committing...");
        _gitService.AddAndCommit();
      }
      else
      {
        Console.WriteLine("No changes to commit.");
      }

      Console.WriteLine("Sync completed.");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Sync failed: {ex.Message}");
    }
  }

  public void Status()
  {
    try
    {
      Console.WriteLine($"Repository path: {_watchPath}");
      Console.WriteLine($"Watching: {_isWatching}");
      Console.WriteLine($"Auto-push: {_autoPush}");

      var status = _gitService.GetStatus();

      Console.WriteLine("\nRepository Status:");
      Console.WriteLine($"Is clean: {!status.IsDirty}");

      if (status.Untracked.Any())
      {
        Console.WriteLine($"\nUntracked files ({status.Untracked.Count()}):");
        foreach (var file in status.Untracked)
        {
          Console.WriteLine($"  ? {file}");
        }
      }

      if (status.Modified.Any())
      {
        Console.WriteLine($"\nModified files ({status.Modified.Count()}):");
        foreach (var file in status.Modified)
        {
          Console.WriteLine($"  M {file}");
        }
      }

      if (status.Added.Any())
      {
        Console.WriteLine($"\nAdded files ({status.Added.Count()}):");
        foreach (var file in status.Added)
        {
          Console.WriteLine($"  A {file}");
        }
      }

      if (status.Missing.Any())
      {
        Console.WriteLine($"\nDeleted files ({status.Missing.Count()}):");
        foreach (var file in status.Missing)
        {
          Console.WriteLine($"  D {file}");
        }
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Status check failed: {ex.Message}");
    }
  }

  public void SetAutoPush(bool enabled)
  {
    _autoPush = enabled;
    Console.WriteLine($"Auto-push {(enabled ? "enabled" : "disabled")}");
  }

  private void OnFileChanged(string filePath)
  {
    if (_disposed || !_isWatching)
      return;

    // Use a separate thread for processing to avoid blocking the file watcher
    Task.Run(async () =>
    {
      try
      {
        // Add a small delay to ensure file operations are complete
        await Task.Delay(100);

        lock (_lock)
        {
          if (_disposed || !_isWatching)
            return;

          Console.WriteLine($"📝 File changed: {Path.GetRelativePath(_watchPath, filePath)}");
          Console.WriteLine($"🔍 Debug: File full path: {filePath}");
          Console.WriteLine($"🔍 Debug: Watch path: {_watchPath}");
          Console.WriteLine($"🔍 Debug: File exists: {File.Exists(filePath)}");

          // Handle compression if enabled
          string fileToCommit = filePath;
          var config = ConfigurationManager.Instance.Config.Sync;

          if (_compressionService != null && _compressionService.ShouldCompress(filePath, config))
          {
            try
            {
              Console.WriteLine($"🗜️  Compressing large file: {Path.GetFileName(filePath)}");
              var compressedPath = _compressionService.CompressFileAsync(filePath, config).GetAwaiter().GetResult();

              // Replace original file with compressed version
              var originalBackup = filePath + ".original";
              File.Move(filePath, originalBackup);
              File.Move(compressedPath, filePath);
              File.Delete(originalBackup);

              Console.WriteLine($"✅ File compressed successfully");
            }
            catch (Exception ex)
            {
              Console.WriteLine($"⚠️  Compression failed, committing original file: {ex.Message}");
            }
          }

          if (_autoPush)
          {
            try
            {
              _gitService.AddAndCommit();

              // Add a small delay to ensure staging takes effect
              Task.Delay(100).GetAwaiter().GetResult();

              Console.WriteLine("💾 Changes committed locally.");
            }
            catch (Exception ex)
            {
              Console.WriteLine($"⚠️  Auto-commit failed: {ex.Message}");
            }
          }
          else
          {
            Console.WriteLine("⏸️  Auto-push is disabled. Changes not committed.");
          }
        }
      }
      catch (Exception ex)
      {
        Console.WriteLine($"Error in file change handler: {ex.Message}");
      }
    });
  }

  public void LinkFolder(string targetFolderPath)
  {
    try
    {
      _symlinkService.LinkFolder(targetFolderPath);

      if (_autoPush)
      {
        _gitService.AddAndCommit();
        Console.WriteLine("Link changes committed locally.");
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to link folder: {ex.Message}");
    }
  }

  public void UnlinkFolder(string symlinkPath)
  {
    try
    {
      _symlinkService.UnlinkFolder(symlinkPath);

      if (_autoPush)
      {
        _gitService.AddAndCommit();
        Console.WriteLine("Unlink changes committed locally.");
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to unlink folder: {ex.Message}");
    }
  }

  public void ListLinks()
  {
    try
    {
      Console.WriteLine("Linked folders:");
      Console.WriteLine();

      var links = _symlinkService.GetLinkedFolders().ToList();

      if (!links.Any())
      {
        Console.WriteLine("  No linked folders");
        return;
      }

      foreach (var (symlinkPath, realPath) in links)
      {
        var relativeSymlink = Path.GetRelativePath(_watchPath, symlinkPath);
        var relativeReal = Path.GetRelativePath(_watchPath, realPath);

        Console.WriteLine($"  {Path.GetFileName(symlinkPath)}:");
        Console.WriteLine($"    Symlink: {relativeSymlink}");
        Console.WriteLine($"    Real:    {relativeReal}");
        Console.WriteLine();
      }

      Console.WriteLine($"Total linked folders: {links.Count}");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to list links: {ex.Message}");
    }
  }

  public void ValidateLinks()
  {
    try
    {
      Console.WriteLine("Validating linked folders...");
      _symlinkService.ValidateLinks();
      Console.WriteLine("Link validation completed.");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Link validation failed: {ex.Message}");
    }
  }

  public void Dispose()
  {
    lock (_lock)
    {
      if (_disposed)
        return;

      _disposed = true;
      StopWatching();
      _fileWatcher?.Dispose();
      _compressionService?.Dispose();
      Console.WriteLine("📦 Box Agent disposed.");
    }
  }
}
