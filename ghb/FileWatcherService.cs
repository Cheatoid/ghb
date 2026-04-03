using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ghb;

public sealed class FileWatcherService : IDisposable
{
  private readonly FileSystemWatcher _watcher;
  private readonly string _watchPath;
  private readonly Action<string> _onFileChanged;
  private readonly HashSet<string> _pendingFiles;
  private readonly ConcurrentDictionary<string, DateTime> _recentlyProcessed;
  private readonly Timer _debounceTimer;
  private readonly Lock _lock = new();
  private readonly SemaphoreSlim _processingSemaphore;
  private volatile bool _disposed;
  private const int FileCooldownMs = 3000; // Ignore same file for 3 seconds after processing
  private const int DebounceMs = 1500; // Wait 1.5s after last change before processing

  public FileWatcherService(string watchPath, Action<string> onFileChanged)
  {
    _watchPath = watchPath ?? throw new ArgumentNullException(nameof(watchPath));
    _onFileChanged = onFileChanged ?? throw new ArgumentNullException(nameof(onFileChanged));
    _pendingFiles = new(StringComparer.OrdinalIgnoreCase);
    _recentlyProcessed = new(StringComparer.OrdinalIgnoreCase);
    _processingSemaphore = new(1, 1); // Allow only one processing operation at a time

    if (!Directory.Exists(watchPath))
    {
      throw new ArgumentException($"Watch path does not exist: {watchPath}");
    }

    try
    {
      _watcher = new FileSystemWatcher(watchPath)
      {
        NotifyFilter = NotifyFilters.Attributes
                       | NotifyFilters.CreationTime
                       | NotifyFilters.DirectoryName
                       | NotifyFilters.FileName
                       | NotifyFilters.LastWrite
                       | NotifyFilters.Size,
        IncludeSubdirectories = true,
        EnableRaisingEvents = false,
        InternalBufferSize = 32768 // Larger buffer for high-volume scenarios
      };

      _watcher.Changed += OnFileSystemEvent;
      _watcher.Created += OnFileSystemEvent;
      _watcher.Deleted += OnFileSystemEvent;
      _watcher.Renamed += OnFileSystemEventRenamed;
      _watcher.Error += OnWatcherError;

      _debounceTimer = new Timer(ProcessPendingFiles, null, Timeout.Infinite, Timeout.Infinite);
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to initialize file watcher for path: {watchPath}", ex);
    }
  }

  public void Start()
  {
    if (_disposed) throw new ObjectDisposedException(nameof(FileWatcherService));

    try
    {
      _watcher.EnableRaisingEvents = true;
      Console.WriteLine($"Started watching: {_watchPath}");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to start file watcher: {ex.Message}");
      throw;
    }
  }

  public void Stop()
  {
    if (_disposed) return;

    try
    {
      _watcher.EnableRaisingEvents = false;
      _debounceTimer.Change(Timeout.Infinite, Timeout.Infinite);
      Console.WriteLine($"Stopped watching: {_watchPath}");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error stopping file watcher: {ex.Message}");
    }
  }

  private void OnWatcherError(object sender, ErrorEventArgs e)
  {
    Console.WriteLine($"File system watcher error: {e.GetException().Message}");

    // Restart the watcher if it's been disposed internally
    if (!_disposed && !_watcher.EnableRaisingEvents)
    {
      try
      {
        _watcher.EnableRaisingEvents = true;
        Console.WriteLine("File watcher restarted after error");
      }
      catch (Exception ex)
      {
        Console.WriteLine($"Failed to restart file watcher: {ex.Message}");
      }
    }
  }

  private void OnFileSystemEvent(object sender, FileSystemEventArgs e)
  {
    if (_disposed || ShouldIgnoreFile(e.FullPath))
      return;

    lock (_lock)
    {
      // Skip if this file was recently processed (cooldown period)
      if (_recentlyProcessed.TryGetValue(e.FullPath, out var lastProcessed))
      {
        var timeSinceProcessed = DateTime.UtcNow - lastProcessed;
        if (timeSinceProcessed.TotalMilliseconds < FileCooldownMs)
        {
          return; // Still in cooldown, ignore this event
        }
        // Cooldown expired, remove from tracking
        _recentlyProcessed.TryRemove(e.FullPath, out _);
      }

      _pendingFiles.Add(e.FullPath);
      ResetDebounceTimer();
    }
  }

  private void OnFileSystemEventRenamed(object sender, RenamedEventArgs e)
  {
    if (_disposed || ShouldIgnoreFile(e.FullPath))
      return;

    lock (_lock)
    {
      // Skip if either path was recently processed
      if (_recentlyProcessed.TryGetValue(e.OldFullPath, out var lastProcessedOld))
      {
        var timeSinceProcessed = DateTime.UtcNow - lastProcessedOld;
        if (timeSinceProcessed.TotalMilliseconds < FileCooldownMs)
        {
          return;
        }
        _recentlyProcessed.TryRemove(e.OldFullPath, out _);
      }
      if (_recentlyProcessed.TryGetValue(e.FullPath, out var lastProcessedNew))
      {
        var timeSinceProcessed = DateTime.UtcNow - lastProcessedNew;
        if (timeSinceProcessed.TotalMilliseconds < FileCooldownMs)
        {
          return;
        }
        _recentlyProcessed.TryRemove(e.FullPath, out _);
      }

      _pendingFiles.Add(e.OldFullPath);
      _pendingFiles.Add(e.FullPath);
      ResetDebounceTimer();
    }
  }

  private void ResetDebounceTimer()
  {
    try
    {
      _debounceTimer.Change(DebounceMs, Timeout.Infinite);
    }
    catch (ObjectDisposedException)
    {
      // Timer has been disposed, ignore
    }
  }

