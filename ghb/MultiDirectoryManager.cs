#if LibGit2Sharp

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace ghb;

public class MultiDirectoryManager : IDisposable
{
  private readonly Dictionary<string, BoxAgent> _agents;
  private readonly Lock _lock = new();
  private bool _disposed = false;

  public MultiDirectoryManager()
  {
    _agents = new Dictionary<string, BoxAgent>(StringComparer.OrdinalIgnoreCase);
  }

  public bool AddDirectory(string path, bool autoPush = true)
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(MultiDirectoryManager));

      try
      {
        var fullPath = Path.GetFullPath(path);

        // Validate path
        var pathValidation = PathValidator.ValidateRepositoryPath(fullPath, nameof(path));
        if (!pathValidation.IsValid)
        {
          Console.WriteLine($"❌ Invalid path '{path}': {pathValidation.FullErrorMessage}");
          return false;
        }

        // Check if already watching
        if (_agents.ContainsKey(fullPath))
        {
          Console.WriteLine($"⚠️  Already watching directory: {fullPath}");
          return false;
        }

        // Create and start agent
        var agent = new BoxAgent(fullPath, autoPush);
        agent.StartWatching();
        _agents[fullPath] = agent;

        Console.WriteLine($"✅ Started watching: {fullPath}");
        return true;
      }
      catch (Exception ex)
      {
        Console.WriteLine($"❌ Failed to add directory '{path}': {ex.Message}");
        return false;
      }
    }
  }

  public bool RemoveDirectory(string path)
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(MultiDirectoryManager));

      try
      {
        var fullPath = Path.GetFullPath(path);

        if (!_agents.ContainsKey(fullPath))
        {
          Console.WriteLine($"⚠️  Not watching directory: {fullPath}");
          return false;
        }

        var agent = _agents[fullPath];
        agent.Dispose();
        _agents.Remove(fullPath);

        Console.WriteLine($"🛑 Stopped watching: {fullPath}");
        return true;
      }
      catch (Exception ex)
      {
        Console.WriteLine($"❌ Failed to remove directory '{path}': {ex.Message}");
        return false;
      }
    }
  }

  public bool IsWatchingDirectory(string path)
  {
    lock (_lock)
    {
      if (_disposed)
        return false;

      var fullPath = Path.GetFullPath(path);
      return _agents.ContainsKey(fullPath);
    }
  }

  public List<string> GetWatchedDirectories()
  {
    lock (_lock)
    {
      if (_disposed)
        return new List<string>();

      return _agents.Keys.ToList();
    }
  }

  public void SyncAllDirectories()
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(MultiDirectoryManager));

      var directories = _agents.Keys.ToList();
      Console.WriteLine($"🔄 Syncing {directories.Count} directories...");

      foreach (var path in directories)
      {
        try
        {
          var agent = _agents[path];
          agent.Sync();
          Console.WriteLine($"✅ Synced: {path}");
        }
        catch (Exception ex)
        {
          Console.WriteLine($"❌ Failed to sync '{path}': {ex.Message}");
        }
      }
    }
  }

  public void SyncDirectory(string path)
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(MultiDirectoryManager));

      var fullPath = Path.GetFullPath(path);

      if (!_agents.ContainsKey(fullPath))
      {
        Console.WriteLine($"⚠️  Not watching directory: {fullPath}");
        return;
      }

      try
      {
        var agent = _agents[fullPath];
        agent.Sync();
        Console.WriteLine($"✅ Synced: {fullPath}");
      }
      catch (Exception ex)
      {
        Console.WriteLine($"❌ Failed to sync '{fullPath}': {ex.Message}");
      }
    }
  }

  public void GetStatusAllDirectories()
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(MultiDirectoryManager));

      var directories = _agents.Keys.ToList();
      Console.WriteLine($"📊 Status for {directories.Count} directories:");
      Console.WriteLine();

      foreach (var path in directories)
      {
        try
        {
          var agent = _agents[path];
          Console.WriteLine($"📁 {path}");

          // Get Git status
          using var gitService = new GitService(path);
          if (gitService.IsGitRepository())
          {
            var status = gitService.GetStatus();
            var statusEntries = new List<string>();

            if (status.IsDirty)
            {
              if (status.Added.Any())
                statusEntries.Add($"Added: {status.Added.Count()} files");
              if (status.Modified.Any())
                statusEntries.Add($"Modified: {status.Modified.Count()} files");
              if (status.Removed.Any())
                statusEntries.Add($"Removed: {status.Removed.Count()} files");
              if (status.Untracked.Any())
                statusEntries.Add($"Untracked: {status.Untracked.Count()} files");
              if (status.Missing.Any())
                statusEntries.Add($"Missing: {status.Missing.Count()} files");

              Console.WriteLine($"   Status: {string.Join(", ", statusEntries)}");
            }
            else
            {
              Console.WriteLine($"   Status: Clean");
            }

            // Check for remote
            try
            {
              // Simple remote check using git command
              var repo = new LibGit2Sharp.Repository(path);
              var remotes = repo.Network.Remotes.Select(r => r.Name).ToList();
              if (remotes.Any())
              {
                Console.WriteLine($"   Remotes: {string.Join(", ", remotes)}");
              }
              repo.Dispose();
            }
            catch
            {
              Console.WriteLine($"   Remotes: None");
            }
          }
          else
          {
            Console.WriteLine($"   Status: Not a Git repository");
          }

          Console.WriteLine();
        }
        catch (Exception ex)
        {
          Console.WriteLine($"❌ Failed to get status for '{path}': {ex.Message}");
        }
      }
    }
  }

  public void LinkFolder(string basePath, string targetPath)
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(MultiDirectoryManager));

      var fullBasePath = Path.GetFullPath(basePath);
      var fullTargetPath = Path.GetFullPath(targetPath);

      if (!_agents.ContainsKey(fullBasePath))
      {
        Console.WriteLine($"⚠️  Not watching directory: {fullBasePath}");
        return;
      }

      try
      {
        var agent = _agents[fullBasePath];
        agent.LinkFolder(fullTargetPath);
        Console.WriteLine($"🔗 Linked: {fullTargetPath} -> {fullBasePath}");
      }
      catch (Exception ex)
      {
        Console.WriteLine($"❌ Failed to link '{fullTargetPath}': {ex.Message}");
      }
    }
  }

  public void UnlinkFolder(string basePath, string targetPath)
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(MultiDirectoryManager));

      var fullBasePath = Path.GetFullPath(basePath);
      var fullTargetPath = Path.GetFullPath(targetPath);

      if (!_agents.ContainsKey(fullBasePath))
      {
        Console.WriteLine($"⚠️  Not watching directory: {fullBasePath}");
        return;
      }

      try
      {
        var agent = _agents[fullBasePath];
        agent.UnlinkFolder(fullTargetPath);
        Console.WriteLine($"🔓 Unlinked: {fullTargetPath} from {fullBasePath}");
      }
      catch (Exception ex)
      {
        Console.WriteLine($"❌ Failed to unlink '{fullTargetPath}': {ex.Message}");
      }
    }
  }

  public void ListLinks(string basePath)
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(MultiDirectoryManager));

      var fullBasePath = Path.GetFullPath(basePath);

      if (!_agents.ContainsKey(fullBasePath))
      {
        Console.WriteLine($"⚠️  Not watching directory: {fullBasePath}");
        return;
      }

      try
      {
        var agent = _agents[fullBasePath];
        agent.ListLinks();
      }
      catch (Exception ex)
      {
        Console.WriteLine($"❌ Failed to list links: {ex.Message}");
      }
    }
  }

  public void ValidateLinks(string basePath)
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(MultiDirectoryManager));

      var fullBasePath = Path.GetFullPath(basePath);

      if (!_agents.ContainsKey(fullBasePath))
      {
        Console.WriteLine($"⚠️  Not watching directory: {fullBasePath}");
        return;
      }

      try
      {
        var agent = _agents[fullBasePath];
        agent.ValidateLinks();
        Console.WriteLine($"✅ Validated links for {fullBasePath}");
      }
      catch (Exception ex)
      {
        Console.WriteLine($"❌ Failed to validate links: {ex.Message}");
      }
    }
  }

  public void Dispose()
  {
    lock (_lock)
    {
      if (_disposed)
        return;

      foreach (var agent in _agents.Values)
      {
        try
        {
          agent.Dispose();
        }
        catch
        {
          // Ignore disposal errors
        }
      }

      _agents.Clear();
      _disposed = true;
    }
  }
}

#endif
