#if LibGit2Sharp

using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ghb;

[SupportedOSPlatform("windows")]
public class TrayIconService : IDisposable
{
  private NotifyIcon? _notifyIcon;
  private ContextMenuStrip? _contextMenu;
  private bool _consoleHidden = false;
  private readonly BoxAgent? _agent;
  private readonly MultiDirectoryManager? _manager;
  private readonly string _appTitle;
  private volatile bool _disposed = false;

  [DllImport("user32.dll")]
  private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

  [DllImport("kernel32.dll")]
  private static extern IntPtr GetConsoleWindow();

  private const int SW_HIDE = 0;
  private const int SW_SHOW = 5;

  public TrayIconService(BoxAgent agent, string appTitle = "Box Agent")
  {
    _agent = agent ?? throw new ArgumentNullException(nameof(agent));
    _manager = null;
    _appTitle = appTitle ?? throw new ArgumentNullException(nameof(appTitle));

    if (!OperatingSystem.IsWindows())
    {
      throw new PlatformNotSupportedException("Tray icon is only supported on Windows");
    }
  }

  public TrayIconService(MultiDirectoryManager manager, string appTitle = "Box Agent")
  {
    _manager = manager ?? throw new ArgumentNullException(nameof(manager));
    _agent = null;
    _appTitle = appTitle ?? throw new ArgumentNullException(nameof(appTitle));

    if (!OperatingSystem.IsWindows())
    {
      throw new PlatformNotSupportedException("Tray icon is only supported on Windows");
    }
  }

  public void Initialize()
  {
    if (_disposed) throw new ObjectDisposedException(nameof(TrayIconService));

    try
    {
      _notifyIcon = new NotifyIcon
      {
        Text = _appTitle,
        Visible = false // Set to false initially, will show after setup
      };

      CreateIcon();
      CreateContextMenu();
      SetupEventHandlers();

      _notifyIcon.Visible = true;
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException("Failed to initialize tray icon", ex);
    }
  }

  private void CreateIcon()
  {
    if (_notifyIcon == null || _disposed) return;

    try
    {
      var bitmap = new Bitmap(16, 16);
      using (var g = Graphics.FromImage(bitmap))
      {
        g.Clear(Color.Transparent);

        using (var brush = new SolidBrush(Color.DodgerBlue))
        {
          g.FillEllipse(brush, 2, 2, 12, 12);
        }

        using (var pen = new Pen(Color.White, 2))
        {
          g.DrawLine(pen, 4, 8, 12, 8);
          g.DrawLine(pen, 8, 4, 8, 12);
        }
      }

      var icon = Icon.FromHandle(bitmap.GetHicon());
      _notifyIcon.Icon = icon;

      // Don't dispose bitmap immediately as the icon is using it
      // It will be cleaned up in Dispose
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to create tray icon: {ex.Message}");
      // Create a default icon
      _notifyIcon.Icon = SystemIcons.Application;
    }
  }

