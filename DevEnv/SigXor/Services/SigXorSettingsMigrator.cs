using System.IO;
using System.Text.Json;
using DevEnv.Core.SigXor.Toolkit;

namespace DevEnv.Host.SigXor.Services;

public static class SigXorSettingsMigrator
{
    private static string LegacyConfigPath =>
        Path.Combine(AppPaths.LegacySigXorDataDirectory, "config.json");

    public static bool TryMigrate(AppSettings settings)
    {
        if (settings.SigXorMigrated) return false;
        if (!File.Exists(LegacyConfigPath)) return false;

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(LegacyConfigPath));
            JsonElement root = document.RootElement;

            settings.Capture.Enabled = ReadBool(root, "enableScreenshotShortcut")
                ?? settings.Capture.Enabled;
            settings.Capture.Modifier = ShortcutDefinition.NormalizeCaptureModifier(
                ReadString(root, "screenshotShortcut") ?? settings.Capture.Modifier);

            settings.Ui.ShowNotifications = ReadBool(root, "showNotifications")
                ?? settings.Ui.ShowNotifications;
            settings.Ui.MinimizeToTray = ReadBool(root, "minimizeToTray")
                ?? settings.Ui.MinimizeToTray;
            settings.Ui.SilentStart = ReadBool(root, "silentStart")
                ?? settings.Ui.SilentStart;

            settings.AutoStartEnabled = ReadBool(root, "autoStartWithWindows")
                ?? settings.AutoStartEnabled;
            settings.CheckUpdatesOnStartup = ReadBool(root, "autoCheckUpdate")
                ?? settings.CheckUpdatesOnStartup;

            settings.SigXorMigrated = true;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool? ReadBool(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value)
            ? value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null,
            }
            : null;
}
