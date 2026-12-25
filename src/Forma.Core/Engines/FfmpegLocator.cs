namespace Forma.Core.Engines;

/// <summary>Mencari binary ffmpeg.exe di lokasi lokal Forma, folder aplikasi, atau PATH.</summary>
public static class FfmpegLocator
{
    private const string ExecutableName = "ffmpeg.exe";

    public static string? Find()
    {
        try
        {
            var localAppPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Forma",
                "bin",
                ExecutableName);

            if (File.Exists(localAppPath))
            {
                return localAppPath;
            }

            var appDirPath = Path.Combine(AppContext.BaseDirectory, ExecutableName);
            if (File.Exists(appDirPath))
            {
                return appDirPath;
            }

            var pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrWhiteSpace(pathEnv))
            {
                foreach (var entry in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var cleaned = entry.Trim('"');
                    if (string.IsNullOrWhiteSpace(cleaned))
                    {
                        continue;
                    }

                    var candidate = Path.Combine(cleaned, ExecutableName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }
        catch
        {
            return null;
        }

        return null;
    }
}
