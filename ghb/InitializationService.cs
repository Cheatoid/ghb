#if LibGit2Sharp

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ghb;

public class InitializationService
{
  private readonly GitHubService _gitHubService;
  private readonly Lock _lock = new();

  public InitializationService()
  {
    _gitHubService = new GitHubService();
  }

  public async Task<bool> InitializeAsync(string path, bool useGitHub = true)
  {
    try
    {
      Console.WriteLine("🚀 Welcome to Box Agent - First Time Setup");
      Console.WriteLine("=====================================");
      Console.WriteLine();

      // Validate and prepare the directory
      if (!await PrepareDirectoryAsync(path))
        return false;

      // Initialize Git repository
      if (!await InitializeGitRepositoryAsync(path))
        return false;

      // Set up GitHub integration if requested
      if (useGitHub)
      {
        if (!await SetupGitHubIntegrationAsync(path))
          return false;
      }

      Console.WriteLine();
      Console.WriteLine("✅ Initialization completed successfully!");
      Console.WriteLine();
      Console.WriteLine("📋 Next steps:");
      Console.WriteLine($"   1. Navigate to your directory: cd {path}");
      Console.WriteLine("   2. Add files and start watching: ghb watch --tray");
      Console.WriteLine("   3. Or add multiple directories: ghb add <path>");
      Console.WriteLine();

      return true;
    }
    catch (Exception ex)
    {
      Console.WriteLine($"❌ Initialization failed: {ex.Message}");
      return false;
    }
  }

  private async Task<bool> PrepareDirectoryAsync(string path)
  {
    Console.WriteLine("📁 Preparing directory...");

    // Get absolute path
    var fullPath = Path.GetFullPath(path);

    // Validate path
    var validation = PathValidator.ValidateRepositoryPath(fullPath, nameof(path));
    if (!validation.IsValid)
    {
      Console.WriteLine($"❌ Invalid path: {validation.FullErrorMessage}");
      return false;
    }

    // Create directory if it doesn't exist
    if (!Directory.Exists(fullPath))
    {
      Console.WriteLine($"📁 Creating directory: {fullPath}");
      Directory.CreateDirectory(fullPath);
    }
    else
    {
      Console.WriteLine($"📁 Using existing directory: {fullPath}");
    }

    // Check if it's already a Git repository
    var gitService = new GitService(fullPath);
    if (gitService.IsGitRepository())
    {
      Console.WriteLine("⚠️  Directory is already a Git repository");
      Console.Write("❓ Do you want to continue with this repository? (y/N): ");
      var response = Console.ReadLine()?.ToLowerInvariant();

      if (response != "y" && response != "yes")
      {
        Console.WriteLine("❌ Initialization cancelled");
        return false;
      }
    }

    return true;
  }

  private async Task<bool> InitializeGitRepositoryAsync(string path)
  {
    try
    {
      Console.WriteLine("🔧 Initializing Git repository...");

      var gitService = new GitService(path);

      if (!gitService.IsGitRepository())
      {
        gitService.InitializeRepository();
        Console.WriteLine("✅ Git repository initialized");
      }
      else
      {
        Console.WriteLine("✅ Git repository already exists");
      }

      // Configure user info if not set
      await ConfigureGitUserAsync();

      // Create initial commit if repository is empty
      await CreateInitialCommitAsync(path);

      return true;
    }
    catch (Exception ex)
    {
      Console.WriteLine($"❌ Failed to initialize Git repository: {ex.Message}");
      return false;
    }
  }

  private async Task ConfigureGitUserAsync()
  {
    try
    {
      Console.WriteLine("👤 Configuring Git user...");

      // Check if user is already configured
      var nameResult = await RunCommandAsync("git", "config", "--global", "user.name");
      var emailResult = await RunCommandAsync("git", "config", "--global", "user.email");

      if (string.IsNullOrWhiteSpace(nameResult.Output))
      {
        Console.Write("📝 Enter your name for Git commits: ");
        var name = Console.ReadLine()?.Trim();
        if (!string.IsNullOrEmpty(name))
        {
          await RunCommandAsync("git", "config", "--global", "user.name", $"\"{name}\"");
          Console.WriteLine($"✅ Git name set to: {name}");
        }
      }

      if (string.IsNullOrWhiteSpace(emailResult.Output))
      {
        Console.Write("📧 Enter your email for Git commits: ");
        var email = Console.ReadLine()?.Trim();
        if (!string.IsNullOrEmpty(email))
        {
          await RunCommandAsync("git", "config", "--global", "user.email", $"\"{email}\"");
          Console.WriteLine($"✅ Git email set to: {email}");
        }
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"⚠️  Warning: Could not configure Git user: {ex.Message}");
    }
  }