  private void CreateContextMenu()
  {
    if (_disposed) return;

    try
    {
      _contextMenu = new ContextMenuStrip();

      var showConsoleItem = new ToolStripMenuItem("Show Console");
      showConsoleItem.Click += (s, e) => ShowConsole();
      _contextMenu.Items.Add(showConsoleItem);

      var hideConsoleItem = new ToolStripMenuItem("Hide Console");
      hideConsoleItem.Click += (s, e) => HideConsole();
      _contextMenu.Items.Add(hideConsoleItem);

      _contextMenu.Items.Add(new ToolStripSeparator());

      var statusItem = new ToolStripMenuItem("Status");
      statusItem.Click += (s, e) => _agent.Status();
      _contextMenu.Items.Add(statusItem);

      var syncItem = new ToolStripMenuItem("Sync Now");
      syncItem.Click += (s, e) => _agent.Sync();
      _contextMenu.Items.Add(syncItem);

      var linksItem = new ToolStripMenuItem("List Links");
      linksItem.Click += (s, e) => _agent.ListLinks();
      _contextMenu.Items.Add(linksItem);

      _contextMenu.Items.Add(new ToolStripSeparator());

      var exitItem = new ToolStripMenuItem("Exit");
      exitItem.Click += (s, e) => ExitApplication();
      _contextMenu.Items.Add(exitItem);

      if (_notifyIcon != null)
      {
        _notifyIcon.ContextMenuStrip = _contextMenu;
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to create context menu: {ex.Message}");
    }
  }

  private void SetupEventHandlers()
  {
    if (_notifyIcon == null || _disposed) return;

    try
    {
      _notifyIcon.DoubleClick += (s, e) =>
      {
        if (!_disposed)
        {
          if (_consoleHidden)
          {
            ShowConsole();
          }
          else
          {
            HideConsole();
          }
        }
      };

      _notifyIcon.BalloonTipClicked += (s, e) =>
      {
        if (!_disposed)
        {
          ShowConsole();
        }
      };
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to setup event handlers: {ex.Message}");
    }
  }

  public void ShowConsole()
  {
    if (_disposed) return;

    try
    {
      var consoleWindow = GetConsoleWindow();
      if (consoleWindow != IntPtr.Zero)
      {
        ShowWindow(consoleWindow, SW_SHOW);
        _consoleHidden = false;

        UpdateContextMenu();
        ShowNotification("Console shown", $"{_appTitle} console is now visible");
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to show console: {ex.Message}");
    }
  }

  public void HideConsole()
  {
    if (_disposed) return;

    try
    {
      var consoleWindow = GetConsoleWindow();
      if (consoleWindow != IntPtr.Zero)
      {
        ShowWindow(consoleWindow, SW_HIDE);
        _consoleHidden = true;

        UpdateContextMenu();
        ShowNotification("Console hidden", $"{_appTitle} is running in the system tray. Double-click to show console.");
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to hide console: {ex.Message}");
    }
  }

  private void UpdateContextMenu()
  {
    if (_contextMenu == null || _disposed) return;

    try
    {
      foreach (ToolStripItem item in _contextMenu.Items)
      {
        if (item.Text == "Show Console")
        {
          item.Enabled = _consoleHidden;
        }
        else if (item.Text == "Hide Console")
        {
          item.Enabled = !_consoleHidden;
        }
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to update context menu: {ex.Message}");
    }
  }

  public void ShowNotification(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
  {
    if (_notifyIcon == null || _disposed) return;

    try
    {
      _notifyIcon.BalloonTipTitle = title;
      _notifyIcon.BalloonTipText = message;
      _notifyIcon.BalloonTipIcon = icon;
      _notifyIcon.ShowBalloonTip(5000);

      // Play notification sound using platform-specific method
      if (OperatingSystem.IsWindows())
      {
        WindowsTerminalService.PlayNotificationSound();
      }
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to show notification: {ex.Message}");
    }
  }

  public void UpdateStatus(string status)
  {
    if (_notifyIcon == null || _disposed) return;

    try
    {
      _notifyIcon.Text = $"{_appTitle} - {status}";
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to update status: {ex.Message}");
    }
  }

  public void SetWatchingIcon(bool isWatching)
  {
    if (_notifyIcon == null || _disposed) return;

    try
    {
      var bitmap = new Bitmap(16, 16);
      using (var g = Graphics.FromImage(bitmap))
      {
        g.Clear(Color.Transparent);

        var color = isWatching ? Color.Green : Color.Red;
        using (var brush = new SolidBrush(color))
        {
          g.FillEllipse(brush, 2, 2, 12, 12);
        }

        using (var pen = new Pen(Color.White, 2))
        {
          if (isWatching)
          {
            g.DrawLine(pen, 4, 8, 12, 8);
            g.DrawLine(pen, 8, 4, 8, 12);
          }
          else
          {
            g.DrawLine(pen, 4, 4, 12, 12);
            g.DrawLine(pen, 12, 4, 4, 12);
          }
        }
      }

      var oldIcon = _notifyIcon.Icon;
      _notifyIcon.Icon = Icon.FromHandle(bitmap.GetHicon());

      // Clean up old icon
      oldIcon?.Dispose();
      bitmap.Dispose();
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Failed to update icon: {ex.Message}");
    }
  }

  private void ExitApplication()
  {
    if (_disposed) return;

    try
    {
      ShowNotification("Exiting", $"{_appTitle} is shutting down...");

      // Hide icon immediately
      if (_notifyIcon != null)
      {
        _notifyIcon.Visible = false;
      }

      // Show console if it was hidden
      if (_consoleHidden)
      {
        ShowConsole();
      }

      // Dispose all resources properly
      Dispose();

      Environment.Exit(0);
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error during exit: {ex.Message}");
      Environment.Exit(1);
    }
  }

  public void Dispose()
  {
    if (_disposed) return;

    _disposed = true;

    try
    {
      // Show console if it was hidden
      if (_consoleHidden)
      {
        ShowConsole();
      }

      // Hide and dispose context menu
      if (_contextMenu != null)
      {
        _contextMenu.Close();
        _contextMenu.Dispose();
        _contextMenu = null;
      }

      // Hide and dispose notify icon properly
      if (_notifyIcon != null)
      {
        // Hide immediately
        _notifyIcon.Visible = false;

        // Clear the icon first
        var iconHandle = IntPtr.Zero;
        if (_notifyIcon.Icon != null)
        {
          iconHandle = _notifyIcon.Icon.Handle;
          _notifyIcon.Icon.Dispose();
          _notifyIcon.Icon = null;
        }

        // Dispose the notify icon
        _notifyIcon.Dispose();
        _notifyIcon = null;

        // Destroy the icon handle to prevent taskbar ghost icons
        if (OperatingSystem.IsWindows() && iconHandle != IntPtr.Zero)
        {
          DestroyIcon(iconHandle);
        }
      }

      // Force garbage collection to clean up any remaining resources
      GC.Collect();
      GC.WaitForPendingFinalizers();
      GC.Collect();
    }
    catch (Exception ex)
    {
      Console.WriteLine($"Error disposing tray icon: {ex.Message}");
    }
  }

  [DllImport("user32.dll", SetLastError = true)]
  private static extern bool DestroyIcon(IntPtr hIcon);
}

#endif
