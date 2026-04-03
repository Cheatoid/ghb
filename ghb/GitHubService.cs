using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ghb;

public class GitHubService
{
  private readonly HttpClient _httpClient;
  private readonly Lock _lock = new();
  private string? _personalAccessToken;
  private string? _username;

  public GitHubService()
  {
    _httpClient = new HttpClient();
    _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Box-Agent/1.0");
    _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github.v3+json"));
  }

  public bool IsConfigured()
  {
    lock (_lock)
    {
      return !string.IsNullOrEmpty(_personalAccessToken) && !string.IsNullOrEmpty(_username);
    }
  }

  public async Task<bool> ConfigureWithCliAsync()
  {
    try
    {
      Console.WriteLine("🔧 Configuring GitHub using GitHub CLI...");

      // Check if GitHub CLI is available
      var result = await RunCommandAsync("gh", "--version");
      if (result.ExitCode != 0)
      {
        Console.WriteLine("❌ GitHub CLI not found. Please install GitHub CLI first:");
        Console.WriteLine("   Download from: https://cli.github.com/");
        return false;
      }

      Console.WriteLine("✅ GitHub CLI found");

      // Get authenticated user
      var userResult = await RunCommandAsync("gh", "api", "user");
      if (userResult.ExitCode != 0)
      {
        Console.WriteLine("❌ Not authenticated with GitHub CLI. Please run: gh auth login");
        return false;
      }

      // Parse user info
      var userInfo = JsonSerializer.Deserialize<GitHubUser>(userResult.Output);
      if (userInfo?.Login == null)
      {
        Console.WriteLine("❌ Failed to parse user information");
        return false;
      }

      // Get auth token
      var tokenResult = await RunCommandAsync("gh", "auth", "token");
      if (tokenResult.ExitCode != 0)
      {
        Console.WriteLine("❌ Failed to get auth token");
        return false;
      }

      var token = tokenResult.Output.Trim();
      if (string.IsNullOrEmpty(token))
      {
        Console.WriteLine("❌ Empty auth token received");
        return false;
      }

      lock (_lock)
      {
        _username = userInfo.Login;
        _personalAccessToken = token;
      }

      Console.WriteLine($"✅ Successfully authenticated as {_username}");
      return true;
    }
    catch (Exception ex)
    {
      Console.WriteLine($"❌ Error configuring GitHub CLI: {ex.Message}");
      return false;
    }
  }

  public async Task<bool> ConfigureManuallyAsync(string personalAccessToken)
  {
    try
    {
      Console.WriteLine("🔧 Configuring GitHub manually...");

      _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", personalAccessToken);

      // Test the token and get user info
      var response = await _httpClient.GetAsync("https://api.github.com/user");
      if (!response.IsSuccessStatusCode)
      {
        Console.WriteLine($"❌ Invalid token: {response.StatusCode}");
        return false;
      }

      var userInfo = await response.Content.ReadFromJsonAsync<GitHubUser>();
      if (userInfo?.Login == null)
      {
        Console.WriteLine("❌ Failed to parse user information");
        return false;
      }

      lock (_lock)
      {
        _username = userInfo.Login;
        _personalAccessToken = personalAccessToken;
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", _personalAccessToken);
      }

      Console.WriteLine($"✅ Successfully authenticated as {_username}");
      return true;
    }
    catch (Exception ex)
    {
      Console.WriteLine($"❌ Error configuring manually: {ex.Message}");
      return false;
    }
  }

  public async Task<string> CreateRepositoryAsync(string name, string description, bool isPrivate)
  {
    if (!IsConfigured())
      throw new InvalidOperationException("GitHub service not configured");

    try
    {
      Console.WriteLine($"📁 Creating Box repository '{name}'...");

      // Create repository request as dictionary
      var repoRequest = new Dictionary<string, object>
      {
        ["name"] = name,
        ["description"] = description,
        ["private"] = isPrivate,
        ["auto_init"] = true,
        ["has_wiki"] = false,
        ["has_issues"] = false,
        ["has_projects"] = false,
        ["has_downloads"] = false
      };

      var response = await _httpClient.PostAsJsonAsync("https://api.github.com/user/repos", repoRequest);
      response.EnsureSuccessStatusCode();

      var repo = await response.Content.ReadFromJsonAsync<GitHubRepository>();

      Console.WriteLine($"✅ Box repository created: {repo?.HtmlUrl}");
      Console.WriteLine($"🔒 Private: {repo?.Private}");
      Console.WriteLine($"📝 Description: {repo?.Description}");

      if (repo?.CloneUrl == null)
        throw new InvalidOperationException("Failed to get repository URL");

      return repo.CloneUrl;
    }
    catch (Exception ex)
    {
      Console.WriteLine($"❌ Error creating Box repository: {ex.Message}");
      throw;
    }
  }

  public async Task<bool> RepositoryExistsAsync(string name)
  {
    if (!IsConfigured())
      return false;

    try
    {
      var response = await _httpClient.GetAsync($"https://api.github.com/repos/{_username}/{name}");
      return response.IsSuccessStatusCode;
    }
    catch
    {
      return false;
    }
  }

  public async Task<string?> GetRepositoryCloneUrlAsync(string name)
  {
    if (!IsConfigured())
      return null;

    try
    {
      var response = await _httpClient.GetAsync($"https://api.github.com/repos/{_username}/{name}");
      if (!response.IsSuccessStatusCode)
        return null;

      var responseJson = await response.Content.ReadAsStringAsync();
      var repo = JsonSerializer.Deserialize<GitHubRepository>(responseJson);
      return repo?.CloneUrl;
    }
    catch
    {
      return null;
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

  private record GitHubUser
  {
    [JsonPropertyName("login")] public string Login { get; init; } = string.Empty;
  }

  private record GitHubRepository
  {
    [JsonPropertyName("name")] public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")] public string Description { get; init; } = string.Empty;

    [JsonPropertyName("private")] public bool Private { get; init; }

    [JsonPropertyName("html_url")] public string HtmlUrl { get; init; } = string.Empty;

    [JsonPropertyName("clone_url")] public string CloneUrl { get; init; } = string.Empty;
  }
}
