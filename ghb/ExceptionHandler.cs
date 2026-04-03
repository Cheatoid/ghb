using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ghb;

public static class ExceptionHandler
{
  private static readonly Lock _lock = new();
  private static readonly string _logDirectory;
  private static readonly string _crashLogPath;
  private static volatile bool _initialized = false;

  static ExceptionHandler()
  {
    _logDirectory = Path.Combine(
      Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
      "ghb",
      "logs"
    );
    _crashLogPath = Path.Combine(_logDirectory, $"crash_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json");
  }

  public static void Initialize()
  {
    if (_initialized) return;

    lock (_lock)
    {
      if (_initialized) return;

      try
      {
        // Ensure log directory exists
        Directory.CreateDirectory(_logDirectory);

        // Set up global exception handlers
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        // Configure trace listeners for better debugging
        Trace.Listeners.Clear();
        Trace.Listeners.Add(new ConsoleTraceListener());
        Trace.Listeners.Add(new TextWriterTraceListener(Path.Combine(_logDirectory, "trace.log")));

#if DEBUG
        Trace.AutoFlush = true;
#endif

        _initialized = true;
#if DEBUG
        Logger.Info("Exception handler initialized successfully");
#endif
      }
      catch (Exception ex)
      {
        Console.WriteLine($"CRITICAL: Failed to initialize exception handler: {ex.Message}");
        // Continue execution - don't fail the app
      }
    }
  }

  private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
  {
    var exception = e.ExceptionObject as Exception;
    var isTerminating = e.IsTerminating;

    HandleCriticalException(exception, isTerminating, "UnhandledException");
  }

  private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
  {
    var exception = e.Exception?.GetBaseException() ?? e.Exception;

    // Log but don't terminate for task exceptions
    HandleException(exception, "UnobservedTaskException", terminate: false);

    // Mark as observed to prevent process termination
    e.SetObserved();
  }

  public static void HandleException(Exception? exception, string context, bool terminate = false)
  {
    if (exception == null) return;

    try
    {
      // Log the exception
      LogException(exception, context);

      // Show user-friendly message
      ShowUserFriendlyMessage(exception, context);

      // Generate crash report if critical
      if (terminate || IsCriticalException(exception))
      {
        GenerateCrashReport(exception, context);
      }

      // Terminate if requested
      if (terminate)
      {
        Logger.Error($"Application terminating due to critical error in {context}");
        Environment.Exit(1);
      }
    }
    catch (Exception handlerEx)
    {
      // Last resort - if exception handler fails
      Console.WriteLine($"CRITICAL: Exception handler failed: {handlerEx.Message}");
      Console.WriteLine($"Original exception: {exception?.Message}");

      if (terminate)
      {
        Environment.Exit(1);
      }
    }
  }

  private static void HandleCriticalException(Exception? exception, bool isTerminating, string context)
  {
    HandleException(exception, context, terminate: isTerminating);
  }

  private static void LogException(Exception exception, string context)
  {
    try
    {
      var logEntry = new
      {
        Timestamp = DateTime.UtcNow,
        Context = context,
        ExceptionType = exception.GetType().Name,
        Message = exception.Message,
        StackTrace = exception.StackTrace,
        Source = exception.Source,
        InnerException = exception.InnerException?.Message,
        EnvironmentInfo = GetEnvironmentInfo(),
        ProcessInfo = GetProcessInfo()
      };

      var json = JsonSerializer.Serialize(logEntry, new JsonSerializerOptions
      {
        WriteIndented = true
      });

      // Write to log file
      var logPath = Path.Combine(_logDirectory, $"error_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json");
      File.WriteAllText(logPath, json);

      // Also log with our logger
      Logger.Error($"Exception in {context}: {exception.Message}");
      Logger.Debug($"Full exception details: {json}");
    }
    catch
    {
      // If logging fails, at least write to console
      Console.WriteLine($"ERROR: Failed to log exception: {exception.Message}");
    }
  }

  private static void ShowUserFriendlyMessage(Exception exception, string context)
  {
    try
    {
      var userMessage = GetUserFriendlyMessage(exception);
      var severity = GetSeverity(exception);

      Console.WriteLine();
      Console.WriteLine($"🚨 {severity} Error occurred");
      Console.WriteLine("========================");
      Console.WriteLine($"Context: {context}");
      Console.WriteLine($"Message: {userMessage}");

      if (severity == "Critical")
      {
        Console.WriteLine("The application needs to restart.");
        Console.WriteLine("A crash report has been generated for debugging.");
      }
      else
      {
        Console.WriteLine("The application will continue running.");
      }

      Console.WriteLine();

      // In debug mode, show full exception
#if DEBUG
      Console.WriteLine("Debug Information:");
      Console.WriteLine($"Exception Type: {exception.GetType().Name}");
      Console.WriteLine($"Full Message: {exception.Message}");
      Console.WriteLine($"Stack Trace: {exception.StackTrace}");
      Console.WriteLine();
#endif
    }
    catch
    {
      Console.WriteLine($"An error occurred: {exception.Message}");
    }
  }

