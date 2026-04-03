using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ghb;

public sealed class SimpleGitService
{
  private readonly string _repositoryPath;

  public SimpleGitService(string repositoryPath)
  {
    _repositoryPath = Path.GetFullPath(repositoryPath);
  }

  private bool EnsureDirectoryExists()
  {
    if (!Directory.Exists(_repositoryPath))
    {
      try
      {
        Directory.CreateDirectory(_repositoryPath);
        return true;
      }
      catch
      {
        return false;
      }
    }
    return true;
  }

  private static System.Diagnostics.Process StartGitProcess(string arguments, string workingDirectory)
  {
    return new System.Diagnostics.Process
    {
      StartInfo = new System.Diagnostics.ProcessStartInfo
      {
        FileName = "git",
        Arguments = arguments,
        WorkingDirectory = workingDirectory,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        CreateNoWindow = true
      }
    };
  }

  private static System.Diagnostics.Process StartGitProcess(IEnumerable<string> arguments, string workingDirectory)
  {
    var processStartInfo = new System.Diagnostics.ProcessStartInfo
    {
      FileName = "git",
      WorkingDirectory = workingDirectory,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
      CreateNoWindow = true
    };

    foreach (var arg in arguments)
    {
      processStartInfo.ArgumentList.Add(arg);
    }

    return new System.Diagnostics.Process
    {
      StartInfo = processStartInfo
    };
  }

  private static (int exitCode, string output, string error) RunProcess(string fileName, string arguments, string workingDirectory)
  {
    var process = new System.Diagnostics.Process
    {
      StartInfo = new System.Diagnostics.ProcessStartInfo
      {
        FileName = fileName,
        Arguments = arguments,
        WorkingDirectory = workingDirectory,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        CreateNoWindow = true
      }
    };

    process.Start();
    var output = process.StandardOutput.ReadToEnd();
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();

    return (process.ExitCode, output, error);
  }

  private static (int exitCode, string output, string error) RunGitCommand(IEnumerable<string> arguments, string workingDirectory)
  {
    var process = StartGitProcess(arguments, workingDirectory);
    process.Start();
    var output = process.StandardOutput.ReadToEnd();
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();
    return (process.ExitCode, output, error);
  }

  private static (int exitCode, string output, string error) RunGitCommand(string arguments, string workingDirectory)
  {
    return RunProcess("git", arguments, workingDirectory);
  }

  private static (int exitCode, string output, string error) RunGhCommand(string arguments, string workingDirectory)
  {
    return RunProcess("gh", arguments, workingDirectory);
  }

  private static (int exitCode, string output, string error) RunGhCommand(IEnumerable<string> arguments, string workingDirectory)
  {
    var processStartInfo = new System.Diagnostics.ProcessStartInfo
    {
      FileName = "gh",
      WorkingDirectory = workingDirectory,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
      CreateNoWindow = true
    };

    foreach (var arg in arguments)
    {
      processStartInfo.ArgumentList.Add(arg);
    }

    var process = new System.Diagnostics.Process { StartInfo = processStartInfo };
    process.Start();
    var output = process.StandardOutput.ReadToEnd();
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();

    return (process.ExitCode, output, error);
  }

  private static bool RunGitCommandSuccess(string arguments, string workingDirectory)
  {
    var (exitCode, _, _) = RunGitCommand(arguments, workingDirectory);
    return exitCode == 0;
  }

  public bool IsGitRepository()
  {
    try
    {
      if (!EnsureDirectoryExists())
        return false;

      return RunGitCommandSuccess("rev-parse --git-dir", _repositoryPath);
    }
    catch
    {
      return false;
    }
  }

  public void InitializeRepository()
  {
    try
    {
      if (!EnsureDirectoryExists())
        throw new InvalidOperationException("Failed to create directory");

      var (exitCode, _, error) = RunGitCommand("init", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to initialize repository: {error}");
      }
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to initialize repository: {ex.Message}", ex);
    }
  }

