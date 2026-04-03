using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace ghb;

public enum LogLevel
{
  Debug,
  Info,
  Warning,
  Error,
  Critical
}

public static class Logger
{
  private static readonly Lock _lock = new Lock();
  private static LogLevel _minLogLevel = LogLevel.Info;
  private static bool _logToFile = false;
  private static string? _logFilePath;

  public static void Initialize(LogLevel minLogLevel = LogLevel.Info, bool logToFile = false, string? logFilePath = null)
  {
    lock (_lock)
    {
      _minLogLevel = minLogLevel;
      _logToFile = logToFile;

      if (_logToFile && !string.IsNullOrEmpty(logFilePath))
      {
        try
        {
          var logDir = Path.GetDirectoryName(logFilePath);
          if (!string.IsNullOrEmpty(logDir) && !Directory.Exists(logDir))
          {
            Directory.CreateDirectory(logDir);
          }

          _logFilePath = logFilePath;

          // Write log header
          WriteToFile($"=== Git Dropbox Agent Log Started at {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");
        }
        catch (Exception ex)
        {
          Console.WriteLine($"Failed to initialize file logging: {ex.Message}");
          _logToFile = false;
        }
      }
    }
  }

  public static void Debug(string message, string? category = null)
  {
    Log(LogLevel.Debug, message, category);
  }

  public static void Info(string message, string? category = null)
  {
    Log(LogLevel.Info, message, category);
  }

  public static void Warning(string message, string? category = null)
  {
    Log(LogLevel.Warning, message, category);
  }

  public static void Error(string message, string? category = null, Exception? exception = null)
  {
    var fullMessage = exception != null
      ? $"{message} - Exception: {exception.Message}"
      : message;

    Log(LogLevel.Error, fullMessage, category);

    if (exception != null)
    {
      Log(LogLevel.Error, $"Stack Trace: {exception.StackTrace}", category);
    }
  }

  public static void Critical(string message, string? category = null, Exception? exception = null)
  {
    var fullMessage = exception != null
      ? $"{message} - Exception: {exception.Message}"
      : message;

    Log(LogLevel.Critical, fullMessage, category);

    if (exception != null)
    {
      Log(LogLevel.Critical, $"Stack Trace: {exception.StackTrace}", category);
    }
  }

  private static void Log(LogLevel level, string message, string? category)
  {
    if (level < _minLogLevel)
      return;

    lock (_lock)
    {
      var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
      var levelStr = level.ToString().ToUpper().PadRight(7);
      var categoryStr = category != null ? $"[{category}] " : "";
      var logMessage = $"{timestamp} {levelStr} {categoryStr}{message}";

      // Always log to console for errors and critical
      if (level >= LogLevel.Error)
      {
        Console.WriteLine(logMessage);
      }
      else if (level >= _minLogLevel)
      {
        // Only log to console if not in production mode or if it's important
        Console.WriteLine(logMessage);
      }

      // Log to file if enabled
      if (_logToFile && !string.IsNullOrEmpty(_logFilePath))
      {
        WriteToFile(logMessage);
      }

      // Log to Windows Event Log for critical errors
      if (level == LogLevel.Critical && OperatingSystem.IsWindows())
      {
        try
        {
          using var eventLog = new EventLog("Application") { Source = "GitDropboxAgent" };
          eventLog.WriteEntry(message, EventLogEntryType.Error, 1001);
        }
        catch
        {
          // Ignore event logging failures
        }
      }
    }
  }

  private static void WriteToFile(string message)
  {
    if (string.IsNullOrEmpty(_logFilePath))
      return;

    try
    {
      File.AppendAllText(_logFilePath, message + Environment.NewLine);
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to write to log file: {ex.Message}");
    }
  }

  public static void SetLogLevel(LogLevel level)
  {
    lock (_lock)
    {
      _minLogLevel = level;
    }
  }

  public static void LogOperation(string operation, string details, TimeSpan duration)
  {
    Info($"{operation} completed in {duration.TotalMilliseconds:F0}ms - {details}", "Performance");
  }

  public static void LogFileOperation(string operation, string filePath, long fileSize = 0)
  {
    var sizeInfo = fileSize > 0 ? $" ({fileSize:N0} bytes)" : "";
    Info($"{operation}: {filePath}{sizeInfo}", "FileOperation");
  }

  public static void LogGitOperation(string operation, string details, bool success)
  {
    var status = success ? "SUCCESS" : "FAILED";
    Info($"Git {operation}: {status} - {details}", "Git");
  }

  public static void LogSymlinkOperation(string operation, string sourcePath, string targetPath, bool success)
  {
    var status = success ? "SUCCESS" : "FAILED";
    Info($"Symlink {operation}: {status} - {sourcePath} -> {targetPath}", "Symlink");
  }

  public static void Flush()
  {
    lock (_lock)
    {
      if (_logToFile && !string.IsNullOrEmpty(_logFilePath))
      {
        try
        {
          using var fs = new FileStream(_logFilePath, FileMode.Append, FileAccess.Write);
          fs.Flush(true);
        }
        catch (Exception ex)
        {
          Console.WriteLine($"Failed to flush log file: {ex.Message}");
        }
      }
    }
  }

  public static void Shutdown()
  {
    lock (_lock)
    {
      if (_logToFile && !string.IsNullOrEmpty(_logFilePath))
      {
        WriteToFile($"=== Git Dropbox Agent Log Ended at {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");
      }
    }
  }
}
