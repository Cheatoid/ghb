# Windows Terminal Integration

This application provides enhanced features when running in Windows Terminal instead of the legacy Windows console.

## Features

### Windows Terminal Detection

The application automatically detects if it's running in Windows Terminal by checking for:

- `WT_SESSION` environment variable
- `WT_PROFILE_ID` environment variable

### Enhanced Console Features

When running in Windows Terminal, the application provides:

#### **True Color Support**

- Full 24-bit RGB color support via ANSI escape sequences
- Enhanced colored text output for better readability

#### **Terminal Control**

- Dynamic terminal title updates
- Theme switching (dark/light mode)
- Window management (bring to foreground, flash for attention)

#### **Visual Enhancements**

- Animated status spinner during monitoring
- Colored status indicators
- Progress bars with custom styling
- Enhanced welcome messages

#### **Sound Notifications**

- System beep using `Console.Beep()` for proper audio feedback
- Platform-specific sound handling (Windows Terminal vs legacy console)
- Graceful fallback for terminals that don't support audio

### Fallback Behavior

If Windows Terminal is not detected, the application gracefully falls back to:

- Standard console colors
- Basic terminal title setting
- Legacy console features

## Usage Examples

### Running with Windows Terminal

```bash
# Open in Windows Terminal and start watching
wt -d "C:\path\to\repo" dotnet run -- watch --tray false

# Enhanced monitoring display
dotnet run -- watch --tray false
```

### Features Available Only in Windows Terminal

- Colored status indicators (● Watching for file changes)
- Real-time spinner animation
- Enhanced progress bars
- Terminal theme switching
- Window management commands

## Technical Implementation

### Platform Services

- **WindowsPlatformService**: Windows-specific initialization and Windows Forms integration
- **WindowsTerminalService**: Windows Terminal API integration and enhanced console features
- **UnixPlatformService**: Unix/Linux terminal support

### Cross-Platform Compatibility

- All Windows Terminal features are properly annotated with `[SupportedOSPlatform("windows")]`
- Graceful fallback for non-Windows platforms
- Single-instance checking works across all platforms

### API Integration

The application uses Windows Terminal APIs via:

- Console mode manipulation (`SetConsoleMode`)
- ANSI escape sequences for colors and formatting
- Windows API calls for window management
- Environment variable detection

## Requirements

- Windows 10/11 with Windows Terminal installed
- .NET 10.0 runtime
- Optional: Windows Terminal themes configuration

## Troubleshooting

If Windows Terminal features don't work:

1. Ensure Windows Terminal is installed
2. Check that the application is launched from within Windows Terminal
3. Verify virtual terminal processing is enabled in terminal settings
