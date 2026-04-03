using System;

namespace ghb;

public static class UnixPlatformService
{
  public static void BringTerminalToForeground()
  {
    try
    {
      // Set terminal title using ANSI escape sequence (proper for Unix terminals)
      Console.WriteLine("\x1b]0;Git Box Agent - Active Instance\x07");

      // Use system beep if available, otherwise fallback to bell character
      try
      {
        Console.Beep();
      }
      catch
      {
        // Fallback to bell character for terminals that don't support Console.Beep
        Console.Write("\x07");
      }
    }
    catch
    {
      // Ignore foreground errors
    }
  }

  public static void PlayNotificationSound()
  {
    try
    {
      // Try system beep first
      Console.Beep();
    }
    catch
    {
      try
      {
        // Fallback to bell character
        Console.Write("\x07");
      }
      catch
      {
        // Silent fallback
      }
    }
  }
}
