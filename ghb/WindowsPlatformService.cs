using System;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace ghb;

[SupportedOSPlatform("windows")]
public static class WindowsPlatformService
{
  [STAThread]
  public static void InitializeWindowsApplication()
  {
    // Check if running in Windows Terminal and enable advanced features
    if (WindowsTerminalService.IsWindowsTerminal())
    {
      WindowsTerminalService.EnableVirtualTerminalProcessing();
      WindowsTerminalService.SetTerminalTheme(true); // Dark mode by default
    }

    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
  }

  [STAThread]
  public static void RunWindowsMessageLoop()
  {
    Application.Run();
  }

  public static void BringWindowToForeground()
  {
    try
    {
      if (WindowsTerminalService.IsWindowsTerminal())
      {
        // Use Windows Terminal specific features
        WindowsTerminalService.BringTerminalToFront();
        WindowsTerminalService.SetTerminalTitle("Git Dropbox Agent - Active Instance");
      }
      else
      {
        // Fallback for legacy console
        Console.Title = "Git Dropbox Agent - Active Instance";
        Console.Beep(); // Use proper system beep instead of bell character
      }
    }
    catch
    {
      // Ignore foreground errors
    }
  }

  public static void InitializeTerminal()
  {
    try
    {
      if (WindowsTerminalService.IsWindowsTerminal())
      {
        WindowsTerminalService.EnableVirtualTerminalProcessing();
        WindowsTerminalService.SetTerminalTitle("Git Dropbox Agent");
        WindowsTerminalService.SetTerminalTheme(true);

        // Show welcome message with colors
        WindowsTerminalService.WriteColoredText("Git Dropbox Agent", ConsoleColor.Cyan);
        Console.WriteLine(" - Windows Terminal Mode");
        Console.WriteLine();
      }
    }
    catch
    {
      // Fallback to basic console
      Console.WriteLine("Git Dropbox Agent - Console Mode");
    }
  }
}
