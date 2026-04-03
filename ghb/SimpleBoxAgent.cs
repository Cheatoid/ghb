using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace ghb;

public sealed class SimpleBoxAgent
{
  private readonly SimpleGitService _gitService;
  private readonly string _watchPath;
  private readonly FileSystemWatcher _watcher;
  private readonly ConcurrentDictionary<string, DateTime> _lastCommitTimes = new();
  private volatile bool _isProcessing;
  private bool _isRunning;

  public SimpleBoxAgent(string watchPath)
  {
    _watchPath = Path.GetFullPath(watchPath);
    _gitService = new SimpleGitService(_watchPath);

    // Initialize Git repository if needed
    if (!_gitService.IsGitRepository())
    {
      Console.WriteLine("Initializing Git repository...");
      _gitService.InitializeRepository();
    }

    // Setup file watcher for maximum responsiveness
    _watcher = new FileSystemWatcher(_watchPath);
    _watcher.IncludeSubdirectories = true;
    _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size;
    _watcher.Changed += OnFileChanged;
    _watcher.Created += OnFileChanged;
    _watcher.Deleted += OnFileChanged;
    _watcher.Renamed += OnFileChanged;
  }

  public void Start()
  {
    if (_isRunning) return;

    _isRunning = true;
    _watcher.EnableRaisingEvents = true;
    Console.WriteLine($"Watching: {_watchPath}");
    Console.WriteLine("Press Ctrl+C to stop...");

    // Simple wait loop
    while (_isRunning)
    {
      System.Threading.Thread.Sleep(1000);
    }
  }

  public void Stop()
  {
    _isRunning = false;
    _watcher.EnableRaisingEvents = false;
    _watcher.Dispose();
  }

  private void OnFileChanged(object sender, FileSystemEventArgs e)
  {
    // Ignore git files and temporary files
    if (e.FullPath.Contains(".git") || e.FullPath.EndsWith(".tmp") || e.FullPath.EndsWith(".temp"))
      return;

    // Skip if we're already processing a commit
    if (_isProcessing)
      return;

    var fileName = Path.GetFileName(e.FullPath);
    var now = DateTime.Now;

    // 3 second debounce per file
    if (_lastCommitTimes.ContainsKey(fileName) && (now - _lastCommitTimes[fileName]).TotalSeconds < 3)
      return;

    _isProcessing = true;

    try
    {
      // Short delay for file operations to complete
      Thread.Sleep(TimeSpan.FromMilliseconds(500));

      Console.WriteLine($"📝 Change detected: {fileName}");

      // Check if there are actual changes before committing
      if (!_gitService.HasChanges())
      {
        Console.WriteLine("ℹ️  No changes to commit");
        return;
      }

      // Commit changes
      _gitService.AddAndCommit($"Auto commit: {fileName}");

      // Update timestamp after successful commit
      _lastCommitTimes[fileName] = DateTime.Now;
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error: {ex.Message}");
    }
    finally
    {
      _isProcessing = false;
    }
  }
}
