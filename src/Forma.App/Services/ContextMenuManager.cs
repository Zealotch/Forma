using System.Text;
using Forma.Core.Models;
using Microsoft.Win32;

namespace Forma.App.Services;

public sealed record ContextMenuStatus(
    bool IsInstalled,
    string? RegisteredExePath,
    int RegisteredExtensionCount,
    string? RegisteredPosition = null);

public static class ContextMenuManager
{
    private const string SystemFileAssociationsPath = @"Software\Classes\SystemFileAssociations";
    private const string FormaKeyName = "Forma";
    private const string ConfigureKeyName = "z_configure";
    private const int MaxPresetsPerExtension = 15;
    private const int CommandFlagsSeparatorBefore = 0x20;

    public static int Install(
        string exePath,
        IReadOnlyList<ConversionPreset> presets,
        string position = "Default")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        ArgumentNullException.ThrowIfNull(presets);

        var normalizedPosition = AppSettingsStore.NormalizeContextMenuPosition(position);

        Uninstall();

        var byExtension = new Dictionary<string, List<ConversionPreset>>(StringComparer.OrdinalIgnoreCase);

        foreach (var preset in presets)
        {
            if (preset.InputExtensions is null)
            {
                continue;
            }

            foreach (var rawExt in preset.InputExtensions)
            {
                var ext = NormalizeExtension(rawExt);
                if (ext.Length == 0)
                {
                    continue;
                }

                if (!byExtension.TryGetValue(ext, out var list))
                {
                    list = [];
                    byExtension[ext] = list;
                }

                if (!list.Any(p => p.Id.Equals(preset.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    list.Add(preset);
                }
            }
        }

        var installedCount = 0;

        foreach (var (ext, matchingPresets) in byExtension)
        {
            var limited = matchingPresets.Take(MaxPresetsPerExtension).ToList();
            if (limited.Count == 0)
            {
                continue;
            }

            var formaPath = $@"{SystemFileAssociationsPath}\.{ext}\shell\{FormaKeyName}";
            using var formaKey = Registry.CurrentUser.CreateSubKey(formaPath, writable: true);
            if (formaKey is null)
            {
                continue;
            }

            formaKey.SetValue("MUIVerb", "Forma", RegistryValueKind.String);
            formaKey.SetValue("SubCommands", string.Empty, RegistryValueKind.String);
            formaKey.SetValue("Icon", FormatIconValue(exePath), RegistryValueKind.String);

            if (!string.Equals(normalizedPosition, "Default", StringComparison.OrdinalIgnoreCase))
            {
                formaKey.SetValue("Position", normalizedPosition, RegistryValueKind.String);
            }

            using var shellKey = formaKey.CreateSubKey("shell", writable: true);
            if (shellKey is null)
            {
                continue;
            }

            WritePresetSubKeys(shellKey, exePath, limited);
            WriteConfigureSubKey(shellKey, exePath);

            installedCount++;
        }

        return installedCount;
    }

    public static void Uninstall()
    {
        using var assocRoot = Registry.CurrentUser.OpenSubKey(SystemFileAssociationsPath, writable: true);
        if (assocRoot is null)
        {
            return;
        }

        foreach (var extKeyName in assocRoot.GetSubKeyNames())
        {
            try
            {
                using var shellKey = assocRoot.OpenSubKey($@"{extKeyName}\shell", writable: true);
                if (shellKey is null)
                {
                    continue;
                }

                using var existing = shellKey.OpenSubKey(FormaKeyName, writable: false);
                if (existing is not null)
                {
                    shellKey.DeleteSubKeyTree(FormaKeyName, throwOnMissingSubKey: false);
                }
            }
            catch
            {
            }
        }
    }

    public static ContextMenuStatus GetStatus()
    {
        using var assocRoot = Registry.CurrentUser.OpenSubKey(SystemFileAssociationsPath, writable: false);
        if (assocRoot is null)
        {
            return new ContextMenuStatus(false, null, 0);
        }

        var count = 0;
        string? registeredPath = null;
        string? registeredPosition = null;

        foreach (var extKeyName in assocRoot.GetSubKeyNames())
        {
            try
            {
                using var formaKey = assocRoot.OpenSubKey($@"{extKeyName}\shell\{FormaKeyName}", writable: false);
                if (formaKey is null)
                {
                    continue;
                }

                count++;

                if (registeredPath is null)
                {
                    registeredPath = ExtractExePath(formaKey);
                }

                if (registeredPosition is null)
                {
                    registeredPosition = formaKey.GetValue("Position") is string pos && !string.IsNullOrWhiteSpace(pos)
                        ? AppSettingsStore.NormalizeContextMenuPosition(pos)
                        : "Default";
                }
            }
            catch
            {
            }
        }

        return new ContextMenuStatus(count > 0, registeredPath, count, registeredPosition);
    }

    private static void WritePresetSubKeys(
        RegistryKey shellKey,
        string exePath,
        List<ConversionPreset> presets)
    {
        var distinctSubMenus = presets
            .Select(p => p.SubMenu?.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var useNestedSubMenus = distinctSubMenus > 1;
        var groupIndex = 0;
        var itemIndex = 0;
        var subMenuShellKeys = new Dictionary<string, RegistryKey>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var preset in presets)
            {
                itemIndex++;
                var presetKeyName = $"p_{itemIndex:D2}_{SanitizeKeyName(preset.Id)}";
                var command = $"\"{exePath}\" --preset {preset.Id} \"%1\"";

                if (useNestedSubMenus && !string.IsNullOrWhiteSpace(preset.SubMenu))
                {
                    var subMenuName = preset.SubMenu.Trim();
                    if (!subMenuShellKeys.TryGetValue(subMenuName, out var groupShellKey))
                    {
                        groupIndex++;
                        var groupKeyName = $"g_{groupIndex:D2}_{SanitizeKeyName(subMenuName)}";
                        using var groupKey = shellKey.CreateSubKey(groupKeyName, writable: true);
                        if (groupKey is null)
                        {
                            continue;
                        }

                        groupKey.SetValue("MUIVerb", subMenuName, RegistryValueKind.String);
                        groupKey.SetValue("SubCommands", string.Empty, RegistryValueKind.String);

                        groupShellKey = groupKey.CreateSubKey("shell", writable: true);
                        if (groupShellKey is null)
                        {
                            continue;
                        }

                        subMenuShellKeys[subMenuName] = groupShellKey;
                    }

                    WriteCommandItem(groupShellKey, presetKeyName, preset.Name, command);
                }
                else
                {
                    WriteCommandItem(shellKey, presetKeyName, preset.Name, command);
                }
            }
        }
        finally
        {
            foreach (var key in subMenuShellKeys.Values)
            {
                key.Dispose();
            }
        }
    }

