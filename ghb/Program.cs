using System;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ghb;

internal sealed class InitCommand : Command
{
  private readonly Argument<string> _pathArg;

  public InitCommand() : base("init", "Initialize git repository")
  {
    _pathArg = new Argument<string>("path")
    {
      Description = "Path to initialize repository",
      DefaultValueFactory = _ => "."
    };
    Add(_pathArg);

    SetAction(parseResult =>
    {
      var path = parseResult.GetValue(_pathArg) ?? ".";
      var gitService = new SimpleGitService(path);
      if (gitService.IsGitRepository())
      {
        Console.WriteLine("Already a git repository");
      }
      else
      {
        gitService.InitializeRepository();
        Console.WriteLine("Repository initialized");
      }
      return Task.CompletedTask;
    });
  }
}

internal sealed class CloneCommand : Command
{
  private readonly Argument<string> _urlArg;
  private readonly Argument<string> _pathArg;

  public CloneCommand() : base("clone", "Clone repository (recursive by default)")
  {
    _urlArg = new Argument<string>("url")
    {
      Description = "Repository URL to clone"
    };
    _pathArg = new Argument<string>("path")
    {
      Description = "Destination path (default: repo name from URL)",
      DefaultValueFactory = _ => ""
    };
    Add(_urlArg);
    Add(_pathArg);

    SetAction(parseResult =>
    {
      var url = parseResult.GetValue(_urlArg) ?? string.Empty;
      var path = parseResult.GetValue(_pathArg) ?? string.Empty;
      var clonePath = string.IsNullOrEmpty(path)
        ? Path.GetFileNameWithoutExtension(url)?.Replace(".git", "") ?? url
        : path;
      var cloneService = new SimpleGitService(clonePath);
      cloneService.Clone(url);
      return Task.CompletedTask;
    });
  }
}

internal sealed class CreateRepoCommand : Command
{
  private readonly Argument<string> _nameArg;
  private readonly Option<bool> _publicOpt;
  private readonly Option<string> _descOpt;

  public CreateRepoCommand() : base("createrepo", "Create GitHub repo (smart: new folder or existing)")
  {
    _nameArg = new Argument<string>("name")
    {
      Description = "Repository name"
    };
    _publicOpt = new Option<bool>("--public")
    {
      Description = "Create public repository (default: private)",
      DefaultValueFactory = _ => false
    };
    _descOpt = new Option<string>("--description")
    {
      Description = "Repository description",
      DefaultValueFactory = _ => ""
    };

    Add(_nameArg);
    Add(_publicOpt);
    Add(_descOpt);

    SetAction(parseResult =>
    {
      var name = parseResult.GetValue(_nameArg) ?? string.Empty;
      var isPublic = parseResult.GetValue(_publicOpt);
      var description = parseResult.GetValue(_descOpt) ?? string.Empty;

      var repoPath = Path.Combine(Directory.GetCurrentDirectory(), name);
      var folderExists = Directory.Exists(repoPath);

      if (folderExists)
      {
        Console.WriteLine($"📁 Using existing folder: {name}");
      }
      else
      {
        Console.WriteLine($"📁 Creating folder: {name}");
        Directory.CreateDirectory(repoPath);
      }

      var githubService = new SimpleGitService(repoPath);

      if (!githubService.IsGitHubCliInstalled())
      {
        Console.WriteLine("❌ GitHub CLI (gh) is not installed");
        Console.WriteLine("Please install it from: https://cli.github.com/");
        return Task.CompletedTask;
      }

      if (!folderExists || !githubService.IsGitRepository())
      {
        Console.WriteLine("🔧 Initializing git repository...");
        githubService.InitializeRepository();
      }

      try
      {
        githubService.CreateGitHubRepo(name, !isPublic, description);
        Console.WriteLine($"🎉 Repository '{name}' is ready at: {repoPath}");
      }
      catch (Exception ex)
      {
        Console.WriteLine($"❌ Failed to create GitHub repository: {ex.Message}");
        Console.WriteLine("Make sure you're authenticated with GitHub CLI: gh auth login");
      }
      return Task.CompletedTask;
    });
  }
}

internal sealed class AutoCommitCommand : Command
{
  private readonly Argument<string> _pathArg;

  public AutoCommitCommand() : base("autocommit", "Watch and auto-commit + push changes")
  {
    _pathArg = new Argument<string>("path")
    {
      Description = "Path to watch",
      DefaultValueFactory = _ => "."
    };
    Add(_pathArg);

    SetAction(async parseResult =>
    {
      var path = parseResult.GetValue(_pathArg) ?? ".";
      await AutoCommitAndPushAsync(path);
    });
  }