  private async Task CreateInitialCommitAsync(string path)
  {
    try
    {
      var gitService = new GitService(path);

      if (!gitService.HasChanges())
        return;

      Console.WriteLine("📝 Creating initial commit...");

      gitService.AddAndCommit("Initial commit - Git Dropbox Agent setup");
      Console.WriteLine("✅ Initial commit created");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"⚠️  Warning: Could not create initial commit: {ex.Message}");
    }
  }

  private async Task<bool> SetupGitHubIntegrationAsync(string path)
  {
    Console.WriteLine("🔗 Setting up GitHub integration...");

    // Check if GitHub is already configured
    if (_gitHubService.IsConfigured())
    {
      Console.WriteLine("✅ GitHub already configured");
    }
    else
    {
      Console.WriteLine("🔧 GitHub not configured. Let's set it up...");
      Console.WriteLine();

      // Try GitHub CLI first
      Console.WriteLine("📋 Option 1: Use GitHub CLI (recommended)");
      Console.WriteLine("📋 Option 2: Use Personal Access Token");
      Console.WriteLine();

      Console.Write("❓ Use GitHub CLI? (Y/n): ");
      var useCli = Console.ReadLine()?.ToLowerInvariant();

      if (useCli != "n" && useCli != "no")
      {
        if (!await _gitHubService.ConfigureWithCliAsync())
        {
          Console.WriteLine("❌ GitHub CLI setup failed");
          return await SetupManualTokenAsync();
        }
      }
      else
      {
        return await SetupManualTokenAsync();
      }
    }

    // Create GitHub repository
    var repoName = Path.GetFileName(path);
    Console.WriteLine($"📁 Suggested repository name: {repoName}");
    Console.Write("❓ Use this name? (Y/n): ");

    var useSuggestedName = Console.ReadLine()?.ToLowerInvariant();
    if (useSuggestedName == "n" || useSuggestedName == "no")
    {
      Console.Write("📝 Enter repository name: ");
      repoName = Console.ReadLine()?.Trim() ?? repoName;
    }

    // Check if repository already exists
    if (await _gitHubService.RepositoryExistsAsync(repoName))
    {
      Console.WriteLine($"⚠️  Repository '{repoName}' already exists on GitHub");
      Console.Write("❓ Use existing repository? (Y/n): ");
      var useExisting = Console.ReadLine()?.ToLowerInvariant();

      if (useExisting == "n" || useExisting == "no")
      {
        Console.WriteLine("❌ Repository setup cancelled");
        return false;
      }

      var cloneUrl = await _gitHubService.GetRepositoryCloneUrlAsync(repoName);
      if (!string.IsNullOrEmpty(cloneUrl))
      {
        await AddRemoteAsync(path, cloneUrl);
        Console.WriteLine($"✅ Connected to existing repository: {cloneUrl}");
      }
    }
    else
    {
      Console.Write("❓ Create private repository? (Y/n): ");
      var makePrivate = Console.ReadLine()?.ToLowerInvariant();
      var isPrivate = makePrivate != "n" && makePrivate != "no";

      try
      {
        var cloneUrl = await _gitHubService.CreateRepositoryAsync(repoName, "Automatically created by Box Agent", isPrivate);
        await AddRemoteAsync(path, cloneUrl);
        Console.WriteLine($"✅ New repository created and connected: {cloneUrl}");
      }
      catch (Exception ex)
      {
        Console.WriteLine($"❌ Failed to create repository: {ex.Message}");
        return false;
      }
    }

    return true;
  }

  private async Task<bool> SetupManualTokenAsync()
  {
    Console.WriteLine("🔑 Setting up GitHub Personal Access Token...");
    Console.WriteLine("📋 To create a Personal Access Token:");
    Console.WriteLine("   1. Go to GitHub.com → Settings → Developer settings → Personal access tokens");
    Console.WriteLine("   2. Click 'Generate new token (classic)'");
    Console.WriteLine("   3. Select 'repo' scope");
    Console.WriteLine("   4. Generate and copy the token");
    Console.WriteLine();

    Console.Write("🔑 Enter your Personal Access Token: ");
    var token = Console.ReadLine()?.Trim();

    if (string.IsNullOrEmpty(token))
    {
      Console.WriteLine("❌ No token provided");
      return false;
    }

    return await _gitHubService.ConfigureManuallyAsync(token);
  }

  private async Task AddRemoteAsync(string path, string cloneUrl)
  {
    try
    {
      var gitService = new GitService(path);
      gitService.AddRemote("origin", cloneUrl);
      Console.WriteLine("✅ Remote 'origin' added");
    }
    catch (Exception ex)
    {
      Console.WriteLine($"⚠️  Warning: Could not add remote: {ex.Message}");
    }
  }

  private async Task<CommandResult> RunCommandAsync(string command, params string[] args)
  {
    var process = new System.Diagnostics.Process
    {
      StartInfo = new System.Diagnostics.ProcessStartInfo
      {
        FileName = command,
        Arguments = string.Join(" ", args),
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        CreateNoWindow = true
      }
    };

    process.Start();
    var output = await process.StandardOutput.ReadToEndAsync();
    var error = await process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();

    return new CommandResult
    {
      ExitCode = process.ExitCode,
      Output = output,
      Error = error
    };
  }

  private record CommandResult
  {
    public int ExitCode { get; init; }
    public string Output { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
  }
}

#endif
