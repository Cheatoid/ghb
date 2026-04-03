using System;
using System.Threading;
using System.Threading.Tasks;

namespace ghb;

public class UnpushedCommitsTimer : IDisposable
{
  private readonly SimpleGitService _gitService;
  private readonly TimeSpan _checkInterval;
  private readonly string _remote;
  private readonly string _branch;
  private readonly bool _autoPush;
  private PeriodicTimer? _timer;
  private CancellationTokenSource _cancellationTokenSource;
  private bool _isRunning;
  private bool _hasUnpushedCommits;

  public event EventHandler<bool>? UnpushedCommitsChanged;

  public UnpushedCommitsTimer(SimpleGitService gitService, TimeSpan checkInterval, string remote = "origin", string branch = "main", bool autoPush = false)
  {
    _gitService = gitService ?? throw new ArgumentNullException(nameof(gitService));
    _checkInterval = checkInterval;
    _remote = remote;
    _branch = branch;
    _autoPush = autoPush;
    _cancellationTokenSource = new CancellationTokenSource();
  }

  public async Task StartAsync()
  {
    if (_isRunning)
      return;

    _isRunning = true;
    _timer = new PeriodicTimer(_checkInterval);

    Console.WriteLine($"🕐 Starting unpushed commits timer (checking every {_checkInterval.TotalMinutes:F1} minutes)...");

    try
    {
      // Initial check
      await CheckUnpushedCommitsAsync();

      // Start periodic checks
      while (_isRunning && await _timer.WaitForNextTickAsync(_cancellationTokenSource.Token))
      {
        await CheckUnpushedCommitsAsync();
      }
    }
    catch (OperationCanceledException)
    {
      // Expected when stopping
    }
    finally
    {
      _isRunning = false;
    }
  }

  public void Stop()
  {
    if (!_isRunning)
      return;

    _isRunning = false;
    _cancellationTokenSource.Cancel();
    _timer?.Dispose();
    Console.WriteLine("🛑 Unpushed commits timer stopped");
  }

  private async Task CheckUnpushedCommitsAsync()
  {
    try
    {
      if (!_gitService.IsGitRepository())
      {
        if (_hasUnpushedCommits)
        {
          _hasUnpushedCommits = false;
          UnpushedCommitsChanged?.Invoke(this, false);
          Console.WriteLine("📂 Not a git repository - timer deactivated");
        }
        return;
      }

      var hasUnpushed = _gitService.HasUnpushedCommits(_remote, _branch);

      if (hasUnpushed != _hasUnpushedCommits)
      {
        _hasUnpushedCommits = hasUnpushed;
        UnpushedCommitsChanged?.Invoke(this, hasUnpushed);

        if (hasUnpushed)
        {
          Console.WriteLine($"⚠️  Unpushed commits detected on {_gitService.GetCurrentBranch()} branch!");

          if (_autoPush)
          {
            try
            {
              Console.WriteLine($"🚀 Auto-pushing to {_remote}/{_branch}...");
              _gitService.Push(_remote, _branch);
              Console.WriteLine("✅ Auto-push completed successfully");

              // Check again to see if push resolved the issue
              await Task.Delay(1000); // Brief delay for git to update
              var stillHasUnpushed = _gitService.HasUnpushedCommits(_remote, _branch);
              if (!stillHasUnpushed)
              {
                _hasUnpushedCommits = false;
                UnpushedCommitsChanged?.Invoke(this, false);
                Console.WriteLine("✅ All commits are now pushed");
              }
            }
            catch (Exception pushEx)
            {
              Console.WriteLine($"❌ Auto-push failed: {pushEx.Message}");
              Console.WriteLine($"   Run 'git push {_remote} {_branch}' manually to sync changes");
            }
          }
          else
          {
            Console.WriteLine($"   Run 'git push {_remote} {_branch}' to sync changes");
          }
        }
        else
        {
          Console.WriteLine("✅ All commits are pushed - timer deactivated");
        }
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"❌ Error checking unpushed commits: {ex.Message}");
    }

    await Task.CompletedTask;
  }

  public bool HasUnpushedCommits => _hasUnpushedCommits;

  public void Dispose()
  {
    Stop();
    _cancellationTokenSource.Dispose();
    _timer?.Dispose();
  }
}
