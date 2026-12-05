using System;
using System.IO;
using System.Text;
using System.Text.Json;
using GameLauncher.Platform;

namespace GameLauncher
{
    /// <summary>
    /// What the launcher remembers between runs: settings.json in the launcher's data folder (Platform/LauncherPaths.cs).
    /// Today that is the server the player picked (Live or Development) and the development server's access code, kept
    /// the way the platform keeps a secret (Platform/ISecretStore.cs). A missing or damaged file means the defaults,
    /// never a crash, and a save is written beside the file and renamed over it, so a crash half way never leaves a
    /// broken file.
    /// </summary>
    internal sealed class LauncherSettings
    {
        /// <summary>A channel name ("production" or "development"), or null for the default.</summary>
        public string Channel { get; set; }

        /// <summary>The development server's access code as typed, or null. Never written to disk in the clear on Windows.</summary>
        public string DevelopmentCode { get; set; }

        public static LauncherSettings Load(string path, ISecretStore secrets)
        {
            try
            {
                if (!File.Exists(path)) return new LauncherSettings();
                using (var doc = JsonDocument.Parse(File.ReadAllText(path)))
                {
                    var settings = new LauncherSettings();
                    if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                        doc.RootElement.TryGetProperty("channel", out var channel) && channel.ValueKind == JsonValueKind.String)
                        settings.Channel = channel.GetString();
                    if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                        doc.RootElement.TryGetProperty("development_code", out var code) && code.ValueKind == JsonValueKind.String)
                        settings.DevelopmentCode = AccessCodes.Clean(secrets.Unprotect(code.GetString()));
                    return settings;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Warn($"Launcher settings {path} unreadable; using the defaults.", ex);
                return new LauncherSettings();
            }
        }

        public void Save(string path, ISecretStore secrets)
        {
            var temporary = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var code = AccessCodes.Clean(DevelopmentCode);
                var json = JsonSerializer.Serialize(new { channel = Channel, development_code = code == null ? null : secrets.Protect(code) });
                using (var file = secrets.CreateSettingsFile(temporary))
                {
                    var bytes = Encoding.UTF8.GetBytes(json);
                    file.Write(bytes, 0, bytes.Length);
                }
                File.Move(temporary, path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Not fatal: the choice still applies to this run.
                Log.Warn($"Could not save the launcher settings to {path}.", ex);
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception cleanup) when (cleanup is IOException || cleanup is UnauthorizedAccessException)
                {
                    Log.Warn($"Could not remove {temporary}.", cleanup);
                }
            }
        }
    }
}
