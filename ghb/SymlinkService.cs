using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ghb;

public class SymlinkService
{
  private readonly string _repositoryPath;
  private readonly Dictionary<string, string> _linkedFolders;

  public SymlinkService(string repositoryPath)
  {
    _repositoryPath = Path.GetFullPath(repositoryPath);
    _linkedFolders = new Dictionary<string, string>();
    LoadLinkedFolders();
  }

  public void LinkFolder(string targetFolderPath)
  {
    // Validate target path
    var targetValidation = PathValidator.ValidatePath(targetFolderPath, nameof(targetFolderPath));
    if (!targetValidation.IsValid)
    {
      throw new ArgumentException(targetValidation.FullErrorMessage);
    }

    var targetPath = Path.GetFullPath(targetFolderPath);

    ValidateTargetPath(targetPath);

    var targetName = Path.GetFileName(targetPath);
    var repoTargetPath = Path.Combine(_repositoryPath, targetName);

    ValidateRepositoryPath(repoTargetPath);

    Console.WriteLine($"Moving folder from {targetPath} to {repoTargetPath}...");

    var tempBackupPath = string.Empty;
    try
    {
      // Create a backup path for rollback
      tempBackupPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

      // First, move the folder to temp location to ensure atomic operation
      Directory.Move(targetPath, tempBackupPath);

      // Then move from temp to repository
      Directory.Move(tempBackupPath, repoTargetPath);

      Console.WriteLine($"Creating symlink from {targetPath} to {repoTargetPath}...");

      if (OperatingSystem.IsWindows())
      {
        CreateDirectorySymlink(targetPath, repoTargetPath);
      }
      else
      {
        CreateSymbolicLink(targetPath, repoTargetPath);
      }

      // Verify the symlink was created correctly
      if (!IsSymlink(targetPath) || GetRealPath(targetPath) != repoTargetPath)
      {
        throw new InvalidOperationException("Symlink verification failed");
      }

      _linkedFolders[targetPath] = repoTargetPath;
      SaveLinkedFolders();

      Console.WriteLine($"Successfully linked folder: {targetName}");
      Console.WriteLine($"  Original location: {targetPath} (now symlink)");
      Console.WriteLine($"  Repository location: {repoTargetPath} (real folder)");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to create symlink: {ex.Message}");

      // Attempt rollback
      try
      {
        // Remove any partial symlink
        if (IsSymlink(targetPath))
        {
          try
          {
            var info = new DirectoryInfo(targetPath);
            info.Delete();
          }
          catch
          {
            // Ignore cleanup errors
          }
        }

        // Restore folder from repository if it exists there
        if (Directory.Exists(repoTargetPath) && !Directory.Exists(targetPath))
        {
          Directory.Move(repoTargetPath, targetPath);
          Console.WriteLine($"Rolled back: moved folder back to original location");
        }
        // Restore from temp backup if it exists
        else if (Directory.Exists(tempBackupPath) && !Directory.Exists(targetPath))
        {
          Directory.Move(tempBackupPath, targetPath);
          Console.WriteLine($"Rolled back: restored folder from backup");
        }
      }
      catch (Exception rollbackEx)
      {
        Console.WriteLine($"Failed to rollback: {rollbackEx.Message}");
        if (Directory.Exists(repoTargetPath))
        {
          Console.WriteLine($"Manual intervention required: folder is at {repoTargetPath}");
        }
        else if (Directory.Exists(tempBackupPath))
        {
          Console.WriteLine($"Manual intervention required: folder backup is at {tempBackupPath}");
        }
      }

      throw new InvalidOperationException($"Failed to link folder: {ex.Message}", ex);
    }
    finally
    {
      // Clean up temp backup if it still exists
      if (!string.IsNullOrEmpty(tempBackupPath) && Directory.Exists(tempBackupPath))
      {
        try
        {
          Directory.Delete(tempBackupPath, true);
        }
        catch
        {
          // Ignore cleanup errors
        }
      }
    }
  }

  private void ValidateTargetPath(string targetPath)
  {
    if (string.IsNullOrWhiteSpace(targetPath))
      throw new ArgumentException("Target path cannot be empty");

    if (!Directory.Exists(targetPath))
      throw new ArgumentException($"Target folder does not exist: {targetPath}");

    if (IsSymlink(targetPath))
      throw new ArgumentException($"Target path is already a symlink: {targetPath}");

    // Check if target is inside repository (would cause circular symlink)
    var fullTargetPath = Path.GetFullPath(targetPath);
    var fullRepoPath = Path.GetFullPath(_repositoryPath);

    if (fullTargetPath.StartsWith(fullRepoPath, StringComparison.OrdinalIgnoreCase))
      throw new ArgumentException("Cannot link folders that are already inside the repository");

    // Check if target is the repository itself
    if (string.Equals(fullTargetPath, fullRepoPath, StringComparison.OrdinalIgnoreCase))
      throw new ArgumentException("Cannot link the repository folder to itself");
  }

  private void ValidateRepositoryPath(string repoTargetPath)
  {
    if (Directory.Exists(repoTargetPath))
      throw new ArgumentException($"Folder already exists in repository: {repoTargetPath}");

    if (File.Exists(repoTargetPath))
      throw new ArgumentException($"A file with the same name already exists in repository: {repoTargetPath}");

    // Check if parent directory exists
    var parentDir = Path.GetDirectoryName(repoTargetPath);
    if (!Directory.Exists(parentDir))
      throw new ArgumentException($"Parent directory does not exist: {parentDir}");
  }

