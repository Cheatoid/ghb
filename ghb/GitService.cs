#if LibGit2Sharp

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using LibGit2Sharp;

namespace ghb;

public class GitService : IDisposable
{
  private readonly string _repositoryPath;
  private readonly Lock _lock = new();

  public GitService(string repositoryPath)
  {
    _repositoryPath = repositoryPath ?? throw new ArgumentNullException(nameof(repositoryPath));

    if (string.IsNullOrWhiteSpace(repositoryPath))
      throw new ArgumentException("Repository path cannot be empty", nameof(repositoryPath));
  }

  public bool IsGitRepository()
  {
    try
    {
      return Repository.IsValid(_repositoryPath);
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error checking if path is git repository: {ex.Message}");
      return false;
    }
  }

  public void InitializeRepository()
  {
    lock (_lock)
    {
      try
      {
        if (!IsGitRepository())
        {
          Console.WriteLine("Initializing Git repository...");
          Repository.Init(_repositoryPath);

          // Configure basic git settings if not already set
          ConfigureGitSettings();
        }
      }
      catch (Exception ex)
      {
        throw new InvalidOperationException($"Failed to initialize git repository at {_repositoryPath}", ex);
      }
    }
  }

  private void ConfigureGitSettings()
  {
    try
    {
      using var repo = new Repository(_repositoryPath);

      // Set default branch to main if not set
      if (repo.Head == null)
      {
        repo.Refs.Add("HEAD", "refs/heads/main");
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Warning: Failed to configure git settings: {ex.Message}");
    }
  }

  public void AddAllChanges()
  {
    lock (_lock)
    {
      try
      {
        using var repo = new Repository(_repositoryPath);

        Console.WriteLine("🔍 Debug: Starting AddAllChanges...");

        // Stage all changes including new files
        Commands.Stage(repo, "*");
        Console.WriteLine("🔍 Debug: Staged all files with Commands.Stage(repo, \"*\")");

        // Also stage untracked files
        var status = repo.RetrieveStatus();
        Console.WriteLine($"🔍 Debug: Untracked files count: {status.Untracked.Count()}");
        foreach (var untrackedFile in status.Untracked)
        {
          Console.WriteLine($"🔍 Debug: Staging untracked file: {untrackedFile.FilePath}");
          Commands.Stage(repo, untrackedFile.FilePath);
        }

        // Check final staged status
        var finalStatus = repo.RetrieveStatus();
        Console.WriteLine($"🔍 Debug: Final staged files count: {finalStatus.Staged.Count()}");
      }
      catch (Exception ex)
      {
        throw new InvalidOperationException("Failed to stage changes", ex);
      }
    }
  }

  public void Commit(string message = "")
  {
    if (string.IsNullOrWhiteSpace(message))
    {
      // Use empty commit message if none provided
      message = "";
    }

    lock (_lock)
    {
      try
      {
        using var repo = new Repository(_repositoryPath);

        // Check if there are staged changes
        var status = repo.RetrieveStatus(new StatusOptions { IncludeUntracked = true });
        Console.WriteLine($"🔍 Debug: Commit check - Staged files count: {status.Staged.Count()}");
        Console.WriteLine($"🔍 Debug: Commit check - Modified files count: {status.Modified.Count()}");
        Console.WriteLine($"🔍 Debug: Commit check - Untracked files count: {status.Untracked.Count()}");

        if (!status.Staged.Any())
        {
          Console.WriteLine("No staged changes to commit");
          return;
        }

        var signature = repo.Config.BuildSignature(DateTimeOffset.Now);
        repo.Commit(message, signature, signature);

        Console.WriteLine($"Committed changes");
      }
      catch (EmptyCommitException)
      {
        Console.WriteLine("No changes to commit");
      }
      catch (Exception ex)
      {
        throw new InvalidOperationException($"Failed to commit changes: {ex.Message}", ex);
      }
    }
  }

  public void AddAndCommit(string message = "")
  {
    AddAllChanges();
    Commit(message);
  }

  public GitOperationResult Push(string remoteName = "origin", string branchName = "main")
  {
    lock (_lock)
    {
      try
      {
        using var repo = new Repository(_repositoryPath);

        var remote = repo.Network.Remotes[remoteName];
        if (remote == null)
        {
          return new GitOperationResult(false, $"Remote '{remoteName}' not found");
        }

        var branch = repo.Branches[branchName];
        if (branch == null)
        {
          return new GitOperationResult(false, $"Branch '{branchName}' not found");
        }

        var pushOptions = new PushOptions
        {
          CredentialsProvider = (_, _, _) => GetCredentials()
        };

        repo.Network.Push(branch, pushOptions);
        return new GitOperationResult(true, "Push completed successfully");
      }
      catch (LibGit2SharpException ex)
      {
        var errorMessage = ex.Message;
        if (ex.Message.Contains("non-fast-forward"))
        {
          errorMessage = "Push rejected: Need to pull first (non-fast-forward)";
        }
        else if (ex.Message.Contains("authentication"))
        {
          errorMessage = "Push failed: Authentication error - check credentials";
        }
        else if (ex.Message.Contains("network"))
        {
          errorMessage = "Push failed: Network error - check connection";
        }

        return new GitOperationResult(false, errorMessage);
      }
      catch (Exception ex)
      {
        return new GitOperationResult(false, $"Push failed: {ex.Message}");
      }
    }
  }

  public GitOperationResult Pull(string remoteName = "origin", string branchName = "main")
  {
    lock (_lock)
    {
      try
      {
        using var repo = new Repository(_repositoryPath);

        var remote = repo.Network.Remotes[remoteName];
        if (remote == null)
        {
          return new GitOperationResult(false, $"Remote '{remoteName}' not found");
        }

        var pullOptions = new PullOptions
        {
          FetchOptions = new FetchOptions
          {
            CredentialsProvider = (_, _, _) => GetCredentials()
          },
          MergeOptions = new MergeOptions
          {
            FailOnConflict = true
          }
        };

        var signature = repo.Config.BuildSignature(DateTimeOffset.Now);
        var mergeResult = Commands.Pull(repo, signature, pullOptions);

        if (mergeResult.Status == MergeStatus.Conflicts)
        {
          return new GitOperationResult(false,
            $"Pull resulted in merge conflicts. Manual resolution required.");
        }

        return new GitOperationResult(true, "Pull completed successfully");
      }
      catch (LibGit2SharpException ex)
      {
        var errorMessage = ex.Message;
        if (ex.Message.Contains("authentication"))
        {
          errorMessage = "Pull failed: Authentication error - check credentials";
        }
        else if (ex.Message.Contains("network"))
        {
          errorMessage = "Pull failed: Network error - check connection";
        }

        return new GitOperationResult(false, errorMessage);
      }
      catch (Exception ex)
      {
        return new GitOperationResult(false, $"Pull failed: {ex.Message}");
      }
    }
  }

  public bool HasChanges()
  {
    lock (_lock)
    {
      try
      {
        using var repo = new Repository(_repositoryPath);
        return repo.RetrieveStatus().IsDirty;
      }
      catch (Exception ex)
      {
        Console.WriteLine($"Error checking for changes: {ex.Message}");
        return false;
      }
    }
  }

  public RepositoryStatus GetStatus()
  {
    lock (_lock)
    {
      try
      {
        using var repo = new Repository(_repositoryPath);
        return repo.RetrieveStatus();
      }
      catch (Exception ex)
      {
        throw new InvalidOperationException($"Failed to get repository status: {ex.Message}", ex);
      }
    }
  }

  public void AddRemote(string name, string url)
  {
    if (string.IsNullOrWhiteSpace(name))
      throw new ArgumentException("Remote name cannot be empty", nameof(name));

    if (string.IsNullOrWhiteSpace(url))
      throw new ArgumentException("Remote URL cannot be empty", nameof(url));

    lock (_lock)
    {
      try
      {
        using var repo = new Repository(_repositoryPath);

        // Check if remote already exists
        var existingRemote = repo.Network.Remotes[name];
        if (existingRemote != null)
        {
          repo.Network.Remotes.Remove(name);
        }

        repo.Network.Remotes.Add(name, url);
        Console.WriteLine($"Added remote '{name}' with URL '{url}'");
      }
      catch (Exception ex)
      {
        throw new InvalidOperationException($"Failed to add remote '{name}': {ex.Message}", ex);
      }
    }
  }

  public IEnumerable<string> GetUntrackedFiles()
  {
    lock (_lock)
    {
      try
      {
        using var repo = new Repository(_repositoryPath);
        return repo.RetrieveStatus()
          .Untracked
          .Select(entry => entry.FilePath)
          .ToList();
      }
      catch (Exception ex)
      {
        Console.WriteLine($"Error getting untracked files: {ex.Message}");
        return Enumerable.Empty<string>();
      }
    }
  }

  public IEnumerable<string> GetModifiedFiles()
  {
    lock (_lock)
    {
      try
      {
        using var repo = new Repository(_repositoryPath);
        return repo.RetrieveStatus()
          .Modified
          .Select(entry => entry.FilePath)
          .ToList();
      }
      catch (Exception ex)
      {
        Console.WriteLine($"Error getting modified files: {ex.Message}");
        return Enumerable.Empty<string>();
      }
    }
  }

  private static Credentials GetCredentials()
  {
    try
    {
      // Try default credentials first
      return new DefaultCredentials();
    }
    catch
    {
      // Fall back to no credentials (will work for public repos)
      return new UsernamePasswordCredentials() { Username = "", Password = "" };
    }
  }

  public void Dispose()
  {
    // No unmanaged resources to dispose, but included for interface compliance
  }
}

public record GitOperationResult(bool Success, string Message);

#endif