  public void AddAndCommit(string message = "")
  {
    if (!EnsureDirectoryExists())
    {
      Console.WriteLine("❌ Failed to create directory");
      return;
    }

    if (!IsGitRepository())
    {
      Console.WriteLine("❌ Not a git repository");
      return;
    }
    try
    {
      // Use git status to check if there are changes
      var (statusExitCode, statusOutput, _) = RunGitCommand("status --porcelain", _repositoryPath);

      if (statusExitCode != 0 || string.IsNullOrWhiteSpace(statusOutput))
      {
        Console.WriteLine("No changes to commit");
        return;
      }

      // Show what's being committed
      Console.WriteLine("\nCommitting changes:");
      foreach (var line in statusOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
      {
        if (!string.IsNullOrWhiteSpace(line))
        {
          Console.WriteLine($"  {line}");
        }
      }

      // Use git command to stage all files
      var (addExitCode, _, addError) = RunGitCommand(new[] { "add", "." }, _repositoryPath);

      if (addExitCode != 0)
      {
        Console.WriteLine($"Git add failed: {addError}");
        return;
      }

      // Use git command to commit as well for consistency
      var (commitExitCode, _, commitError) = RunGitCommand(new[] { "commit", "--allow-empty-message", "--no-edit", "-m", message }, _repositoryPath);

      if (commitExitCode != 0)
      {
        Console.WriteLine($"Git commit failed: {commitError}");
        return;
      }

      Console.WriteLine("✅ Changes committed");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to commit: {ex.Message}");
      throw;
    }
  }

  public void ListFiles()
  {
    try
    {
      var (exitCode, output, _) = RunGitCommand("ls-files", _repositoryPath);

      if (exitCode != 0)
      {
        Console.WriteLine("Failed to list files");
        return;
      }

      var files = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
      Console.WriteLine($"\nTracked files ({files.Length}):");

      foreach (var file in files.Take(20)) // Limit to 20 files
      {
        Console.WriteLine($"   {file}");
      }

      if (files.Length > 20)
      {
        Console.WriteLine($"   ... and {files.Length - 20} more files");
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to list files: {ex.Message}");
    }
  }

  public class RepositoryStatus
  {
    public bool IsDirty { get; set; }
    public List<string> Modified { get; set; } = new();
    public List<string> Staged { get; set; } = new();
    public List<string> Untracked { get; set; } = new();
    public List<string> Added { get; set; } = new();
    public List<string> Missing { get; set; } = new();
  }

  public RepositoryStatus GetStatus()
  {
    try
    {
      if (!EnsureDirectoryExists())
        throw new InvalidOperationException("Failed to create directory");

      var status = new RepositoryStatus();

      // Get porcelain status for parsing
      var (exitCode, output, _) = RunGitCommand("status --porcelain", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException("Failed to get git status");
      }

      var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

      foreach (var line in lines)
      {
        if (string.IsNullOrWhiteSpace(line)) continue;

        var statusCode = line.Substring(0, 2);
        var filePath = line.Substring(2).Trim();

        // Parse git status --porcelain format
        // First character: staged status
        // Second character: working tree status
        switch (statusCode[0])
        {
          case 'M':
            status.Staged.Add(filePath);
            break;
          case 'A':
            status.Staged.Add(filePath);
            status.Added.Add(filePath);
            break;
          case 'D':
            status.Staged.Add(filePath);
            break;
          case 'R':
            status.Staged.Add(filePath);
            break;
          case 'C':
            status.Staged.Add(filePath);
            break;
        }

        switch (statusCode[1])
        {
          case 'M':
            status.Modified.Add(filePath);
            break;
          case 'D':
            status.Modified.Add(filePath);
            status.Missing.Add(filePath);
            break;
          case 'A':
            status.Untracked.Add(filePath);
            status.Added.Add(filePath);
            break;
          case '?':
            status.Untracked.Add(filePath);
            break;
        }
      }

      status.IsDirty = status.Modified.Any() || status.Staged.Any() || status.Untracked.Any() || status.Added.Any() || status.Missing.Any();

      return status;
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to get repository status: {ex.Message}", ex);
    }
  }

  public bool HasChanges()
  {
    try
    {
      var status = GetStatus();
      return status.IsDirty;
    }
    catch
    {
      return false;
    }
  }

  public void Clone(string url)
  {
    try
    {
      Console.WriteLine($"Cloning repository from {url} to {_repositoryPath}...");
      Console.WriteLine("Initializing submodules recursively...");

      // Get the parent directory to use as working directory
      // The target directory (_repositoryPath) doesn't exist yet, so we can't use it as working directory
      var parentDirectory = Directory.GetParent(_repositoryPath)?.FullName ?? Directory.GetCurrentDirectory();

      // Ensure parent directory exists
      if (!Directory.Exists(parentDirectory))
      {
        Directory.CreateDirectory(parentDirectory);
      }

      // Use git command line instead of LibGit2Sharp to avoid SSL certificate issues
      var cloneProcess = StartGitProcess(new[] { "clone", "--recurse-submodules", url, _repositoryPath }, parentDirectory);

      cloneProcess.Start();

      // Output git clone progress in real-time
      while (!cloneProcess.WaitForExit(100))
      {
        var output = cloneProcess.StandardOutput.ReadToEnd();
        if (!string.IsNullOrWhiteSpace(output))
        {
          Console.Write(output);
        }
      }

      // Read any remaining output
      var remainingOutput = cloneProcess.StandardOutput.ReadToEnd();
      if (!string.IsNullOrWhiteSpace(remainingOutput))
      {
        Console.Write(remainingOutput);
      }

      var errorOutput = cloneProcess.StandardError.ReadToEnd();
      if (!string.IsNullOrWhiteSpace(errorOutput))
      {
        Console.Write(errorOutput);
      }

      if (cloneProcess.ExitCode != 0)
      {
        throw new InvalidOperationException($"Git clone failed with exit code {cloneProcess.ExitCode}: {errorOutput}");
      }

      Console.WriteLine($"\n✅ Repository cloned successfully to {_repositoryPath}");
      Console.WriteLine("✅ Submodules initialized recursively");

      // Check if the repository is empty and initialize it if needed
      CheckAndInitializeEmptyRepository();
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to clone repository: {ex.Message}", ex);
    }
  }

  private void CheckAndInitializeEmptyRepository()
  {
    try
    {
      // Check if repository has any commits using git command
      var hasCommits = RunGitCommandSuccess("log --oneline -n 1", _repositoryPath);

      if (!hasCommits)
      {
        Console.WriteLine("⚠️  Repository appears to be empty - no commits found");
        Console.WriteLine("Initializing empty repository with main branch and initial commit...");

        // Create initial empty commit using git command
        var (commitExitCode, _, commitError) = RunGitCommand(new[] { "commit", "--allow-empty-message", "-m", "Initial commit" }, _repositoryPath);

        if (commitExitCode != 0)
        {
          Console.WriteLine($"Warning: Failed to create initial commit: {commitError}");
        }
        else
        {
          Console.WriteLine("✅ Created main branch with initial empty commit");
        }
      }
      else
      {
        Console.WriteLine("✅ Repository contains commits - no initialization needed");
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Warning: Failed to check/initialize empty repository: {ex.Message}");
    }
  }

  public void Fetch(string remote = "origin")
  {
    try
    {
      Console.WriteLine($"Fetching from {remote}...");
      var (exitCode, output, error) = RunGitCommand($"fetch --prune {remote}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to fetch from {remote}: {error}");
      }

      Console.WriteLine("✅ Fetch completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to fetch: {ex.Message}", ex);
    }
  }

  public void Pull(string remote = "origin", string branch = "main")
  {
    try
    {
      Console.WriteLine($"Pulling from {remote}/{branch}...");
      var (exitCode, output, error) = RunGitCommand($"pull --ff-only {remote} {branch}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to pull from {remote}/{branch}: {error}");
      }

      Console.WriteLine("✅ Pull completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to pull: {ex.Message}", ex);
    }
  }

  public void Push(string remote = "origin", string branch = "main", bool force = false)
  {
    try
    {
      if (!EnsureDirectoryExists())
        throw new InvalidOperationException("Failed to create directory");

      var forceFlag = force ? "--force" : "";
      Console.WriteLine($"Pushing to {remote}/{branch} {(force ? "(force)" : "")}...");
      var (exitCode, output, error) = RunGitCommand($"push {forceFlag} {remote} {branch}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to push to {remote}/{branch}: {error}");
      }

      Console.WriteLine("✅ Push completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to push: {ex.Message}", ex);
    }
  }

