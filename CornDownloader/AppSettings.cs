using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CornDownloader
{
    // Keys in settings.json, and in .corn packs below, keep their original PascalCase names.
    internal class appSettings
    {
        [JsonPropertyName("DownloadFolder")]
        public string downloadFolder { get; set; } = "";
        [JsonPropertyName("PreferWinget")]
        public bool   preferWinget   { get; set; } = true;
        [JsonPropertyName("WindowWidth")]
        public int    windowWidth    { get; set; } = 1200;
        [JsonPropertyName("WindowHeight")]
        public int    windowHeight   { get; set; } = 760;
        // true once windowWidth/Height are stored in logical (96-DPI) pixels (v1.4+).
        // Missing from pre-1.4 files, so it deserialises as false and those sizes are
        // read as raw pixels once; fresh settings (see Load) start out logical.
        [JsonPropertyName("SizeIsLogical")]
        public bool   sizeIsLogical  { get; set; }
        [JsonPropertyName("WindowState")]
        public string windowState    { get; set; } = "Maximized";
        // "auto" = let winget decide, "user" or "machine" = pass --scope explicitly.
        [JsonPropertyName("WingetScope")]
        public string wingetScope    { get; set; } = "auto";
        [JsonPropertyName("CheckForUpdates")]
        public bool   checkForUpdates { get; set; }
        [JsonPropertyName("DiscordRichPresence")]
        public bool   discordRichPresence { get; set; }
        // The privacyPolicy.version the user last accepted; 0 = never asked
        [JsonPropertyName("PrivacyPolicyVersion")]
        public int    privacyPolicyVersion { get; set; }

        // First launch, or the policy changed since the user last accepted it
        [JsonIgnore]
        public bool needsWelcome => privacyPolicyVersion < privacyPolicy.version;
    }

    internal static class settingsManager
    {
        private static readonly JsonSerializerOptions _json     = new JsonSerializerOptions { WriteIndented = true };
        private static readonly JsonSerializerOptions _readJson = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        // .corn / .json packs: one reader and one writer for Import, Export, presets and --pack.
        public static selectionPack readPack(string path) =>
            JsonSerializer.Deserialize<selectionPack>(File.ReadAllText(path), _readJson);

        public static void writePack(string path, selectionPack pack) =>
            File.WriteAllText(path, JsonSerializer.Serialize(pack, _json));

        public static appSettings load()
        {
            try
            {
                if (File.Exists(appPaths.settingsFile))
                {
                    var saved = JsonSerializer.Deserialize<appSettings>(File.ReadAllText(appPaths.settingsFile)) ?? fresh();
                    // Before 1.5 the update check was on without asking, so that saved "true" isn't the user's choice
                    if (saved.privacyPolicyVersion == 0) saved.checkForUpdates = false;
                    return saved;
                }
            }
            catch (Exception ex)
            {
                sessionLog.write("SETTINGS", ex);
            }
            return fresh();
        }

        private static appSettings fresh() => new appSettings { sizeIsLogical = true };

        public static void save(appSettings settings)
        {
            try
            {
                appPaths.ensureDataDir();
                // Write to a temp file then swap so a crash mid-write can't corrupt settings.json.
                string tmp = appPaths.settingsFile + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(settings, _json));
                File.Move(tmp, appPaths.settingsFile, overwrite: true);
            }
            catch (Exception ex)
            {
                sessionLog.write("SETTINGS", ex);
            }
        }
    }

    // Export / import format (.corn / .json). Also the input format for `--pack` in headless mode.
    internal class selectionPack
    {
        [JsonPropertyName("Version")]
        public string version        { get; set; } = "1";
        [JsonPropertyName("CreatedAt")]
        public string createdAt      { get; set; }
        // Optional (v1.4+): shown on the preset strip for packs saved as presets. Older
        // builds ignore unknown properties, so packs stay compatible both ways.
        [JsonPropertyName("Name")]
        public string name           { get; set; }
        [JsonPropertyName("Description")]
        public string description    { get; set; }
        [JsonPropertyName("Apps")]
        public List<packedApp> apps  { get; set; } = new();
    }

    internal class packedApp
    {
        // Id is the primary match key (stable across renames). Name is kept for human
        // readability and as a fallback for packs exported before Id existed.
        [JsonPropertyName("Id")]
        public string id            { get; set; }
        [JsonPropertyName("Name")]
        public string name          { get; set; }
        [JsonPropertyName("PinnedVersion")]
        public string pinnedVersion { get; set; }   // null = latest
    }
}