  public void UnlinkFolder(string symlinkPath)
  {
    var fullPath = Path.GetFullPath(symlinkPath);

    if (!IsSymlink(fullPath))
    {
      throw new ArgumentException($"Path is not a symlink: {fullPath}");
    }

    if (!_linkedFolders.ContainsKey(fullPath))
    {
      throw new ArgumentException($"Symlink not managed by this agent: {fullPath}");
    }

    var repoPath = _linkedFolders[fullPath];

    if (!Directory.Exists(repoPath))
    {
      throw new ArgumentException($"Repository folder does not exist: {repoPath}");
    }

    Console.WriteLine($"Removing symlink: {fullPath}");

    try
    {
      Directory.Delete(fullPath);

      Console.WriteLine($"Moving folder from {repoPath} back to {fullPath}...");
      Directory.Move(repoPath, fullPath);

      _linkedFolders.Remove(fullPath);
      SaveLinkedFolders();

      Console.WriteLine($"Successfully unlinked folder: {Path.GetFileName(fullPath)}");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to unlink: {ex.Message}");
      throw;
    }
  }

  public bool IsSymlink(string path)
  {
    if (!Directory.Exists(path))
      return false;

    var info = new DirectoryInfo(path);
    return info.Attributes.HasFlag(FileAttributes.ReparsePoint);
  }

  public string GetRealPath(string symlinkPath)
  {
    if (!IsSymlink(symlinkPath))
      return symlinkPath;

    return new DirectoryInfo(symlinkPath).ResolveLinkTarget(true)?.FullName ?? symlinkPath;
  }

  public IEnumerable<(string SymlinkPath, string RealPath)> GetLinkedFolders()
  {
    foreach (var kvp in _linkedFolders)
    {
      yield return (kvp.Key, kvp.Value);
    }
  }

  public void ValidateLinks()
  {
    var brokenLinks = new List<string>();

    foreach (var (symlinkPath, realPath) in _linkedFolders.ToList())
    {
      if (!Directory.Exists(symlinkPath) || !IsSymlink(symlinkPath))
      {
        Console.WriteLine($"Warning: Symlink no longer exists: {symlinkPath}");
        brokenLinks.Add(symlinkPath);
        continue;
      }

      if (!Directory.Exists(realPath))
      {
        Console.WriteLine($"Warning: Real folder no longer exists: {realPath}");
        brokenLinks.Add(symlinkPath);
        continue;
      }

      var resolvedPath = GetRealPath(symlinkPath);
      if (!string.Equals(resolvedPath, realPath, StringComparison.OrdinalIgnoreCase))
      {
        Console.WriteLine($"Warning: Symlink points to wrong location: {symlinkPath} -> {resolvedPath} (expected {realPath})");
        brokenLinks.Add(symlinkPath);
      }
    }

    foreach (var brokenLink in brokenLinks)
    {
      _linkedFolders.Remove(brokenLink);
    }

    if (brokenLinks.Count > 0)
    {
      SaveLinkedFolders();
      Console.WriteLine($"Removed {brokenLinks.Count} broken links from tracking");
    }
  }

  private void CreateDirectorySymlink(string symlinkPath, string targetPath)
  {
    var process = new System.Diagnostics.Process
    {
      StartInfo = new System.Diagnostics.ProcessStartInfo
      {
        FileName = "cmd.exe",
        Arguments = $"/c mklink /D \"{symlinkPath}\" \"{targetPath}\"",
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
      }
    };

    process.Start();
    process.WaitForExit();

    if (process.ExitCode != 0)
    {
      var error = process.StandardError.ReadToEnd();
      throw new InvalidOperationException($"Failed to create directory symlink: {error}");
    }
  }

  private void CreateSymbolicLink(string symlinkPath, string targetPath)
  {
    try
    {
      Directory.CreateSymbolicLink(symlinkPath, targetPath);
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"Failed to create symbolic link for {symlinkPath}: {ex.Message}", ex);
    }
  }

  private void LoadLinkedFolders()
  {
    var configPath = Path.Combine(_repositoryPath, ".ghb", "links.json");

    if (!File.Exists(configPath))
      return;

    try
    {
      var json = File.ReadAllText(configPath);
      var links = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json);

      if (links != null)
      {
        _linkedFolders.Clear();
        foreach (var kvp in links)
        {
          _linkedFolders[kvp.Key] = kvp.Value;
        }
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Warning: Failed to load linked folders configuration: {ex.Message}");
    }
  }

  private void SaveLinkedFolders()
  {
    var configDir = Path.Combine(_repositoryPath, ".ghb");
    var configPath = Path.Combine(configDir, "links.json");

    try
    {
      Directory.CreateDirectory(configDir);

      var json = System.Text.Json.JsonSerializer.Serialize(_linkedFolders, new System.Text.Json.JsonSerializerOptions
      {
        WriteIndented = true
      });

      File.WriteAllText(configPath, json);
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Warning: Failed to save linked folders configuration: {ex.Message}");
    }
  }
}