  public void PushForce(string remote = "origin", string branch = "main")
  {
    Push(remote, branch, true);
  }

  public void PushForceWithLease(string remote = "origin", string branch = "main")
  {
    try
    {
      Console.WriteLine($"Force pushing to {remote}/{branch} with lease...");
      var (exitCode, output, error) = RunGitCommand($"push --force-with-lease {remote} {branch}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to force push with lease to {remote}/{branch}: {error}");
      }

      Console.WriteLine("✅ Force push with lease completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to force push with lease: {ex.Message}", ex);
    }
  }

  public void CreateBranch(string branchName)
  {
    try
    {
      Console.WriteLine($"Creating branch '{branchName}'...");
      var (exitCode, _, error) = RunGitCommand($"branch {branchName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to create branch '{branchName}': {error}");
      }

      Console.WriteLine($"✅ Branch '{branchName}' created successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to create branch: {ex.Message}", ex);
    }
  }

  public void CheckoutBranch(string branchName)
  {
    try
    {
      Console.WriteLine($"Switching to branch '{branchName}'...");
      var (exitCode, _, error) = RunGitCommand($"checkout {branchName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to checkout branch '{branchName}': {error}");
      }

      Console.WriteLine($"✅ Switched to branch '{branchName}'");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to checkout branch: {ex.Message}", ex);
    }
  }

  public void CreateAndCheckoutBranch(string branchName)
  {
    try
    {
      Console.WriteLine($"Creating and switching to branch '{branchName}'...");
      var (exitCode, _, error) = RunGitCommand($"checkout -b {branchName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to create and checkout branch '{branchName}': {error}");
      }

      Console.WriteLine($"✅ Created and switched to branch '{branchName}'");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to create and checkout branch: {ex.Message}", ex);
    }
  }

  public void SwitchToNewBranch(string branchName)
  {
    try
    {
      Console.WriteLine($"Switching to new branch '{branchName}'...");
      var (exitCode, _, error) = RunGitCommand($"checkout -b {branchName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to switch to new branch '{branchName}': {error}");
      }

      Console.WriteLine($"✅ Switched to new branch '{branchName}'");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to switch to new branch: {ex.Message}", ex);
    }
  }

  public void CreateOrphanBranch(string branchName)
  {
    try
    {
      Console.WriteLine($"Creating new branch '{branchName}' with empty history...");
      var (exitCode, _, error) = RunGitCommand($"checkout --orphan {branchName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to create orphan branch '{branchName}': {error}");
      }

      Console.WriteLine($"✅ Created orphan branch '{branchName}' with empty history");
      Console.WriteLine("ℹ️  Note: All files are now unstaged. Use 'git add .' to stage them if needed.");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to create orphan branch: {ex.Message}", ex);
    }
  }

  public void CreateOrphanBranchAndCommit(string branchName, string initialCommitMessage = "Initial commit")
  {
    try
    {
      Console.WriteLine($"Creating new branch '{branchName}' with empty history and initial commit...");

      // Create orphan branch
      var (checkoutExitCode, _, checkoutError) = RunGitCommand($"checkout --orphan {branchName}", _repositoryPath);

      if (checkoutExitCode != 0)
      {
        throw new InvalidOperationException($"Failed to create orphan branch '{branchName}': {checkoutError}");
      }

      // Remove all files from index (but keep working directory)
      var (clearExitCode, _, clearError) = RunGitCommand("rm -rf .", _repositoryPath);

      if (clearExitCode != 0)
      {
        // Non-fatal error, might be because there are no files
        Console.WriteLine($"Warning: Could not clear index (may be empty): {clearError}");
      }

      // Add all current files
      var (addExitCode, _, addError) = RunGitCommand("add .", _repositoryPath);

      if (addExitCode != 0)
      {
        Console.WriteLine($"Warning: Could not add files (may be empty): {addError}");
      }

      // Create initial commit
      var (commitExitCode, _, commitError) = RunGitCommand(new[] { "commit", "-m", initialCommitMessage, "--allow-empty-message" }, _repositoryPath);

      if (commitExitCode != 0)
      {
        throw new InvalidOperationException($"Failed to create initial commit: {commitError}");
      }

      Console.WriteLine($"✅ Created orphan branch '{branchName}' with initial commit");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to create orphan branch with initial commit: {ex.Message}", ex);
    }
  }

  public void Merge(string branchName)
  {
    try
    {
      Console.WriteLine($"Merging branch '{branchName}'...");
      var (exitCode, _, error) = RunGitCommand($"merge {branchName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to merge branch '{branchName}': {error}");
      }

      Console.WriteLine($"✅ Merged branch '{branchName}' successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to merge branch: {ex.Message}", ex);
    }
  }

  public void Stash(string message = "")
  {
    try
    {
      var args = string.IsNullOrWhiteSpace(message)
        ? new[] { "stash" }
        : new[] { "stash", "push", "-m", message };
      Console.WriteLine("Stashing changes...");

      var (exitCode, _, error) = RunGitCommand(args, _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to stash changes: {error}");
      }

      Console.WriteLine("✅ Changes stashed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to stash: {ex.Message}", ex);
    }
  }

  public void StashPop()
  {
    try
    {
      Console.WriteLine("Popping stashed changes...");
      var (exitCode, _, error) = RunGitCommand("stash pop", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to pop stash: {error}");
      }

      Console.WriteLine("✅ Stashed changes restored successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to pop stash: {ex.Message}", ex);
    }
  }

  public void Reset(string commit = "HEAD")
  {
    try
    {
      Console.WriteLine($"Resetting to {commit}...");
      var (exitCode, _, error) = RunGitCommand($"reset {commit}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to reset to {commit}: {error}");
      }

      Console.WriteLine($"✅ Reset to {commit} completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to reset: {ex.Message}", ex);
    }
  }

  public void ResetHard(string commit = "HEAD")
  {
    try
    {
      Console.WriteLine($"Hard resetting to {commit}...");
      var (exitCode, _, error) = RunGitCommand($"reset --hard {commit}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to hard reset to {commit}: {error}");
      }

      Console.WriteLine($"✅ Hard reset to {commit} completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to hard reset: {ex.Message}", ex);
    }
  }

  public string GetCurrentBranch()
  {
    try
    {
      if (!EnsureDirectoryExists())
        throw new InvalidOperationException("Failed to create directory");

      var (exitCode, output, error) = RunGitCommand("rev-parse --abbrev-ref HEAD", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to get current branch: {error}");
      }

      return output.Trim();
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to get current branch: {ex.Message}", ex);
    }
  }

  public string GetCurrentCommitHash()
  {
    try
    {
      var (exitCode, output, error) = RunGitCommand("rev-parse HEAD", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to get current commit hash: {error}");
      }

      return output.Trim();
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to get current commit hash: {ex.Message}", ex);
    }
  }

  public List<string> GetBranches()
  {
    try
    {
      var (exitCode, output, error) = RunGitCommand("branch", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to get branches: {error}");
      }

      var branches = new List<string>();
      foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
      {
        var branch = line.Replace("* ", "");
        if (!string.IsNullOrWhiteSpace(branch))
        {
          branches.Add(branch);
        }
      }

      return branches;
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to get branches: {ex.Message}", ex);
    }
  }

  public bool HasUnpushedCommits(string remote = "origin", string branch = "main")
  {
    try
    {
      var currentBranch = GetCurrentBranch();
      var (exitCode, output, error) = RunGitCommand($"log {remote}/{branch}..{currentBranch} --oneline", _repositoryPath);

      if (exitCode != 0)
      {
        // If the remote branch doesn't exist, we have unpushed commits
        if (error.Contains("unknown revision") || error.Contains("did not match any file"))
        {
          return true;
        }
        throw new InvalidOperationException($"Failed to check unpushed commits: {error}");
      }

      // If there's any output, there are unpushed commits
      return !string.IsNullOrWhiteSpace(output.Trim());
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to check unpushed commits: {ex.Message}", ex);
    }
  }

  public void Sync(string remote = "origin", string branch = "main", bool pushAfterPull = true, bool forcePush = false)
  {
    try
    {
      Console.WriteLine($"🔄 Starting sync with {remote}/{branch}...");

      // Step 1: Fetch and prune
      Console.WriteLine("📥 Fetching from remote...");
      Fetch(remote);

      // Step 2: Pull changes
      Console.WriteLine("⬇️  Pulling changes...");
      Pull(remote, branch);

      // Step 3: Push local changes (if requested)
      if (pushAfterPull)
      {
        Console.WriteLine("⬆️  Pushing local changes...");
        Push(remote, branch, forcePush);
      }

      Console.WriteLine("✅ Sync completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to sync: {ex.Message}", ex);
    }
  }

  public void QuickSync(string remote = "origin", string branch = "main")
  {
    Sync(remote, branch, true, false);
  }

  public void PullAll(string remote = "origin")
  {
    try
    {
      Console.WriteLine($"Pulling all branches from {remote}...");
      var (exitCode, output, error) = RunGitCommand($"pull --all {remote}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to pull all branches from {remote}: {error}");
      }

      Console.WriteLine("✅ Pull all branches completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to pull all branches: {ex.Message}", ex);
    }
  }

  public void PushAll(string remote = "origin", bool force = false)
  {
    try
    {
      var forceFlag = force ? "--force" : "";
      Console.WriteLine($"Pushing all branches to {remote} {(force ? "(force)" : "")}...");
      var (exitCode, output, error) = RunGitCommand($"push {forceFlag} --all {remote}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to push all branches to {remote}: {error}");
      }

      Console.WriteLine("✅ Push all branches completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to push all branches: {ex.Message}", ex);
    }
  }

  public void PushTags(string remote = "origin", bool force = false)
  {
    try
    {
      var forceFlag = force ? "--force" : "";
      Console.WriteLine($"Pushing tags to {remote} {(force ? "(force)" : "")}...");
      var (exitCode, output, error) = RunGitCommand($"push {forceFlag} --tags {remote}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to push tags to {remote}: {error}");
      }

      Console.WriteLine("✅ Push tags completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to push tags: {ex.Message}", ex);
    }
  }

  public void PullWithRebase(string remote = "origin", string branch = "main")
  {
    try
    {
      Console.WriteLine($"Pulling from {remote}/{branch} with rebase...");
      var (exitCode, output, error) = RunGitCommand($"pull --rebase {remote} {branch}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to pull with rebase from {remote}/{branch}: {error}");
      }

      Console.WriteLine("✅ Pull with rebase completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to pull with rebase: {ex.Message}", ex);
    }
  }

  public void AddRemote(string name, string url)
  {
    try
    {
      Console.WriteLine($"Adding remote '{name}' with URL '{url}'...");
      var (exitCode, _, error) = RunGitCommand($"remote add {name} {url}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to add remote '{name}': {error}");
      }

      Console.WriteLine($"✅ Remote '{name}' added successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to add remote: {ex.Message}", ex);
    }
  }

  public void RemoveRemote(string name)
  {
    try
    {
      Console.WriteLine($"Removing remote '{name}'...");
      var (exitCode, _, error) = RunGitCommand($"remote remove {name}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to remove remote '{name}': {error}");
      }

      Console.WriteLine($"✅ Remote '{name}' removed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to remove remote: {ex.Message}", ex);
    }
  }

  public List<string> GetRemotes()
  {
    try
    {
      var (exitCode, output, error) = RunGitCommand("remote", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to get remotes: {error}");
      }

      var remotes = new List<string>();
      foreach (var remote in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
      {
        if (!string.IsNullOrWhiteSpace(remote))
        {
          remotes.Add(remote);
        }
      }

      return remotes;
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to get remotes: {ex.Message}", ex);
    }
  }

  public void CreateTag(string tagName, string message = "", string commit = "HEAD")
  {
    try
    {
      if (string.IsNullOrWhiteSpace(message))
      {
        Console.WriteLine($"Creating lightweight tag '{tagName}' at {commit}...");
        var (exitCode, _, error) = RunGitCommand($"tag {tagName} {commit}", _repositoryPath);

        if (exitCode != 0)
        {
          throw new InvalidOperationException($"Failed to create tag '{tagName}': {error}");
        }
      }
      else
      {
        Console.WriteLine($"Creating annotated tag '{tagName}' at {commit}...");
        var (exitCode, _, error) = RunGitCommand(new[] { "tag", "-a", tagName, commit, "-m", message }, _repositoryPath);

        if (exitCode != 0)
        {
          throw new InvalidOperationException($"Failed to create annotated tag '{tagName}': {error}");
        }
      }

      Console.WriteLine($"✅ Tag '{tagName}' created successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to create tag: {ex.Message}", ex);
    }
  }

  public void DeleteTag(string tagName)
  {
    try
    {
      Console.WriteLine($"Deleting tag '{tagName}'...");
      var (exitCode, _, error) = RunGitCommand($"tag -d {tagName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to delete tag '{tagName}': {error}");
      }

      Console.WriteLine($"✅ Tag '{tagName}' deleted successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to delete tag: {ex.Message}", ex);
    }
  }

  public void DeleteRemoteTag(string tagName, string remote = "origin")
  {
    try
    {
      Console.WriteLine($"Deleting remote tag '{tagName}' from {remote}...");
      var (exitCode, _, error) = RunGitCommand($"push {remote} --delete refs/tags/{tagName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to delete remote tag '{tagName}' from {remote}: {error}");
      }

      Console.WriteLine($"✅ Remote tag '{tagName}' deleted successfully from {remote}");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to delete remote tag: {ex.Message}", ex);
    }
  }

  public List<string> GetTags()
  {
    try
    {
      var (exitCode, output, error) = RunGitCommand("tag", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to get tags: {error}");
      }

      var tags = new List<string>();
      foreach (var tag in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
      {
        if (!string.IsNullOrWhiteSpace(tag))
        {
          tags.Add(tag);
        }
      }

      return tags;
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to get tags: {ex.Message}", ex);
    }
  }

  public string GetTagMessage(string tagName)
  {
    try
    {
      var (exitCode, output, error) = RunGitCommand($"tag -l {tagName} --format='%(contents)'", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to get tag message for '{tagName}': {error}");
      }

      return output.Trim();
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to get tag message: {ex.Message}", ex);
    }
  }

  public string GetTagCommit(string tagName)
  {
    try
    {
      var (exitCode, output, error) = RunGitCommand($"rev-list -n 1 {tagName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to get commit for tag '{tagName}': {error}");
      }

      return output.Trim();
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to get tag commit: {ex.Message}", ex);
    }
  }

  public bool TagExists(string tagName)
  {
    try
    {
      var tags = GetTags();
      return tags.Contains(tagName);
    }
    catch
    {
      return false;
    }
  }

  public void PushTag(string tagName, string remote = "origin")
  {
    try
    {
      Console.WriteLine($"Pushing tag '{tagName}' to {remote}...");
      var (exitCode, _, error) = RunGitCommand($"push {remote} {tagName}", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to push tag '{tagName}' to {remote}: {error}");
      }

      Console.WriteLine($"✅ Tag '{tagName}' pushed successfully to {remote}");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to push tag: {ex.Message}", ex);
    }
  }

  public void PullTags(string remote = "origin")
  {
    try
    {
      Console.WriteLine($"Pulling tags from {remote}...");
      var (exitCode, output, error) = RunGitCommand($"fetch {remote} --tags", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to pull tags from {remote}: {error}");
      }

      Console.WriteLine("✅ Pull tags completed successfully");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to pull tags: {ex.Message}", ex);
    }
  }

  public void CreateLightweightTag(string tagName, string commit = "HEAD")
  {
    CreateTag(tagName, "", commit);
  }

  public void CreateAnnotatedTag(string tagName, string message, string commit = "HEAD")
  {
    CreateTag(tagName, message, commit);
  }

  public void Dispose()
  {
    // No resources to dispose
  }

  private void EnsureGitIdentity()
  {
    // Check if user.name is set
    var (nameExit, nameOutput, _) = RunGitCommand("config user.name", _repositoryPath);
    if (nameExit != 0 || string.IsNullOrWhiteSpace(nameOutput))
    {
      RunGitCommand(new[] { "config", "--local", "user.name", "ghb" }, _repositoryPath);
      Console.WriteLine("🔧 Set git user.name");
    }

    // Check if user.email is set
    var (emailExit, emailOutput, _) = RunGitCommand("config user.email", _repositoryPath);
    if (emailExit != 0 || string.IsNullOrWhiteSpace(emailOutput))
    {
      RunGitCommand(new[] { "config", "--local", "user.email", "ghb@localhost" }, _repositoryPath);
      Console.WriteLine("🔧 Set git user.email");
    }
  }

  public void CreateGitHubRepo(string name, bool isPrivate = true, string description = "")
  {
    try
    {
      // Ensure the repository path exists and is a git repository
      if (!Directory.Exists(_repositoryPath))
      {
        Directory.CreateDirectory(_repositoryPath);
      }

      // Initialize git repository if needed
      if (!IsGitRepository())
      {
        Console.WriteLine("🔧 Initializing git repository...");
        InitializeRepository();
      }

      // Ensure git identity is configured
      EnsureGitIdentity();

      // Create an empty commit if repository has no commits
      try
      {
        Console.WriteLine("📝 Creating initial empty commit...");

        // Check if we have any commits
        string? currentCommit;
        try
        {
          currentCommit = GetCurrentCommitHash();
        }
        catch
        {
          currentCommit = null;
        }

        if (string.IsNullOrEmpty(currentCommit) || currentCommit == "0000000000000000000000000000000000000000")
        {
          // First, ensure we have a main branch (git init might not create one)
          var (branchExitCode, branchOutput, branchError) = RunGitCommand("branch -M main", _repositoryPath);
          if (branchExitCode != 0 && !branchError.Contains("already exists"))
          {
            Console.WriteLine($"⚠️  Could not rename to main branch: {branchError}");
          }

          // Create initial commit with full error output
          var (commitExitCode, commitOutput, commitError) = RunGitCommand(new[] { "commit", "--allow-empty", "-m", "Initial commit" }, _repositoryPath);
          if (commitExitCode != 0)
          {
            var fullError = string.IsNullOrWhiteSpace(commitError) ? commitOutput : commitError;
            throw new InvalidOperationException($"Failed to create initial commit: {fullError}");
          }
          else
          {
            Console.WriteLine("✅ Initial commit created successfully");
          }
        }
        else
        {
          Console.WriteLine("ℹ️  Repository already has commits");
        }
      }
      catch (Exception ex)
      {
        Console.WriteLine($"⚠️  Warning: Could not create initial commit: {ex.Message}");
      }

      Console.WriteLine($"🚀 Creating GitHub repository: {name}");

      // Build gh command arguments
      var args = new List<string> { "repo", "create", name };
      args.Add(isPrivate ? "--private" : "--public");

      if (!string.IsNullOrWhiteSpace(description))
      {
        args.Add("--description");
        args.Add(description);
      }

      // Only add push options if we have commits
      var shouldPush = false;
      try
      {
        var currentCommit = GetCurrentCommitHash();
        if (!string.IsNullOrEmpty(currentCommit) && currentCommit != "0000000000000000000000000000000000000000")
        {
          shouldPush = true;
        }
      }
      catch
      {
        // If we can't get commit hash, just create without pushing
      }

      // Check if origin remote already exists
      var remotes = GetRemotes();
      var hasOriginRemote = remotes.Contains("origin");

      int exitCode;
      string output, error;

      // Check if GitHub repo already exists
      var username = GetGitHubUsername();
      var repoExists = DoesGitHubRepoExist(username, name);
      if (repoExists)
      {
        Console.WriteLine($"ℹ️  GitHub repository '{name}' already exists");

        // Check if local folder is empty (no files except .git)
        var isLocalEmpty = IsDirectoryEmpty(_repositoryPath);

        if (isLocalEmpty)
        {
          // Remote exists and local is empty - fetch remote history
          Console.WriteLine("📥 Fetching remote repository history...");
          var remoteUrl = $"https://github.com/{username}/{name}.git";

          // Add remote
          AddRemote("origin", remoteUrl);

          // Fetch and reset to remote main
          var (fetchExit, _, fetchError) = RunGitCommand(new[] { "fetch", "origin", "main" }, _repositoryPath);
          if (fetchExit != 0)
          {
            Console.WriteLine($"⚠️  Fetch warning: {fetchError}");
          }
          else
          {
            // Reset to remote main
            var (resetExit, _, resetError) = RunGitCommand(new[] { "reset", "--hard", "origin/main" }, _repositoryPath);
            if (resetExit != 0)
            {
              Console.WriteLine($"⚠️  Reset warning: {resetError}");
            }
            else
            {
              Console.WriteLine("✅ Fetched remote repository history");
            }
          }
        }
        else
        {
          // Local has content, add remote and sync
          if (!hasOriginRemote)
          {
            var remoteUrl = $"https://github.com/{username}/{name}.git";
            Console.WriteLine($"🔗 Adding origin remote...");
            AddRemote("origin", remoteUrl);
          }

          // If we have commits, push them. Otherwise create initial commit and push
          if (shouldPush)
          {
            // Pull with --allow-unrelated-histories to merge divergent histories
            try
            {
              Console.WriteLine("📥 Pulling remote changes...");
              var (pullExit, _, pullError) = RunGitCommand(new[] { "pull", "origin", "main", "--allow-unrelated-histories" }, _repositoryPath);
              if (pullExit != 0)
              {
                Console.WriteLine($"⚠️  Pull warning: {pullError}");
              }
              else
              {
                Console.WriteLine("✅ Pulled latest changes");
              }
            }
            catch (Exception pullEx)
            {
              Console.WriteLine($"⚠️  Pull failed: {pullEx.Message}");
            }

            Console.WriteLine("🚀 Pushing to remote repository...");
            Push("origin", "main");
          }
          else
          {
            // Create initial commit and push
            Console.WriteLine("📝 Creating initial commit...");
            var (commitExitCode, commitOutput, commitError) = RunGitCommand(new[] { "commit", "--allow-empty", "-m", "Initial commit" }, _repositoryPath);
            if (commitExitCode != 0)
            {
              var fullError = string.IsNullOrWhiteSpace(commitError) ? commitOutput : commitError;
              throw new InvalidOperationException($"Failed to create initial commit: {fullError}");
            }
            Console.WriteLine("✅ Initial commit created");

            // Pull with --allow-unrelated-histories before pushing
            try
            {
              Console.WriteLine("📥 Pulling remote changes...");
              var (pullExit, _, pullError) = RunGitCommand(new[] { "pull", "origin", "main", "--allow-unrelated-histories" }, _repositoryPath);
              if (pullExit != 0)
              {
                Console.WriteLine($"⚠️  Pull warning: {pullError}");
              }
              else
              {
                Console.WriteLine("✅ Pulled latest changes");
              }
            }
            catch (Exception pullEx)
            {
              Console.WriteLine($"⚠️  Pull failed: {pullEx.Message}");
            }

            Console.WriteLine("🚀 Pushing to remote repository...");
            Push("origin", "main");
          }
        }

        Console.WriteLine($"   URL: https://github.com/{username}/{name}");
        return;
      }

      if (shouldPush && !hasOriginRemote)
      {
        // Local repo has commits but no origin: create remote repo without --source
        Console.WriteLine($"🔧 Creating remote repository: gh {string.Join(" ", args)}");
        (exitCode, output, error) = RunGhCommand(args, _repositoryPath);

        if (exitCode != 0)
        {
          throw new InvalidOperationException($"Failed to create GitHub repository: {error}");
        }

        Console.WriteLine($"✅ GitHub repository '{name}' created successfully");
        Console.WriteLine($"   URL: https://github.com/{username}/{name}");

        // Add origin remote and push
        var remoteUrl = $"https://github.com/{username}/{name}.git";
        Console.WriteLine($"🔗 Adding origin remote...");
        AddRemote("origin", remoteUrl);

        Console.WriteLine("🚀 Pushing to remote repository...");
        Push("origin", "main");
      }
      else if (shouldPush && hasOriginRemote)
      {
        // Origin already exists, just create repo (don't use --source as it conflicts)
        Console.WriteLine($"🔧 Creating remote repository: gh {string.Join(" ", args)}");
        (exitCode, output, error) = RunGhCommand(args, _repositoryPath);

        if (exitCode != 0)
        {
          throw new InvalidOperationException($"Failed to create GitHub repository: {error}");
        }

        Console.WriteLine($"✅ GitHub repository '{name}' created successfully");
        Console.WriteLine($"   URL: https://github.com/{GetGitHubUsername()}/{name}");

        // Push to existing origin
        Console.WriteLine("🚀 Pushing to existing remote repository...");
        Push("origin", "main");
      }
      else
      {
        // Fresh repo with no commits: use --source to let gh handle everything
        args.Add("--source=.");
        Console.WriteLine($"🔧 Running command: gh {string.Join(" ", args)}");
        (exitCode, output, error) = RunGhCommand(args, _repositoryPath);

        if (exitCode != 0)
        {
          throw new InvalidOperationException($"Failed to create GitHub repository: {error}");
        }

        Console.WriteLine($"✅ GitHub repository '{name}' created successfully");
        Console.WriteLine($"   URL: https://github.com/{GetGitHubUsername()}/{name}");
      }
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to create GitHub repository: {ex.Message}", ex);
    }
  }

  public string GetGitHubUsername()
  {
    try
    {
      // Try without jq first (more compatible)
      var (exitCode, output, error) = RunGhCommand("api user", _repositoryPath);

      if (exitCode != 0)
      {
        throw new InvalidOperationException($"Failed to get GitHub user info: {error}");
      }

      // Parse the JSON response to extract login
      var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
      foreach (var line in lines)
      {
        if (line.StartsWith("\"login\":", StringComparison.Ordinal))
        {
          var login = line.Split(':')[1].Trim().Trim('"', ',');
          return login;
        }
      }

      // Fallback: try with jq if available
      var (jqExitCode, jqOutput, jqError) = RunGhCommand(new[] { "api", "user", "--jq", ".login" }, _repositoryPath);
      if (jqExitCode == 0)
      {
        return jqOutput.Trim();
      }

      throw new InvalidOperationException("Could not parse GitHub username from API response");
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to get GitHub username: {ex.Message}", ex);
    }
  }

  public bool IsGitHubCliInstalled()
  {
    try
    {
      var (exitCode, _, _) = RunGhCommand("--version", _repositoryPath);
      return exitCode == 0;
    }
    catch
    {
      return false;
    }
  }

  private bool DoesGitHubRepoExist(string username, string repoName)
  {
    try
    {
      var (exitCode, _, _) = RunGhCommand(new[] { "repo", "view", $"{username}/{repoName}" }, _repositoryPath);
      return exitCode == 0;
    }
    catch
    {
      return false;
    }
  }

  private bool IsDirectoryEmpty(string path)
  {
    if (!Directory.Exists(path))
      return true;

    // Get all files and directories except .git
    var entries = Directory.GetFileSystemEntries(path)
      .Where(e => !e.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
      .ToList();

    return entries.Count == 0;
  }
}
