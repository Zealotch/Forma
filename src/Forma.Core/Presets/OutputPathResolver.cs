namespace Forma.Core.Presets;

/// <summary>Menentukan path output anti-timpa dan path file sementara yang unik.</summary>
public static class OutputPathResolver
{
    /// <summary>Menghasilkan path output unik dengan suffix (1), (2), dst. jika sudah ada.</summary>
    public static string ResolveOutputPath(
        string inputPath,
        string outputExtension,
        string? outputDirectory = null,
        ISet<string>? reservedPaths = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputExtension);

        var targetDir = string.IsNullOrWhiteSpace(outputDirectory)
            ? Path.GetDirectoryName(inputPath) ?? Environment.CurrentDirectory
            : outputDirectory;

        var baseName = Path.GetFileNameWithoutExtension(inputPath);
        var ext = "." + outputExtension.Trim().TrimStart('.').ToLowerInvariant();

        var candidate = Path.Combine(targetDir, baseName + ext);
        var counter = 1;

        while (IsOccupied(candidate, reservedPaths))
        {
            candidate = Path.Combine(targetDir, $"{baseName} ({counter}){ext}");
            counter++;
        }

        reservedPaths?.Add(candidate);
        return candidate;
    }

    /// <summary>Menghasilkan path direktori output unik (misal NamaPdf_pages) tanpa menimpa folder yang sudah ada.</summary>
    public static string ResolveOutputDirectory(
        string inputPath,
        string suffix = "_pages",
        string? outputDirectory = null,
        ISet<string>? reservedPaths = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);

        var targetDir = string.IsNullOrWhiteSpace(outputDirectory)
            ? Path.GetDirectoryName(inputPath) ?? Environment.CurrentDirectory
            : outputDirectory;

        var baseName = Path.GetFileNameWithoutExtension(inputPath);
        var folderBase = baseName + (suffix ?? string.Empty);

        var candidate = Path.Combine(targetDir, folderBase);
        var counter = 1;

        while (IsOccupied(candidate, reservedPaths))
        {
            candidate = Path.Combine(targetDir, $"{folderBase} ({counter})");
            counter++;
        }

        reservedPaths?.Add(candidate);
        return candidate;
    }

    /// <summary>Membuat path file temp unik untuk penulisan atomik.</summary>
    public static string GetTempPath(string targetOutputPath, bool preserveExtension = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetOutputPath);

        var uniqueToken = Guid.NewGuid().ToString("N")[..8];
        if (!preserveExtension)
        {
            return $"{targetOutputPath}.{uniqueToken}.forma.tmp";
        }

        var dir = Path.GetDirectoryName(targetOutputPath) ?? Environment.CurrentDirectory;
        var baseName = Path.GetFileNameWithoutExtension(targetOutputPath);
        var ext = Path.GetExtension(targetOutputPath);
        return Path.Combine(dir, $"{baseName}.{uniqueToken}.forma.tmp{ext}");
    }

    private static bool IsOccupied(string path, ISet<string>? reservedPaths) =>
        File.Exists(path) || Directory.Exists(path) || (reservedPaths is not null && reservedPaths.Contains(path));
}