  private static async Task AutoCommitAndPushAsync(string path)
  {
    var gitService = new SimpleGitService(path);

    if (!gitService.IsGitRepository())
    {
      Console.WriteLine("❌ Not a git repository");
      return;
    }

    // Check for unpushed commits on startup and sync them
    try
    {
      var currentBranch = gitService.GetCurrentBranch();
      var hasSyncActivity = false;

      // Debug: Check status
      var status = gitService.GetStatus();
      LogDebug($"Startup status - IsDirty: {status.IsDirty}, Modified: {status.Modified.Count}, Staged: {status.Staged.Count}, Untracked: {status.Untracked.Count}");

      // First, commit any uncommitted changes
      if (gitService.HasChanges())
      {
        Console.WriteLine("📦 Found uncommitted changes, committing first...");
        gitService.AddAndCommit("Initial sync: pending changes");
        Console.WriteLine("✅ Uncommitted changes committed");
        hasSyncActivity = true;
      }
      else
      {
        LogDebug("No uncommitted changes detected");
      }

      // Then, push any unpushed commits (including the one we just made)
      if (gitService.HasUnpushedCommits("origin", currentBranch))
      {
        Console.WriteLine("📤 Found unpushed commits, pushing...");
        gitService.Push("origin", currentBranch);
        Console.WriteLine("✅ Local commits pushed");
        hasSyncActivity = true;
      }

      if (hasSyncActivity)
      {
        Console.WriteLine("✅ Initial sync complete");
      }
    }
    catch (Exception syncEx)
    {
      Console.WriteLine($"⚠️  Initial sync warning: {syncEx.Message}");
    }

    var watchPath = Path.GetFullPath(path);
    var watcher = new FileSystemWatcher(watchPath);
    var isProcessing = false;
    string? lastFileHash = string.Empty;
    var isRunning = true;

    watcher.IncludeSubdirectories = true;
    watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size;
    watcher.Changed += (sender, e) => OnFileChanged(e, gitService, ref isProcessing, ref lastFileHash, watchPath);
    watcher.Created += (sender, e) => OnFileChanged(e, gitService, ref isProcessing, ref lastFileHash, watchPath);
    watcher.Deleted += (sender, e) => OnFileChanged(e, gitService, ref isProcessing, ref lastFileHash, watchPath);
    watcher.Renamed += (sender, e) => OnFileChanged(e, gitService, ref isProcessing, ref lastFileHash, watchPath);

    isRunning = true;
    watcher.EnableRaisingEvents = true;
    Console.WriteLine($"👀 Auto-commit & push watching: {watchPath}");
    Console.WriteLine("📝 Changes will be automatically committed and pushed");
    Console.WriteLine("Press Ctrl+C to stop...");

    Console.CancelKeyPress += (s, e) =>
    {
      e.Cancel = true;
      isRunning = false;
      watcher.EnableRaisingEvents = false;
      watcher.Dispose();
      Console.WriteLine("\nAuto-commit & push stopped.");
    };

    while (isRunning)
    {
      await Task.Delay(1_000);
    }
  }

  [System.Diagnostics.Conditional("DEBUG")]
  private static void LogDebug(string message)
  {
    Console.WriteLine($"[DEBUG] {message}");
  }

