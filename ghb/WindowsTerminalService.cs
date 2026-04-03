using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace ghb;

[SupportedOSPlatform("windows")]
public static class WindowsTerminalService
{
  private const int STD_OUTPUT_HANDLE = -11;
  private const int STD_ERROR_HANDLE = -12;
  private const int ENABLE_VIRTUAL_TERMINAL_PROCESSING = 0x0004;
  private const uint INVALID_HANDLE_VALUE = 0xFFFFFFFF;

  [DllImport("kernel32.dll", SetLastError = true)]
  private static extern IntPtr GetStdHandle(int nStdHandle);

  [DllImport("kernel32.dll", SetLastError = true)]
  private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

  [DllImport("kernel32.dll", SetLastError = true)]
  private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);

  [DllImport("kernel32.dll", SetLastError = true)]
  private static extern IntPtr GetConsoleWindow();

  [DllImport("user32.dll", SetLastError = true)]
  private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

  [DllImport("user32.dll", SetLastError = true)]
  private static extern bool SetForegroundWindow(IntPtr hWnd);

  [DllImport("user32.dll", SetLastError = true)]
  private static extern bool FlashWindow(IntPtr hWnd, bool bInvert);

  private const int SW_RESTORE = 9;
  private const int SW_SHOW = 5;

  public static bool IsWindowsTerminal()
  {
    try
    {
      // Check if running in Windows Terminal
      var envVars = new[] { "WT_SESSION", "WT_PROFILE_ID" };
      return envVars.Any(env => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(env)));
    }
    catch
    {
      return false;
    }
  }

  public static void EnableVirtualTerminalProcessing()
  {
    try
    {
      var stdOutHandle = GetStdHandle(STD_OUTPUT_HANDLE);
      var stdErrHandle = GetStdHandle(STD_ERROR_HANDLE);

      if (stdOutHandle != INVALID_HANDLE_VALUE)
      {
        GetConsoleMode(stdOutHandle, out uint mode);
        SetConsoleMode(stdOutHandle, mode | ENABLE_VIRTUAL_TERMINAL_PROCESSING);
      }

      if (stdErrHandle != INVALID_HANDLE_VALUE)
      {
        GetConsoleMode(stdErrHandle, out uint mode);
        SetConsoleMode(stdErrHandle, mode | ENABLE_VIRTUAL_TERMINAL_PROCESSING);
      }
    }
    catch
    {
      // Ignore errors - will fall back to basic console
    }
  }

  public static void SetTerminalTitle(string title)
  {
    try
    {
      Console.Title = title;
    }
    catch
    {
      // Ignore errors
    }
  }

  public static void BringTerminalToFront()
  {
    try
    {
      var consoleWindow = GetConsoleWindow();
      if (consoleWindow != IntPtr.Zero)
      {
        // Restore window if minimized
        ShowWindow(consoleWindow, SW_RESTORE);
        // Bring to foreground
        SetForegroundWindow(consoleWindow);
        // Flash window to get attention
        FlashWindow(consoleWindow, true);
      }

      // Use system beep for attention
      Console.Beep();
    }
    catch
    {
      // Ignore errors
    }
  }

  public static void PlayNotificationSound()
  {
    try
    {
      if (IsWindowsTerminal())
      {
        // In Windows Terminal, we can use the system beep
        Console.Beep();
      }
      else
      {
        // Fallback to system beep for legacy console
        Console.Beep();
      }
    }
    catch
    {
      // Silent fallback
    }
  }

  public static void SetTerminalTheme(bool isDarkMode = true)
  {
    try
    {
      if (IsWindowsTerminal())
      {
        // Send ANSI escape sequences to set theme colors
        if (isDarkMode)
        {
          Console.Write("\x1b]10;rgb:1c/1c/1c/ff/ff/ff/00/00/00\x07"); // Dark background
          Console.Write("\x1b]11;rgb:cc/cc/cc/ff/ff/ff/00/00/00\x07"); // Light foreground
        }
        else
        {
          Console.Write("\x1b]10;rgb:ff/ff/ff/00/00/00/cc/cc/cc\x07"); // Light background
          Console.Write("\x1b]11;rgb:00/00/00/ff/ff/ff/cc/cc/cc\x07"); // Dark foreground
        }
      }
    }
    catch
    {
      // Ignore errors
    }
  }

  public static void WriteColoredText(string text, ConsoleColor foreground, ConsoleColor background = ConsoleColor.Black)
  {
    try
    {
      if (IsWindowsTerminal())
      {
        // Use ANSI escape sequences for true color support
        var foregroundColor = GetAnsiColor(foreground);
        var backgroundColor = GetAnsiColor(background);
        Console.Write($"\x1b[38;2;{foregroundColor};48;2;{backgroundColor}m{text}\x1b[0m");
      }
      else
      {
        // Fallback to standard Console colors
        var originalForeground = Console.ForegroundColor;
        var originalBackground = Console.BackgroundColor;
        Console.ForegroundColor = foreground;
        Console.BackgroundColor = background;
        Console.Write(text);
        Console.ForegroundColor = originalForeground;
        Console.BackgroundColor = originalBackground;
      }
    }
    catch
    {
      Console.Write(text); // Fallback
    }
  }

  private static string GetAnsiColor(ConsoleColor color)
  {
    return color switch
    {
      ConsoleColor.Black => "0;0;0",
      ConsoleColor.White => "255;255;255",
      ConsoleColor.Red => "255;0;0",
      ConsoleColor.Green => "0;255;0",
      ConsoleColor.Blue => "0;0;255",
      ConsoleColor.Yellow => "255;255;0",
      ConsoleColor.Cyan => "0;255;255",
      ConsoleColor.Magenta => "255;0;255",
      ConsoleColor.DarkRed => "139;0;0",
      ConsoleColor.DarkGreen => "0;100;0",
      ConsoleColor.DarkBlue => "0;0;139",
      ConsoleColor.DarkYellow => "139;139;0",
      ConsoleColor.DarkCyan => "0;139;139",
      ConsoleColor.DarkMagenta => "139;0;139",
      ConsoleColor.Gray => "128;128;128",
      ConsoleColor.DarkGray => "64;64;64",
      _ => "128;128;128"
    };
  }

  public static void ClearTerminal()
  {
    try
    {
      if (IsWindowsTerminal())
      {
        Console.Write("\x1b[2J\x1b[H"); // Clear screen and move cursor to home
      }
      else
      {
        Console.Clear();
      }
    }
    catch
    {
      Console.Clear(); // Fallback
    }
  }

  public static void ShowProgressBar(int current, int total, int width = 50)
  {
    try
    {
      var progress = (double)current / total;
      var filled = (int)(progress * width);
      var empty = width - filled;

      var progressBar = new StringBuilder();
      progressBar.Append('[');

      if (IsWindowsTerminal())
      {
        progressBar.Append("\x1b[42m"); // Green background
        progressBar.Append(new string(' ', filled));
        progressBar.Append("\x1b[0m"); // Reset
        progressBar.Append(new string(' ', empty));
      }
      else
      {
        progressBar.Append(new string('=', filled));
        progressBar.Append(new string(' ', empty));
      }

      progressBar.Append($"] {progress:P0}");

      Console.Write($"\r{progressBar}");
      if (current == total)
      {
        Console.WriteLine();
      }
    }
    catch
    {
      // Fallback to simple percentage
      Console.Write($"\rProgress: {(double)current / total:P0}");
      if (current == total)
      {
        Console.WriteLine();
      }
    }
  }
}