  private static void GenerateCrashReport(Exception exception, string context)
  {
    try
    {
      var crashReport = new
      {
        Timestamp = DateTime.UtcNow,
        Context = context,
        Exception = new
        {
          Type = exception.GetType().Name,
          Message = exception.Message,
          StackTrace = exception.StackTrace,
          Source = exception.Source,
          InnerExceptions = GetInnerExceptions(exception)
        },
        Environment = GetEnvironmentInfo(),
        Process = GetProcessInfo(),
        System = GetSystemInfo(),
        Application = GetApplicationInfo()
      };

      var json = JsonSerializer.Serialize(crashReport, new JsonSerializerOptions
      {
        WriteIndented = true
      });

      File.WriteAllText(_crashLogPath, json);

#if DEBUG
      Console.WriteLine($"📄 Crash report saved to: {_crashLogPath}");
      Logger.Info($"Crash report generated: {_crashLogPath}");
#else
      Console.WriteLine($"📄 Crash report generated for debugging: {_crashLogPath}");
#endif
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to generate crash report: {ex.Message}");
    }
  }

  private static string GetUserFriendlyMessage(Exception exception)
  {
    return exception switch
    {
      UnauthorizedAccessException => "Permission denied. Please check file/folder permissions.",
      DirectoryNotFoundException => "Directory not found. Please verify the path exists.",
      FileNotFoundException => "File not found. Please verify the file exists.",
      IOException => "File system error. Please check disk space and file permissions.",
      TimeoutException => "Operation timed out. Please try again.",
      OperationCanceledException => "Operation was cancelled.",
      ArgumentException or ArgumentNullException => "Invalid argument provided. Please check your input.",
      InvalidOperationException => "Invalid operation. The current state doesn't allow this operation.",
      HttpRequestException => "Network error. Please check your internet connection.",
      _ => exception.Message
    };
  }

  private static string GetSeverity(Exception exception)
  {
    if (IsCriticalException(exception))
      return "Critical";

    return exception switch
    {
      UnauthorizedAccessException => "Warning",
      DirectoryNotFoundException => "Warning",
      FileNotFoundException => "Warning",
      TimeoutException => "Warning",
      _ => "Error"
    };
  }

  private static bool IsCriticalException(Exception exception)
  {
    return exception is OutOfMemoryException ||
           exception is StackOverflowException ||
           exception is AccessViolationException ||
           exception is ThreadAbortException ||
           exception.InnerException is OutOfMemoryException;
  }

  private static object GetEnvironmentInfo()
  {
    return new
    {
      OSVersion = Environment.OSVersion.ToString(),
      MachineName = Environment.MachineName,
      UserName = Environment.UserName,
      WorkingDirectory = Environment.CurrentDirectory,
      CommandLine = Environment.CommandLine,
      ProcessorCount = Environment.ProcessorCount,
      SystemPageSize = Environment.SystemPageSize,
      Is64BitProcess = Environment.Is64BitProcess,
      Is64BitOperatingSystem = Environment.Is64BitOperatingSystem
    };
  }

  private static object GetProcessInfo()
  {
    var process = Process.GetCurrentProcess();
    return new
    {
      ProcessId = process.Id,
      ProcessName = process.ProcessName,
      StartTime = process.StartTime,
      WorkingSet = process.WorkingSet64,
      VirtualMemory = process.VirtualMemorySize64,
      Threads = process.Threads.Count,
      Responding = process.Responding
    };
  }

  private static object GetSystemInfo()
  {
    return new
    {
      CLRVersion = Environment.Version.ToString(),
      Runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
      GC = new
      {
        TotalMemory = GC.GetTotalMemory(false),
        MaxGeneration = GC.MaxGeneration,
        GCLatencyMode = System.Runtime.GCSettings.LatencyMode.ToString()
      }
    };
  }

  private static object GetApplicationInfo()
  {
    var assembly = System.Reflection.Assembly.GetExecutingAssembly();
    return new
    {
      Version = assembly.GetName().Version?.ToString(),
      Location = assembly.Location,
      Compiled = File.GetLastWriteTime(assembly.Location)
    };
  }

  private static List<object> GetInnerExceptions(Exception exception)
  {
    var innerExceptions = new List<object>();
    var current = exception.InnerException;

    while (current != null)
    {
      innerExceptions.Add(new
      {
        Type = current.GetType().Name,
        Message = current.Message,
        Source = current.Source
      });
      current = current.InnerException;
    }

    return innerExceptions;
  }

  public static void Shutdown()
  {
    try
    {
      // Flush any pending logs
      Trace.Flush();
#if DEBUG
      Logger.Info("Exception handler shutting down");
#endif
    }
    catch
    {
      // Ignore shutdown errors
    }
  }
}