    private static void WriteConfigureSubKey(RegistryKey shellKey, string exePath)
    {
        using var configureKey = shellKey.CreateSubKey(ConfigureKeyName, writable: true);
        if (configureKey is null)
        {
            return;
        }

        configureKey.SetValue("MUIVerb", "Configure Forma...", RegistryValueKind.String);
        configureKey.SetValue("CommandFlags", CommandFlagsSeparatorBefore, RegistryValueKind.DWord);

        using var commandKey = configureKey.CreateSubKey("command", writable: true);
        commandKey?.SetValue(null, $"\"{exePath}\" --settings", RegistryValueKind.String);
    }

    private static void WriteCommandItem(RegistryKey parentShellKey, string keyName, string label, string command)
    {
        using var itemKey = parentShellKey.CreateSubKey(keyName, writable: true);
        if (itemKey is null)
        {
            return;
        }

        itemKey.SetValue("MUIVerb", label, RegistryValueKind.String);

        using var commandKey = itemKey.CreateSubKey("command", writable: true);
        commandKey?.SetValue(null, command, RegistryValueKind.String);
    }

    private static string? ExtractExePath(RegistryKey formaKey)
    {
        if (formaKey.GetValue("Icon") is string icon && !string.IsNullOrWhiteSpace(icon))
        {
            var cleaned = icon.Trim();
            if (cleaned.StartsWith('"'))
            {
                var endQuote = cleaned.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    return cleaned[1..endQuote];
                }
            }

            var commaIndex = cleaned.LastIndexOf(',');
            if (commaIndex > 0)
            {
                cleaned = cleaned[..commaIndex];
            }

            return cleaned.Trim('"');
        }

        using var cmdKey = formaKey.OpenSubKey($@"shell\{ConfigureKeyName}\command", writable: false);
        if (cmdKey?.GetValue(null) is string cmd && !string.IsNullOrWhiteSpace(cmd))
        {
            var trimmed = cmd.Trim();
            if (trimmed.StartsWith('"'))
            {
                var endQuote = trimmed.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    return trimmed[1..endQuote];
                }
            }
        }

        return null;
    }

    private static string FormatIconValue(string exePath) =>
        exePath.Contains(' ') ? $"\"{exePath}\",0" : $"{exePath},0";

    private static string NormalizeExtension(string? ext) =>
        string.IsNullOrWhiteSpace(ext)
            ? string.Empty
            : ext.Trim().TrimStart('.').ToLowerInvariant();

    private static string SanitizeKeyName(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_');
        }

        return sb.Length > 0 ? sb.ToString() : "item";
    }
}
