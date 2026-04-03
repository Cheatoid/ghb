using System;
using System.Collections.Generic;
using System.IO;

namespace ghb;

public static class PathValidator
{
  private static readonly HashSet<char> InvalidFileNameChars = new(Path.GetInvalidFileNameChars());
  private static readonly HashSet<char> InvalidPathChars = new(Path.GetInvalidPathChars());

  public static ValidationResult ValidatePath(string path, string? paramName = null)
  {
    if (string.IsNullOrWhiteSpace(path))
    {
      return new ValidationResult(false, "Path cannot be null or empty", paramName);
    }

    try
    {
      // Check for invalid characters
      foreach (var invalidChar in InvalidPathChars)
      {
        if (path.Contains(invalidChar))
        {
          return new ValidationResult(false,
            $"Path contains invalid character: '{invalidChar}'", paramName);
        }
      }

      // Check for reserved device names on Windows
      if (OperatingSystem.IsWindows() && IsReservedDeviceName(path))
      {
        return new ValidationResult(false,
          "Path contains a reserved device name", paramName);
      }

      // Try to get full path to validate format
      var fullPath = Path.GetFullPath(path);

      // Check if path is too long (Windows limitation)
      if (OperatingSystem.IsWindows() && fullPath.Length > 260)
      {
        // Check if extended-length path prefix is used
        if (!fullPath.StartsWith(@"\\?\"))
        {
          return new ValidationResult(false,
            "Path exceeds maximum length (260 characters)", paramName);
        }
      }

      // Validate directory structure
      var directory = Path.GetDirectoryName(fullPath);
      if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
      {
        return new ValidationResult(false,
          "Parent directory does not exist", paramName);
      }

      return new ValidationResult(true, string.Empty, paramName);
    }
    catch (ArgumentException ex)
    {
      return new ValidationResult(false, $"Invalid path format: {ex.Message}", paramName);
    }
    catch (PathTooLongException ex)
    {
      return new ValidationResult(false, $"Path too long: {ex.Message}", paramName);
    }
    catch (NotSupportedException ex)
    {
      return new ValidationResult(false, $"Path format not supported: {ex.Message}", paramName);
    }
    catch (Exception ex)
    {
      return new ValidationResult(false, $"Path validation error: {ex.Message}", paramName);
    }
  }

  public static ValidationResult ValidateFileName(string fileName, string? paramName = null)
  {
    if (string.IsNullOrWhiteSpace(fileName))
    {
      return new ValidationResult(false, "File name cannot be null or empty", paramName);
    }

    try
    {
      // Check for invalid characters
      foreach (var invalidChar in InvalidFileNameChars)
      {
        if (fileName.Contains(invalidChar))
        {
          return new ValidationResult(false,
            $"File name contains invalid character: '{invalidChar}'", paramName);
        }
      }

      // Check for reserved device names on Windows
      if (OperatingSystem.IsWindows() && IsReservedDeviceName(fileName))
      {
        return new ValidationResult(false,
          "File name contains a reserved device name", paramName);
      }

      // Check for invalid patterns
      if (fileName.StartsWith('.') || fileName.EndsWith('.'))
      {
        return new ValidationResult(false,
          "File name cannot start or end with a period", paramName);
      }

      if (fileName.EndsWith(' '))
      {
        return new ValidationResult(false,
          "File name cannot end with a space", paramName);
      }

      return new ValidationResult(true, string.Empty, paramName);
    }
    catch (Exception ex)
    {
      return new ValidationResult(false, $"File name validation error: {ex.Message}", paramName);
    }
  }

  public static ValidationResult ValidateRepositoryPath(string path, string? paramName = null)
  {
    var basicValidation = ValidatePath(path, paramName);
    if (!basicValidation.IsValid)
    {
      return basicValidation;
    }

    try
    {
      var fullPath = Path.GetFullPath(path);

      // Check if path is accessible
      if (!Directory.Exists(fullPath))
      {
        try
        {
          Directory.CreateDirectory(fullPath);
        }
        catch (Exception ex)
        {
          return new ValidationResult(false,
            $"Cannot create repository directory: {ex.Message}", paramName);
        }
      }

      // Check write permissions
      var testFile = Path.Combine(fullPath, ".gha_test_" + Guid.NewGuid().ToString("N")[..8]);
      try
      {
        File.WriteAllText(testFile, "test");
        File.Delete(testFile);
      }
      catch (UnauthorizedAccessException)
      {
        return new ValidationResult(false,
          "No write permission in repository directory", paramName);
      }
      catch (Exception ex)
      {
        return new ValidationResult(false,
          $"Cannot write to repository directory: {ex.Message}", paramName);
      }

      return new ValidationResult(true, string.Empty, paramName);
    }
    catch (Exception ex)
    {
      return new ValidationResult(false,
        $"Repository path validation error: {ex.Message}", paramName);
    }
  }

  public static string SanitizePath(string path)
  {
    if (string.IsNullOrEmpty(path))
      return path;

    foreach (var invalidChar in InvalidPathChars)
    {
      path = path.Replace(invalidChar, '_');
    }

    return path;
  }

  public static string SanitizeFileName(string fileName)
  {
    if (string.IsNullOrEmpty(fileName))
      return fileName;

    foreach (var invalidChar in InvalidFileNameChars)
    {
      fileName = fileName.Replace(invalidChar, '_');
    }

    // Remove leading/trailing periods and spaces
    fileName = fileName.Trim('.', ' ');

    return fileName;
  }

  private static bool IsReservedDeviceName(string name)
  {
    if (!OperatingSystem.IsWindows())
      return false;

    var upperName = name.ToUpperInvariant();

    var reservedNames = new[]
    {
      "CON", "PRN", "AUX", "NUL",
      "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
      "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    // Check exact match
    if (reservedNames.Contains(upperName))
      return true;

    // Check if it starts with reserved name followed by extension
    foreach (var reserved in reservedNames)
    {
      if (upperName.StartsWith(reserved + "."))
        return true;
    }

    return false;
  }
}

public record ValidationResult(bool IsValid, string ErrorMessage, string? ParameterName = null)
{
  public string FullErrorMessage => ParameterName != null
    ? $"{ParameterName}: {ErrorMessage}"
    : ErrorMessage;
}