  private static void OnFileChanged(FileSystemEventArgs e, SimpleGitService gitService, ref bool isProcessing, ref string? lastFileHash, string watchPath)
  {
    if (e.FullPath.Contains(".git") || e.FullPath.EndsWith(".tmp") || e.FullPath.EndsWith(".temp"))
      return;

    var fileName = Path.GetFileName(e.FullPath);

    // Skip if already processing (prevents concurrent commits)
    if (isProcessing)
    {
      LogDebug($"{fileName}: Skipped - already processing");
      return;
    }

    isProcessing = true;
    LogDebug($"{fileName}: Processing started");

    try
    {
      LogDebug($"{fileName}: Waiting 1s for file to settle...");
      System.Threading.Thread.Sleep(1_000);

      // Compute file hash to detect actual content changes
      var currentHash = ComputeFileHash(e.FullPath);
      var currentHashShort = currentHash?.Length >= 8 ? currentHash[..8] : currentHash ?? "null";
      var lastHashShort = lastFileHash?.Length >= 8 ? lastFileHash[..8] : lastFileHash ?? "null";
      LogDebug($"{fileName}: Current hash: {currentHashShort}..., Last hash: {lastHashShort}...");

      if (currentHash == lastFileHash)
      {
        LogDebug($"{fileName}: File unchanged (same hash), skipping");
        return;
      }

      Console.WriteLine($"📝 Change detected: {fileName}");

      LogDebug($"{fileName}: Checking HasChanges()...");
      if (!gitService.HasChanges())
      {
        LogDebug($"{fileName}: No changes to commit");
        Console.WriteLine("ℹ️  No changes to commit");
        // Update hash anyway to prevent re-checking same state
        lastFileHash = currentHash;
        return;
      }
      LogDebug($"{fileName}: HasChanges() = true");

#if DEBUG
      var beforeCommitHash = gitService.GetCurrentCommitHash();
      Console.WriteLine($"[DEBUG] {fileName}: Before commit hash: {beforeCommitHash?[..8]}...");
#else
      var beforeCommitHash = gitService.GetCurrentCommitHash();
#endif

      gitService.AddAndCommit($"Auto commit: {fileName}");

      var afterCommitHash = gitService.GetCurrentCommitHash();
      LogDebug($"{fileName}: After commit hash: {afterCommitHash?[..8]}...");

      if (beforeCommitHash != afterCommitHash)
      {
        Console.WriteLine("✅ Changes committed successfully");

        try
        {
          var currentBranch = gitService.GetCurrentBranch();
          Console.WriteLine($"🚀 Pushing to origin/{currentBranch}...");
          gitService.Push("origin", currentBranch);
          Console.WriteLine("✅ Changes pushed successfully");
        }
        catch (Exception pushEx)
        {
          Console.WriteLine($"⚠️  Push failed: {pushEx.Message}");
          Console.WriteLine("   Changes are committed locally but not pushed");
        }

        // Only update hash on successful commit
        lastFileHash = currentHash;
      }
      else
      {
        Console.WriteLine("ℹ️  No changes to commit (hash unchanged)");
      }

      LogDebug($"{fileName}: Processing complete");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"❌ Error: {ex.Message}");
      LogDebug($"{fileName}: Exception - {ex.GetType().Name}");
    }
    finally
    {
      isProcessing = false;
    }
  }

  private static string? ComputeFileHash(string filePath)
  {
    try
    {
      if (!File.Exists(filePath))
        return null;

      using var stream = File.OpenRead(filePath);
      using var sha256 = System.Security.Cryptography.SHA256.Create();
      var hash = sha256.ComputeHash(stream);
      return Convert.ToHexString(hash);
    }
    catch
    {
      return null;
    }
  }
}

internal sealed class WatchCommand : Command
{
  private readonly Argument<string> _pathArg;

  public WatchCommand() : base("watch", "Watch folder for changes")
  {
    _pathArg = new Argument<string>("path")
    {
      Description = "Path to watch",
      DefaultValueFactory = _ => "."
    };
    Add(_pathArg);

    SetAction(parseResult =>
    {
      var path = parseResult.GetValue(_pathArg) ?? ".";
      var agent = new SimpleBoxAgent(path);
      Console.CancelKeyPress += (s, e) =>
      {
        e.Cancel = true;
        agent.Stop();
        Console.WriteLine("\nStopped.");
      };
      agent.Start();
      return Task.CompletedTask;
    });
  }
}

internal sealed class MonitorCommand : Command
{
  private readonly Argument<string> _pathArg;

  public MonitorCommand() : base("monitor", "Monitor for unpushed commits")
  {
    _pathArg = new Argument<string>("path")
    {
      Description = "Path to monitor",
      DefaultValueFactory = _ => "."
    };
    Add(_pathArg);

    SetAction(async parseResult =>
    {
      var path = parseResult.GetValue(_pathArg) ?? ".";
      var gitService = new SimpleGitService(path);

      if (!gitService.IsGitRepository())
      {
        Console.WriteLine("❌ Not a git repository");
        return;
      }

      var timer = new UnpushedCommitsTimer(gitService, TimeSpan.FromSeconds(30));

      timer.UnpushedCommitsChanged += (sender, hasUnpushed) =>
      {
        if (hasUnpushed)
        {
          Console.WriteLine($"\n🔔 {DateTime.Now:HH:mm:ss} - Unpushed commits detected!");
          Console.WriteLine($"   Repository: {Path.GetFullPath(path)}");
          Console.WriteLine($"   Branch: {gitService.GetCurrentBranch()}");
          Console.WriteLine($"   Run 'git push origin {gitService.GetCurrentBranch()}' to sync changes");
        }
        else
        {
          Console.WriteLine($"\n✅ {DateTime.Now:HH:mm:ss} - All commits are pushed");
        }
      };

      Console.CancelKeyPress += (s, e) =>
      {
        e.Cancel = true;
        timer.Stop();
        Console.WriteLine("\nMonitor stopped.");
      };

      await timer.StartAsync();
    });
  }
}