  private async void ProcessPendingFiles(object? state)
  {
    if (_disposed) return;

    // Use semaphore to prevent concurrent processing
    if (!await _processingSemaphore.WaitAsync(0))
    {
      // Another processing operation is already running, skip this one
      // The timer will fire again if more changes come in
      return;
    }

    try
    {
      string[] filesToProcess;

      lock (_lock)
      {
        if (_pendingFiles.Count == 0) return;

        filesToProcess = _pendingFiles.ToArray();
        _pendingFiles.Clear();
      }

      Console.WriteLine($"Processing {filesToProcess.Length} file changes...");

      // Process files sequentially to avoid race conditions
      foreach (var file in filesToProcess)
      {
        if (_disposed) break;

        // Check cooldown again right before processing (double-check)
        lock (_lock)
        {
          if (_recentlyProcessed.TryGetValue(file, out var lastProcessed))
          {
            var timeSinceProcessed = DateTime.UtcNow - lastProcessed;
            if (timeSinceProcessed.TotalMilliseconds < FileCooldownMs)
            {
              Console.WriteLine($"⏭️  Skipping {Path.GetFileName(file)} - still in cooldown");
              continue; // Still in cooldown, skip
            }
          }
        }

        try
        {
          // Wait for file to be fully written (avoid race conditions)
          if (!await WaitForFileReadyAsync(file))
          {
            Console.WriteLine($"Skipping file {file} - not ready for processing");
            continue;
          }

          if (File.Exists(file) || Directory.Exists(file))
          {
            _onFileChanged(file);

            // Mark file as recently processed to prevent re-triggering
            lock (_lock)
            {
              _recentlyProcessed[file] = DateTime.UtcNow;
            }
          }
        }
        catch (Exception ex)
        {
          Console.WriteLine($"Error processing file {file}: {ex.Message}");
        }
      }

      // Clean up expired entries from recently processed
      lock (_lock)
      {
        var now = DateTime.UtcNow;
        var expired = _recentlyProcessed
          .Where(kvp => (now - kvp.Value).TotalMilliseconds > FileCooldownMs)
          .Select(static kvp => kvp.Key)
          .ToArray();
        foreach (var key in expired)
        {
          _recentlyProcessed.TryRemove(key, out _);
        }
      }
    }
    finally
    {
      _processingSemaphore.Release();
    }
  }

  private static async Task<bool> WaitForFileReadyAsync(string path, int maxWaitMs = 2000)
  {
    if (!File.Exists(path) && !Directory.Exists(path))
      return false;

    var startTime = DateTime.UtcNow;
    var totalWaited = 0;

    while (DateTime.UtcNow - startTime < TimeSpan.FromMilliseconds(maxWaitMs))
    {
      try
      {
        if (File.Exists(path))
        {
          // Try to open the file with read/write sharing to avoid blocking
          await using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
          // If we can open it with sharing, it's likely ready
          return true;
        }
        // Directory exists, consider it ready
        return true;
      }
      catch
      {
        // File is still being written to, wait a bit
        var delay = Math.Min(100, maxWaitMs - totalWaited);
        await Task.Delay(delay);
        totalWaited += delay;
      }
    }

    return false;
  }

  private static bool WaitForFileReady(string path, int maxWaitMs = 2000)
  {
    if (!File.Exists(path) && !Directory.Exists(path))
      return false;

    var startTime = DateTime.UtcNow;

    while (DateTime.UtcNow - startTime < TimeSpan.FromMilliseconds(maxWaitMs))
    {
      try
      {
        if (File.Exists(path))
        {
          // Try to open the file with read/write sharing to avoid blocking
          using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
          {
            // If we can open it with sharing, it's likely ready
            return true;
          }
        }
        if (Directory.Exists(path))
        {
          return true;
        }
      }
      catch (IOException)
      {
        // File is still being written to, wait a bit
        Thread.Sleep(100);
      }
      catch (UnauthorizedAccessException)
      {
        // Access denied, might be a system file or permissions issue
        return false;
      }
    }

    return false;
  }

  private bool ShouldIgnoreFile(string path)
  {
    if (string.IsNullOrEmpty(path))
      return true;

    var fileName = Path.GetFileName(path);
    var directory = Path.GetDirectoryName(path);

    var ignoredPatterns = new[]
    {
      ".git",
      ".gitignore",
      ".gitattributes",
      "*.tmp",
      "*.temp",
      "*.swp",
      "*.swo",
      "*~",
      ".DS_Store",
      "Thumbs.db",
      "desktop.ini",
      "*.lock"
    };

    foreach (var pattern in ignoredPatterns)
    {
      if (pattern.Contains('*'))
      {
        if (IsWildcardMatch(fileName, pattern))
          return true;
      }
      else
      {
        if (fileName.Equals(pattern, StringComparison.OrdinalIgnoreCase) ||
            directory?.Contains(pattern, StringComparison.OrdinalIgnoreCase) == true)
          return true;
      }
    }

    return false;
  }

  private static bool IsWildcardMatch(string input, string pattern)
  {
    try
    {
      var regex = "^" + System.Text.RegularExpressions.Regex.Escape(pattern)
        .Replace("\\*", ".*")
        .Replace("\\?", ".") + "$";

      return System.Text.RegularExpressions.Regex.IsMatch(input, regex,
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }
    catch
    {
      return false;
    }
  }

  public void Dispose()
  {
    if (_disposed) return;

    _disposed = true;

    Stop();

    try
    {
      _debounceTimer?.Dispose();
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error disposing timer: {ex.Message}");
    }

    try
    {
      if (_watcher != null)
      {
        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error disposing file watcher: {ex.Message}");
    }
  }
}
