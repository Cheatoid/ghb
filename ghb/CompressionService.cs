using System;
using System.Diagnostics;
using System.IO.Compression;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ghb;

public class CompressionService : IDisposable
{
  private readonly Lock _lock = new();
  private readonly string _tempDirectory;
  private bool _disposed = false;

  public CompressionService()
  {
    _tempDirectory = Path.Combine(Path.GetTempPath(), "ghb_compression");
    Directory.CreateDirectory(_tempDirectory);
  }

  public bool ShouldCompress(string filePath, SyncSettings syncSettings)
  {
    if (!syncSettings.EnableCompression)
      return false;

    if (!File.Exists(filePath))
      return false;

    var fileInfo = new FileInfo(filePath);

    // Check file size threshold
    var fileSizeMB = fileInfo.Length / (1024.0 * 1024.0);
    if (fileSizeMB < syncSettings.CompressionThresholdMB)
      return false;

    // Check file extension
    var extension = fileInfo.Extension.ToLowerInvariant();
    return syncSettings.CompressibleExtensions.Contains(extension);
  }

  public async Task<string> CompressFileAsync(string filePath, SyncSettings syncSettings, CancellationToken cancellationToken = default)
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(CompressionService));
    }

    try
    {
      var fileInfo = new FileInfo(filePath);
      var compressedFileName = $"{Path.GetFileNameWithoutExtension(filePath)}.7z";
      var compressedPath = Path.Combine(_tempDirectory, compressedFileName);

      // Remove existing compressed file if it exists
      if (File.Exists(compressedPath))
        File.Delete(compressedPath);

      switch (syncSettings.CompressionFormat.ToLowerInvariant())
      {
        case "7z":
          return await CompressWith7ZipAsync(filePath, compressedPath, syncSettings.CompressionLevel, cancellationToken);

        case "zip":
          return await CompressWithZipAsync(filePath, compressedPath, syncSettings.CompressionLevel, cancellationToken);

        default:
          throw new NotSupportedException($"Compression format '{syncSettings.CompressionFormat}' is not supported. Supported formats: 7z, zip");
      }
    }
    catch (Exception ex)
    {
      Logger.Error($"Failed to compress file {filePath}: {ex.Message}");
      throw;
    }
  }

  private async Task<string> CompressWith7ZipAsync(string filePath, string outputPath, int compressionLevel, CancellationToken cancellationToken)
  {
    var level = compressionLevel switch
    {
      1 => "0", // Fastest
      2 or 3 => "1",
      4 or 5 => "5", // Normal
      6 or 7 => "7",
      8 or 9 => "9", // Ultra
      _ => "5"
    };

    var arguments = $"a -t7z -mx={level} -m0=lzma2 \"{outputPath}\" \"{filePath}\"";

    var processInfo = new ProcessStartInfo
    {
      FileName = "7z",
      Arguments = arguments,
      UseShellExecute = false,
      CreateNoWindow = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true
    };

    using var process = Process.Start(processInfo);
    if (process == null)
      throw new InvalidOperationException("Failed to start 7z process");

    await process.WaitForExitAsync(cancellationToken);

    if (process.ExitCode != 0)
    {
      var error = await process.StandardError.ReadToEndAsync();
      throw new InvalidOperationException($"7z compression failed: {error}");
    }

    Logger.Info($"Compressed {Path.GetFileName(filePath)} using 7z (level: {compressionLevel})");
    return outputPath;
  }

  private async Task<string> CompressWithZipAsync(string filePath, string outputPath, int compressionLevel, CancellationToken cancellationToken)
  {
    var compressionLevelEnum = compressionLevel switch
    {
      <= 3 => CompressionLevel.Fastest,
      <= 6 => CompressionLevel.Optimal,
      _ => CompressionLevel.SmallestSize
    };

    await Task.Run(() =>
    {
      using var archive = ZipFile.Open(outputPath, ZipArchiveMode.Create);
      archive.CreateEntryFromFile(filePath, Path.GetFileName(filePath), compressionLevelEnum);
    }, cancellationToken);

    Logger.Info($"Compressed {Path.GetFileName(filePath)} using ZIP (level: {compressionLevel})");
    return outputPath;
  }

  public async Task<string> DecompressFileAsync(string compressedPath, string outputDirectory, CancellationToken cancellationToken = default)
  {
    lock (_lock)
    {
      if (_disposed)
        throw new ObjectDisposedException(nameof(CompressionService));
    }

    try
    {
      var extension = Path.GetExtension(compressedPath).ToLowerInvariant();
      var fileName = Path.GetFileNameWithoutExtension(compressedPath);
      var outputPath = Path.Combine(outputDirectory, fileName);

      switch (extension)
      {
        case ".7z":
          return await DecompressWith7ZipAsync(compressedPath, outputDirectory, cancellationToken);

        case ".zip":
          return await DecompressWithZipAsync(compressedPath, outputDirectory, cancellationToken);

        default:
          throw new NotSupportedException($"Decompression format '{extension}' is not supported. Supported formats: .7z, .zip");
      }
    }
    catch (Exception ex)
    {
      Logger.Error($"Failed to decompress file {compressedPath}: {ex.Message}");
      throw;
    }
  }

  private async Task<string> DecompressWith7ZipAsync(string compressedPath, string outputDirectory, CancellationToken cancellationToken)
  {
    var arguments = $"x \"{compressedPath}\" -o\"{outputDirectory}\" -y";

    var processInfo = new ProcessStartInfo
    {
      FileName = "7z",
      Arguments = arguments,
      UseShellExecute = false,
      CreateNoWindow = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true
    };

    using var process = Process.Start(processInfo);
    if (process == null)
      throw new InvalidOperationException("Failed to start 7z process");

    await process.WaitForExitAsync(cancellationToken);

    if (process.ExitCode != 0)
    {
      var error = await process.StandardError.ReadToEndAsync();
      throw new InvalidOperationException($"7z decompression failed: {error}");
    }

    Logger.Info($"Decompressed {Path.GetFileName(compressedPath)} using 7z");
    return outputDirectory;
  }

  private async Task<string> DecompressWithZipAsync(string compressedPath, string outputDirectory, CancellationToken cancellationToken)
  {
    await Task.Run(() => { ZipFile.ExtractToDirectory(compressedPath, outputDirectory, true); }, cancellationToken);

    Logger.Info($"Decompressed {Path.GetFileName(compressedPath)} using ZIP");
    return outputDirectory;
  }

  public void CleanupTempFiles()
  {
    try
    {
      if (Directory.Exists(_tempDirectory))
      {
        var files = Directory.GetFiles(_tempDirectory);
        foreach (var file in files)
        {
          try
          {
            File.Delete(file);
          }
          catch
          {
            // Ignore cleanup errors
          }
        }
      }
    }
    catch
    {
      // Ignore cleanup errors
    }
  }

  public void Dispose()
  {
    if (!_disposed)
    {
      CleanupTempFiles();
      _disposed = true;
    }
  }
}