internal sealed class StatusCommand : Command
{
  private readonly Argument<string> _pathArg;

  public StatusCommand() : base("status", "Show repository status")
  {
    _pathArg = new Argument<string>("path")
    {
      Description = "Path to check status",
      DefaultValueFactory = _ => "."
    };
    Add(_pathArg);

    SetAction(parseResult =>
    {
      var path = parseResult.GetValue(_pathArg) ?? ".";
      var statusService = new SimpleGitService(path);
      if (!statusService.IsGitRepository())
      {
        Console.WriteLine("Not a git repository");
        return Task.CompletedTask;
      }

      var status = statusService.GetStatus();
      Console.WriteLine($"Repository: {Path.GetFullPath(path)}");
      Console.WriteLine($"Clean: {!status.IsDirty}");

      if (status.Untracked.Any())
      {
        Console.WriteLine($"Untracked: {status.Untracked.Count} files");
      }
      if (status.Modified.Any())
      {
        Console.WriteLine($"Modified: {status.Modified.Count} files");
      }
      if (status.Staged.Any())
      {
        Console.WriteLine($"Staged: {status.Staged.Count} files");
      }
      return Task.CompletedTask;
    });
  }
}

internal sealed class ListCommand : Command
{
  private readonly Argument<string> _pathArg;

  public ListCommand() : base("list", "List tracked files")
  {
    _pathArg = new Argument<string>("path")
    {
      Description = "Path to list files",
      DefaultValueFactory = _ => "."
    };
    Add(_pathArg);

    SetAction(parseResult =>
    {
      var path = parseResult.GetValue(_pathArg) ?? ".";
      var listService = new SimpleGitService(path);
      if (!listService.IsGitRepository())
      {
        Console.WriteLine("Not a git repository");
        return Task.CompletedTask;
      }

      listService.ListFiles();
      return Task.CompletedTask;
    });
  }
}

internal sealed class SyncCommand : Command
{
  private readonly Argument<string> _pathArg;

  public SyncCommand() : base("sync", "Commit and sync changes")
  {
    _pathArg = new Argument<string>("path")
    {
      Description = "Path to sync",
      DefaultValueFactory = _ => "."
    };
    Add(_pathArg);

    SetAction(parseResult =>
    {
      var path = parseResult.GetValue(_pathArg) ?? ".";
      var syncService = new SimpleGitService(path);
      if (!syncService.IsGitRepository())
      {
        Console.WriteLine("Not a git repository");
        return Task.CompletedTask;
      }

      // Pull first to get remote changes
      try
      {
        Console.WriteLine("📥 Pulling remote changes...");
        syncService.Pull();
        Console.WriteLine("✅ Pulled latest changes");
      }
      catch (Exception ex)
      {
        Console.WriteLine($"⚠️  Pull failed: {ex.Message}");
      }

      // Commit local changes
      syncService.AddAndCommit("Manual sync");

      // Push to remote
      try
      {
        Console.WriteLine("📤 Pushing to remote...");
        syncService.Push();
        Console.WriteLine("✅ Sync completed");
      }
      catch (Exception ex)
      {
        Console.WriteLine($"⚠️  Push failed: {ex.Message}");
      }

      return Task.CompletedTask;
    });
  }
}

internal static class Program
{
  private static async Task<int> Main(string[] args)
  {
    Console.OutputEncoding = Encoding.UTF8;

    var root = new RootCommand("ghb - Git(Hub) Box - helper tool")
    {
      new InitCommand(),
      new CloneCommand(),
      new CreateRepoCommand(),
      new AutoCommitCommand(),
      new WatchCommand(),
      new MonitorCommand(),
      new StatusCommand(),
      new ListCommand(),
      new SyncCommand()
    };

    var parseResult = root.Parse(args);
    return await parseResult.InvokeAsync();
  }
}
