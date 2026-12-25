namespace Forma.App.Services;

public sealed record CliRequest(
    string? PresetId,
    IReadOnlyList<string> FilePaths,
    bool OpenSettings = false)
{
    public bool HasFiles => FilePaths.Count > 0;
    public bool IsAutoConvert => !string.IsNullOrWhiteSpace(PresetId) && HasFiles;
}

public static class CliArgumentParser
{
    public static CliRequest Parse(string[] args)
    {
        if (args is null || args.Length == 0)
        {
            return new CliRequest(null, [], false);
        }

        string? presetId = null;
        var openSettings = false;
        var files = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            if (arg.Equals("--settings", StringComparison.OrdinalIgnoreCase))
            {
                openSettings = true;
                continue;
            }

            if (arg.Equals("--preset", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-p", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    presetId = args[++i].Trim();
                }

                continue;
            }

            if (arg.StartsWith("--preset=", StringComparison.OrdinalIgnoreCase))
            {
                var value = arg["--preset=".Length..].Trim();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    presetId = value;
                }

                continue;
            }

            var cleanedPath = arg.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(cleanedPath) && seen.Add(cleanedPath))
            {
                files.Add(cleanedPath);
            }
        }

        return new CliRequest(presetId, files, openSettings);
    }
}
