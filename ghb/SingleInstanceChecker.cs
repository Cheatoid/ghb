using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace ghb;

public static class SingleInstanceChecker
{
  private const int Port = 38401; // Arbitrary port for single-instance communication
  private const string AppName = "GitBoxAgent";

  public static bool IsFirstInstance()
  {
    try
    {
      if (OperatingSystem.IsWindows())
      {
        return CheckWindowsInstance();
      }
      return CheckUnixInstance();
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Warning: Single instance check failed: {ex.Message}");
      return true; // Allow running if check fails
    }
  }

  private static bool CheckWindowsInstance()
  {
    var lockFile = Path.Combine(Path.GetTempPath(), $"{AppName}.lock");

    try
    {
      // Try to create and lock a file
      using var fs = new FileStream(lockFile, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
      using var writer = new StreamWriter(fs);
      writer.WriteLine($"{Environment.ProcessId}");
      writer.Flush();

      return true;
    }
    catch (IOException)
    {
      // File is locked by another instance
      try
      {
        if (File.Exists(lockFile))
        {
          var pidInfo = File.ReadAllText(lockFile);
          Console.WriteLine($"Another instance is already running (PID: {pidInfo.Trim()})");

          // Try to bring existing instance to focus
          NotifyExistingInstance();
        }
      }
      catch
      {
        // Ignore errors reading lock file
      }

      return false;
    }
  }

  private static bool CheckUnixInstance()
  {
    var lockDir = Path.Combine(Path.GetTempPath(), AppName);
    var lockFile = Path.Combine(lockDir, "instance.lock");

    try
    {
      // Ensure lock directory exists
      if (!Directory.Exists(lockDir))
      {
        Directory.CreateDirectory(lockDir);
      }

      // Try to create lock file with O_EXCL (atomic operation)
      using var fs = new FileStream(lockFile, FileMode.CreateNew, FileAccess.Write, FileShare.None);
      using var writer = new StreamWriter(fs);
      writer.WriteLine($"{Environment.ProcessId}");
      writer.Flush();

      // Set up cleanup on exit
      AppDomain.CurrentDomain.ProcessExit += (s, e) => CleanupUnixLock(lockFile);

      return true;
    }
    catch (IOException)
    {
      // Lock file exists - another instance is running
      try
      {
        if (File.Exists(lockFile))
        {
          var pidInfo = File.ReadAllText(lockFile).Trim();
          if (int.TryParse(pidInfo, out var existingPid))
          {
            Console.WriteLine($"Another instance is already running (PID: {existingPid})");

            // Try to send SIGTERM to existing process to bring it to foreground
            try
            {
              var existingProcess = Process.GetProcessById(existingPid);
              if (!existingProcess.HasExited)
              {
                // On Unix, we can send SIGTERM by killing the process
                if (OperatingSystem.IsWindows())
                {
                  // On Windows, bring the window to foreground instead
                  existingProcess.Refresh();
                  // Note: Bringing window to foreground would require additional Win32 API calls
                  // For now, just notify the user
                  Console.WriteLine("Please switch to the existing application window.");
                }
                else
                {
                  // On Unix systems, use Process.Kill() which sends SIGTERM
                  existingProcess.Kill();
                }
              }
            }
            catch (Exception)
            {
              // Process might not exist or we don't have permission
            }
          }
        }
      }
      catch
      {
        // Ignore errors reading lock file
      }

      return false;
    }
  }

  private static void CleanupUnixLock(string lockFile)
  {
    try
    {
      if (File.Exists(lockFile))
      {
        File.Delete(lockFile);
      }
    }
    catch
    {
      // Ignore cleanup errors
    }
  }

  private static void NotifyExistingInstance()
  {
    try
    {
      // Try to send a message to existing instance via localhost socket
      using var client = new TcpClient();
      client.Connect("localhost", Port);

      using var stream = client.GetStream();
      var message = Encoding.UTF8.GetBytes("SHOW_WINDOW");
      stream.Write(message, 0, message.Length);
    }
    catch
    {
      // No existing instance listening or connection failed
    }
  }

  public static void StartMessageListener()
  {
    Task.Run(async () =>
    {
      try
      {
        var listener = new TcpListener(IPAddress.Loopback, Port);
        listener.Start();

        while (true)
        {
          try
          {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);

            var message = await reader.ReadToEndAsync();
            if (message.Contains("SHOW_WINDOW"))
            {
              // Bring window to foreground (platform-specific)
              BringToForeground();
            }
          }
          catch
          {
            // Ignore client connection errors
          }
        }
      }
      catch
      {
        // Ignore listener errors
      }
    });
  }

  private static void BringToForeground()
  {
    try
    {
      if (OperatingSystem.IsWindows())
      {
        WindowsPlatformService.BringWindowToForeground();
      }
      else
      {
        UnixPlatformService.BringTerminalToForeground();
      }
    }
    catch
    {
      // Ignore foreground errors
    }
  }

  public static void Cleanup()
  {
    try
    {
      if (OperatingSystem.IsWindows())
      {
        var lockFile = Path.Combine(Path.GetTempPath(), $"{AppName}.lock");
        if (File.Exists(lockFile))
        {
          File.Delete(lockFile);
        }
      }
      else
      {
        var lockFile = Path.Combine(Path.GetTempPath(), AppName, "instance.lock");
        CleanupUnixLock(lockFile);
      }
    }
    catch
    {
      // Ignore cleanup errors
    }
  }
}
